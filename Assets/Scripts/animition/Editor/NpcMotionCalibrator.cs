using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Daps15;
using Object = UnityEngine.Object;

namespace Sakuramachi.Town
{
    public static class NpcMotionCalibrator
    {
        internal const string Model = "Assets/Art/Models/Daps15/D14.prefab";
        const string Clips = "Assets/Art/Animation/Kawaii/Clips/@KA_";
        const string Data = "Assets/Art/Animation/D14Town/";
        internal const string Anim = "Assets/Art/Animation/Controllers/D14Town/";
        const string Prefabs = "Assets/Art/Models/NPC/D14Town/";
        internal const string ScenePath = "Assets/Scenes/SakuramachiTown.unity";
        const string ProfilePath = Data + "D14MotionProfile.asset";
        internal const string ControllerPath = Anim + "D14Locomotion.controller";
        internal const string Rig = Prefabs + "D14TownCompanion.prefab";
        internal const string Reports = ".ai/loops/d14-town-motion/";
        const int Hz = 120;
        static readonly string[] Sources = {
            "Idle", "Walk01", "Run02", "Walk01_Start", "Walk01_Stop", "Run02_Start", "Run02_Stop",
            "TurnLeft_90","TurnRight_90","TurnLeft_180","TurnRight_180",
            "Walk_Left","Walk_Right","Run_Left","Run_Left2","Run_Right"
        };

        static string Source(string name) => name=="Idle" ? "Assets/Art/Animation/Standalone/待机.fbx" : Clips+name+".FBX";

        internal static T Load<T>(string path) where T:Object
        {
            var obj=AssetDatabase.LoadAssetAtPath<T>(path);
            if (!obj) throw new InvalidOperationException("Missing "+path);
            return obj;
        }

        static AnimationClip Clip(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Single(c=>!c.name.StartsWith("__preview__",StringComparison.Ordinal));
        }

        static AnimationClip Variant(string name,string source,int start=-1,int end=-1,bool loop=false)
        {
            var dest=Data+"Clips/"+name+".FBX";
            var orig=Source(source);
            if (!File.Exists(dest) && !AssetDatabase.CopyAsset(orig,dest))
                throw new IOException("Copy "+orig);
            var importer=(ModelImporter)AssetImporter.GetAtPath(dest);
            var settings=importer.clipAnimations;
            if (settings.Length==0) settings=importer.defaultClipAnimations;
            var c=settings.Single();
            bool bodyYaw=source.StartsWith("Run02") || source.StartsWith("Walk01");
            bool dirty=c.name!=name || c.loopTime!=loop || !c.lockRootHeightY || c.lockRootRotation!=bodyYaw ||
                (bodyYaw && !c.keepOriginalOrientation) ||
                (start>=0 && (c.firstFrame!=start || c.lastFrame!=end));
            if (dirty)
            {
                c.name=name;
                c.loopTime=loop;
                c.loopPose=false;
                c.lockRootHeightY=true;
                c.lockRootRotation=bodyYaw;
                if(bodyYaw)c.keepOriginalOrientation=true;
                if(start>=0){ c.firstFrame=start; c.lastFrame=end; }
                importer.clipAnimations=settings;
                importer.SaveAndReimport();
            }
            return Clip(dest);
        }

        static NpcMotionProfile.Sole[] Soles(Animator a)
        {
            var ground=new SerializedObject(a.GetComponent<D15Ground>());
            var feet=ground.FindProperty("anchors");
            var soles=new NpcMotionProfile.Sole[feet.arraySize];
            var right=a.GetBoneTransform(HumanBodyBones.RightFoot);
            for(int i=0;i<soles.Length;++i)
            {
                soles[i]=new NpcMotionProfile.Sole{
                    right=feet.GetArrayElementAtIndex(i).objectReferenceValue==right,
                    footLocal=ground.FindProperty("probes").GetArrayElementAtIndex(i).vector3Value,
                    toeLocal=ground.FindProperty("toePoints").GetArrayElementAtIndex(i).vector3Value,
                    toeWeight=ground.FindProperty("toeWeight").GetArrayElementAtIndex(i).floatValue
                };
            }
            if (!soles.Any(s=>s.right) || !soles.Any(s=>!s.right)) throw new InvalidOperationException("Shoe bindings");
            return soles;
        }

        static NpcMotionProfile.Take Sample(Animator a,NpcMotionProfile p,string key,AnimationClip clip)
        {
            var tr=a.transform;
            var foot=new[]{a.GetBoneTransform(HumanBodyBones.LeftFoot),a.GetBoneTransform(HumanBodyBones.RightFoot)};
            var toes=new[]{a.GetBoneTransform(HumanBodyBones.LeftToes),a.GetBoneTransform(HumanBodyBones.RightToes)};
            var points=new Vector3[p.soles.Length];
            int n=Mathf.RoundToInt(clip.length*Hz);
            string path=AssetDatabase.GetAssetPath(clip);
            var t=new NpcMotionProfile.Take{
                name=key,sourceGuid=AssetDatabase.AssetPathToGUID(path),importHash=AssetDatabase.GetAssetDependencyHash(path).ToString(),
                clip=clip,length=clip.length,forward=new float[n+1],lateral=new float[n+1],height=new float[n+1],
                degrees=new float[n+1],turn=new float[n+1],left=new float[n+1],right=new float[n+1],contact=new int[n+1]
            };
            tr.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            a.Rebind();
            a.Play("Base Layer."+key,0,0);
            a.Update(0);
            var origin=tr.position;
            float previous=tr.eulerAngles.y;
            float look=0;
            for(int i=0;i<=n;i++)
            {
                if(i!=0)a.Update(clip.length/n);
                var delta=tr.position-origin;
                t.displacement=delta;
                t.lateral[i]=delta.x;
                t.height[i]=delta.y;
                t.forward[i]=delta.z;
                t.degrees[i]=t.yaw+=Mathf.DeltaAngle(previous,tr.eulerAngles.y);
                previous=tr.eulerAngles.y;
                t.peakYaw=Mathf.Max(t.peakYaw,Mathf.Abs(t.yaw));
                float left=10,right=10,vl=10,vr=10;
                for(int j=0;j<p.soles.Length;j++)
                {
                    var s=p.soles[j];
                    int k=s.right?1:0;
                    var pos=Vector3.Lerp(foot[k].TransformPoint(s.footLocal),toes[k].TransformPoint(s.toeLocal),s.toeWeight);
                    var d=pos-points[j]; d.y=0;
                    float v=i==0 ? 0 : d.magnitude*n/clip.length;
                    points[j]=pos;
                    if(k==0 && pos.y<left){left=pos.y;vl=v;}
                    if(k==1 && pos.y<right){right=pos.y;vr=v;}
                }
                t.left[i]=left;t.right[i]=right;
                t.contact[i]=(left<.035f && vl<.55f ? 1:0)|(right<.035f && vr<.55f?2:0);
                look+=Vector3.SignedAngle(tr.forward,Vector3.ProjectOnPlane(a.GetBoneTransform(HumanBodyBones.Head).forward,Vector3.up),Vector3.up);
            }
            float u=0;
            for (int i=0;i<=n;i++)
            {
                t.turn[i]=u=Mathf.Max(u,Mathf.Abs(t.yaw)>30 ? Mathf.Clamp01(t.degrees[i]/t.yaw):0);
            }
            Debug.Log($"D14 TAKE {key} duration={clip.length:F3} delta={t.displacement:F4} speed={t.Speed:F3} yaw={t.yaw:F2} peak={t.peakYaw:F2} soles={t.left.Min():F3}/{t.right.Min():F3} phase={(float)Array.IndexOf(t.left,t.left.Min())/n:F3}/{(float)Array.IndexOf(t.right,t.right.Min())/n:F3} support={t.contact.Count(c=>c!=0)}/{n} headAxis={look/(n+1):F2}");
            return t;
        }

        static AnimatorState State(AnimatorStateMachine sm,string name,Motion motion,string rate=null)
        {
            var state=sm.states.FirstOrDefault(s=>s.state.name==name).state;
            if(!state)state=sm.AddState(name,new Vector3(300+230*(sm.states.Length%3),80+80*(sm.states.Length/3)));
            state.motion=motion;
            state.iKOnFeet=false;
            state.speedParameterActive=rate!=null;
            if(rate!=null)state.speedParameter=rate;
            return state;
        }

        static AnimatorController Controller(string path)
        {
            var c=AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            return c ? c : AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        static AnimatorController Configure(NpcMotionProfile p)
        {
            var c=Controller(ControllerPath);
            foreach(string param in new[]{"Gait","GaitRate","TurnRate","StepRate"})
            {
                if(!c.parameters.Any(x=>x.name==param))
                    c.AddParameter(new AnimatorControllerParameter{name=param,type=AnimatorControllerParameterType.Float,defaultFloat=param=="Gait"?0:1});
            }
            var sm=c.layers[0].stateMachine;
            foreach(var t in p.takes)
            {
                if(t.name=="Idle") sm.defaultState=State(sm,t.name,t.clip);
                if(t.name.StartsWith("Turn")) State(sm,t.name,t.clip,"TurnRate");
                if(t.name.Contains("_Start") || t.name.Contains("_Stop")) State(sm,t.name,t.clip,"StepRate");
            }
            var tree=sm.states.FirstOrDefault(x=>x.state.name=="Forward").state?.motion as BlendTree;
            if(!tree)
            {
                tree=new BlendTree{name="Walk to run",hideFlags=HideFlags.HideInHierarchy};
                AssetDatabase.AddObjectToAsset(tree,c);
            }
            tree.blendType=BlendTreeType.Simple1D;
            tree.blendParameter="Gait";
            tree.useAutomaticThresholds=false;
            tree.children=new[]{
                new ChildMotion{motion=p.Find("Walk01").clip,threshold=0,timeScale=1},
                new ChildMotion{motion=p.Find("Run02").clip,threshold=1,timeScale=1,cycleOffset=p.runOffset}
            };
            State(sm,"Forward",tree,"GaitRate");
            EditorUtility.SetDirty(tree);
            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return c;
        }

        static float[] MeasureBlend(Animator a)
        {
            var speeds=new float[11];
            for(int i=0;i<speeds.Length;i++)
            {
                a.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                a.Rebind();
                a.SetFloat("Gait",.1f*i);
                a.SetFloat("GaitRate",1);
                a.Play("Base Layer.Forward",0,0);
                a.Update(0);
                float duration=a.GetCurrentAnimatorStateInfo(0).length;
                var origin=a.transform.position;
                int n=Mathf.RoundToInt(duration*Hz);
                for(int j=0;j<n;++j)a.Update(duration/n);
                speeds[i]=(a.transform.position.z-origin.z)/duration;
                Debug.Log($"D14 GAIT {i} speed={speeds[i]:F4} period={duration:F3} end={a.transform.position:F3}");
            }
            return speeds;
        }


        static GameObject Wrap(NpcMotionProfile p)
        {
            var root=new GameObject("D14TownCompanion");
            try
            {
                var model=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Model),root.transform);
                model.transform.localPosition=Vector3.zero;
                model.transform.localRotation=Quaternion.identity;
                var a=model.GetComponent<Animator>();
                a.runtimeAnimatorController=p.controller;
                a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                a.updateMode=AnimatorUpdateMode.Normal;
                a.applyRootMotion=true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(a);
                var ground=a.GetComponent<D15Ground>();
                ground.matchIroha=false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ground);
                if(model.GetComponentInChildren<D14SamplePlayer>(true) || !p.Matches(a))
                    throw new InvalidOperationException("D14 animator or profile conflict");
                var agent=root.AddComponent<NavMeshAgent>();
                agent.enabled=false;
                agent.height=p.agentHeight;
                agent.radius=p.radius;
                agent.acceleration=14;
                agent.angularSpeed=0;
                agent.autoTraverseOffMeshLink=false;
                agent.autoRepath=false;
                agent.autoBraking=false;
                root.AddComponent<NpcNavigation>();
                var actor=root.AddComponent<NpcLocomotion>();
                var motor=model.AddComponent<NpcRootMotion>();
                motor.Owner=actor;
                motor.Profile=p;
                actor.motor=motor;
                return PrefabUtility.SaveAsPrefabAsset(root,Rig);
            }
            finally {Object.DestroyImmediate(root);}
        }

        static void Verify(NpcMotionProfile p)
        {
            if(p.unity!=Application.unityVersion || AssetDatabase.GetAssetDependencyHash(Model).ToString()!=p.modelHash ||
               p.takes.Any(x=>!x.clip || AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(x.clip)).ToString()!=x.importHash))
                throw new InvalidOperationException("D14 dependencies changed. Recalibrate first.");
        }

        [MenuItem("Tools/Sakuramachi Town/D14/2 Assemble existing town")]
        public static void Assemble()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            var p=Load<NpcMotionProfile>(ProfilePath);
            Verify(p);
            var scene=EditorSceneManager.OpenScene(ScenePath);
            var controller=(AnimatorController)p.controller;
            ConfigureLead(controller,p);
            var layers=controller.layers;
            layers[0].iKPass=true;
            controller.layers=layers;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            var rig=Wrap(p);
            var walker=Object.FindObjectsOfType<TownWalker>().Single();
            var loop=Object.FindObjectsOfType<AIDesktopPetty.Art.Scenes.SakuramachiSceneLoop>().Single();
            var nav=BakeTown(p,out var start,out var near,out var far);
            if(!nav)throw new InvalidOperationException("Navigation bake failed");
            var host=Object.FindObjectsOfType<TownNpcDriver>(true).SingleOrDefault();
            if(!host)host=new GameObject("TownNpcDemo").AddComponent<TownNpcDriver>();
            walker.speed=1.2f;walker.fastSpeed=3.2f;
            EditorUtility.SetDirty(walker);
            host.walker=walker;host.railway=loop;
            host.clock=loop.GetComponent<UnityEngine.Playables.PlayableDirector>();
            host.ground=nav;
            Transform Point(string name,Vector3 position,float yaw)
            {
                string marker="D14 Stand "+name;
                var pt=host.transform.Find(marker) ?? host.transform.Find(name);
                if(!pt){pt=new GameObject(marker).transform;pt.SetParent(host.transform);}
                pt.name=marker;
                pt.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
                return pt;
            }
            host.home=Point("StationNotices.002",start,0);
            host.near=Point("StationNotices.001",near,0);
            host.far=Point("BusStop",far,180);
            // Enter markers include the capsule radius. Opposite waits double as clear exit targets.
            var deck=GameObject.Find("CrossingDeck").GetComponent<Collider>().bounds;
            host.southEnter=Point("South Entry",new Vector3(deck.center.x,deck.max.y,deck.min.z-p.radius-.05f),0);
            host.northEnter=Point("North Entry",new Vector3(deck.center.x,deck.max.y,deck.max.z+p.radius+.05f),180);
            host.southWait=Point("South Wait",new Vector3(deck.center.x,.15f,-9.2f),0);
            host.northWait=Point("North Wait",new Vector3(deck.center.x,.1f,-.8f),180);
            if(!host.actor)
            {
                var obj=(GameObject)PrefabUtility.InstantiatePrefab(rig,scene);
                host.actor=obj.GetComponent<NpcLocomotion>();
            }
            host.actor.transform.SetPositionAndRotation(start,host.home.rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(host.actor.transform);
            if(!host.clock || !host.actor.motor || Object.FindObjectsOfType<NpcLocomotion>(true).Length!=1)
                throw new InvalidOperationException("Incomplete or duplicate D14");
            EditorUtility.SetDirty(host);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new IOException(ScenePath);
            File.WriteAllLines(Reports+"deps.txt",AssetDatabase.GetDependencies(new[]{ScenePath,ProfilePath,Rig,ControllerPath,AssetDatabase.GetAssetPath(nav)},true).OrderBy(s=>s));
            File.WriteAllText(Reports+"color-space.txt",QualitySettings.activeColorSpace.ToString());
            Debug.Log($"D14 ASSEMBLED start={start:F3} near={near:F3} far={far:F3} actor={host.actor.name}");
        }

        // Preserve existing -executeMethod entry points. Test state is editor-only in NpcMotionTrials.
        public static void TestS1() => NpcMotionTrials.TestS1();
        public static void TestGaits() => NpcMotionTrials.TestGaits();
        public static void TestAsBuilt() => NpcMotionTrials.TestAsBuilt();
        public static void TestS2() => NpcMotionTrials.TestS2();
        public static void TestS3() => NpcMotionTrials.TestS3();
        public static void TestNarrow() => NpcMotionTrials.TestNarrow();
        public static void TestS4() => NpcMotionTrials.TestS4();
        public static void TestRailFollow() => NpcMotionTrials.TestRailFollow();
        public static void TestLate() => NpcMotionTrials.TestLate();

        static NavMeshData BakeTown(NpcMotionProfile p, out Vector3 home, out Vector3 near, out Vector3 far)
        {
            const string folder = "Assets/Scenes/SakuramachiTown";
            const string assetPath = folder + "/D14TownNavMesh.asset";
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open the saved town scene before baking.");
            Physics.SyncTransforms();
            // Limit this mesh to the station, crossing and the Walker's town-side streets.
            var bounds = new Bounds(new Vector3(-6, 1, 12), new Vector3(88, 6, 80));
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = p.radius;
            settings.agentHeight = p.agentHeight;
            settings.agentSlope = 35;
            settings.agentClimb = .20f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = p.radius / 6;
            settings.minRegionArea = .6f;
            foreach (string warning in settings.ValidationReport(bounds))
                Debug.LogWarning("D14 BAKE " + warning);
            var sources = new List<NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(bounds, Physics.DefaultRaycastLayers,
                NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            int skipped = sources.RemoveAll(s => {
                var c = s.component as Collider;
                if (!c || c.gameObject.scene != scene || c.isTrigger || c is CharacterController ||
                    c.attachedRigidbody || c.GetComponentInParent<NavMeshAgent>() ||
                    c.GetComponentInParent<NavMeshObstacle>() || c.GetComponentInParent<Animator>()) return true;
                for (var t = c.transform; t; t = t.parent)
                    if (t.name == "Z_Train" || t.name.StartsWith("Z_Gate_", StringComparison.Ordinal)) return true;
                return false;
            });
            if (sources.Count == 0) throw new InvalidOperationException("No static town colliders.");

            // The sleepers and ballast themselves have walkable tops. Cut both sides
            // of the tracks across the entire bake, keeping only the centre of the deck.
            var deck = GameObject.Find("CrossingDeck").GetComponent<Collider>().bounds;
            var ramp = GameObject.Find("AccessRamp_01").GetComponentInChildren<Collider>().bounds;
            float halfGate = Mathf.Min(1.75f, deck.extents.x - p.radius);
            int blocked = NavMesh.GetAreaFromName("Not Walkable");
            if (blocked < 0 || halfGate < p.radius) throw new InvalidOperationException("Invalid crossing geometry.");
            void CutRail(float left, float right)
            {
                var centre = new Vector3((left + right) * .5f, bounds.center.y, deck.center.z);
                sources.Add(new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.ModifierBox, area = blocked,
                    transform = Matrix4x4.TRS(centre, Quaternion.identity, Vector3.one),
                    size = new Vector3(right - left, bounds.size.y + 4, deck.size.z)
                });
            }
            CutRail(bounds.min.x - 2, deck.center.x - halfGate);
            CutRail(deck.center.x + halfGate, bounds.max.x + 2);
            Debug.Log($"D14 BAKE sources={sources.Count-2} excluded={skipped} bounds={bounds} ramp={ramp} deck={deck} gateHalf={halfGate} radius={p.radius} height={p.agentHeight} climb={settings.agentClimb} voxel={settings.voxelSize}");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Scenes", "SakuramachiTown");
            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(assetPath);
            bool fresh = !data;
            if (fresh) data = new NavMeshData(settings.agentTypeID) { name = "D14TownNavMesh" };
            var filter = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = 1 };
            NavMeshDataInstance registration = default;
            try
            {
                if (!UnityEngine.AI.NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds))
                    throw new InvalidOperationException("D14 NavMesh build failed.");
                registration = NavMesh.AddNavMeshData(data);
                if (!registration.valid) throw new InvalidOperationException("D14 NavMesh registration failed.");

                Vector3 Stand(string node, float forward)
                {
                    var unit=scene.GetRootGameObjects().Single(o=>o.name=="Sakuramachi_V1")
                        .GetComponentsInChildren<Transform>(true).Single(t=>t.name==node && t.parent && t.parent.parent &&
                            t.parent.parent.name=="Sakuramachi_V1");
                    Vector3 seed = unit.position + Vector3.forward * forward;
                    if (!NavMesh.SamplePosition(seed, out var found, .22f, filter) ||
                        Vector3.ProjectOnPlane(found.position - seed, Vector3.up).magnitude > .02f)
                        throw new InvalidOperationException($"No same-floor point at {node} {seed:F4}");
                    var ground = found.position;
                    var occupied = Physics.OverlapCapsule(ground + Vector3.up * (p.radius + .12f),
                        ground + Vector3.up * (p.agentHeight - p.radius), p.radius,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Where(c => !(c is CharacterController) && !c.GetComponentInParent<NavMeshAgent>()).ToArray();
                    Debug.Log($"D14 STAND {node} seed={seed:F4} nav={ground:F4} offset={(ground-seed):F4} overlaps={string.Join(",", occupied.Select(c=>c.name))}");
                    if (occupied.Length != 0) throw new InvalidOperationException("Blocked stand " + node);
                    return ground;
                }
                home = Stand("StationNotices.002", 2.27f);
                near = Stand("StationNotices.001", 2.27f);
                far = Stand("BusStop", 1.55f);
                bool Trace(string label, Vector3 start, Vector3 target)
                {
                    var path = new NavMeshPath();
                    bool ok = NavMesh.CalculatePath(start, target, filter, path);
                    var points = path.corners;
                    float length = 0;
                    bool crosses = false, viaRamp = false;
                    for (int i = 1; i < points.Length; ++i)
                    {
                        Vector3 a = points[i-1], b = points[i];
                        length += Vector3.Distance(a, b);
                        if ((a.x - ramp.center.x) * (b.x - ramp.center.x) <= 0 &&
                            Mathf.Abs(Mathf.Lerp(a.z, b.z, Mathf.InverseLerp(a.x,b.x,ramp.center.x)) - ramp.center.z) <= ramp.extents.z)
                            viaRamp = true;
                        if ((a.z - deck.center.z) * (b.z - deck.center.z) > 0) continue;
                        float x = Mathf.Lerp(a.x, b.x, Mathf.InverseLerp(a.z,b.z,deck.center.z));
                        if (Mathf.Abs(x - deck.center.x) > halfGate)
                            throw new InvalidOperationException($"Path {label} leaves CrossingDeck at x={x}");
                        crosses = true;
                    }
                    bool complete = ok && path.status == NavMeshPathStatus.PathComplete && points.Length >= 2 &&
                        Vector3.Distance(points[points.Length-1], target) <= .03f;
                    Debug.Log($"D14 PATH {label} status={path.status} complete={complete} length={length:F3} ramp={viaRamp} crossing={crosses} points={string.Join(" -> ", points.Select(v=>v.ToString("F3")))}");
                    return complete && (!crosses || viaRamp);
                }
                void Profile(string label, Vector3 from, Vector3 to)
                {
                    // Measure the actual collision surface and the baked height separately.
                    int steps = Mathf.CeilToInt(Vector3.Distance(from, to) / .05f);
                    float previous = 0, maxStep = 0, at = 0, maxError = 0;
                    int missed = 0;
                    var trace = new List<string>();
                    for (int i = 0; i <= steps; i++)
                    {
                        Vector3 q = Vector3.Lerp(from, to, (float)i / steps);
                        if (!Physics.Raycast(q + Vector3.up * .6f, Vector3.down, out var physical, 1.2f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { missed++; continue; }
                        float y = physical.point.y;
                        if (i > 0 && Mathf.Abs(y - previous) > maxStep)
                        {
                            maxStep = Mathf.Abs(y - previous);
                            at = Vector3.Distance(from, q);
                        }
                        previous = y;
                        if (!NavMesh.SamplePosition(physical.point, out var surface, .22f, filter)) { missed++; continue; }
                        maxError = Mathf.Max(maxError, Mathf.Abs(y - surface.position.y));
                        if (i % 20 == 0 || i == steps)
                            trace.Add($"{physical.collider.name}@{physical.point:F3}/navY={surface.position.y:F3}");
                    }
                    Debug.Log($"D14 FLOOR {label} maxStep={maxStep:F4} atMetres={at:F2} maxNavYError={maxError:F4} missed={missed} {string.Join(" ", trace)}");
                }
                Profile("ramp", new Vector3(-13.6f,.985f,-12.05f), new Vector3(-24.96f,.054f,-12.05f));
                Profile("landing", new Vector3(-24.96f,.054f,-9), new Vector3(-20,.157f,-9));
                Profile("deck", new Vector3(-20,.157f,-9), new Vector3(-20,.07f,.2f));
                Vector3 straight = home + Vector3.right * 2;
                if (!Trace("home-near", home, near) || !Trace("2m", home, straight) ||
                    NavMesh.Raycast(home, straight, out _, filter))
                    throw new InvalidOperationException("D14 platform route or 2m line obstructed.");
                bool fromHome = Trace("home-far", home, far);
                bool fromNear = Trace("near-far", near, far);
                if (!fromHome || !fromNear) Debug.LogWarning("D14 S3 crossing needs inspection before use.");
                registration.Remove();
                if (fresh) AssetDatabase.CreateAsset(data, assetPath);
                EditorUtility.SetDirty(data);
                AssetDatabase.SaveAssets();
                return data;
            }
            finally
            {
                if (registration.valid) registration.Remove();
                if (fresh && data && !EditorUtility.IsPersistent(data)) Object.DestroyImmediate(data);
            }
        }


        static void ConfigureLead(AnimatorController controller,NpcMotionProfile profile)
        {
            string file=Anim+"TurnLead.mask";
            var mask=AssetDatabase.LoadAssetAtPath<AvatarMask>(file);
            if(!mask){ mask=new AvatarMask();AssetDatabase.CreateAsset(mask,file); }
            for(int i=0;i<(int)AvatarMaskBodyPart.LastBodyPart;i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i,i==(int)AvatarMaskBodyPart.Head);
            EditorUtility.SetDirty(mask);
            if(!controller.layers.Any(x=>x.name=="TurnLead")) controller.AddLayer("TurnLead");
            var layers=controller.layers;
            var layer=layers.Single(l=>l.name=="TurnLead");
            layer.avatarMask=mask; layer.defaultWeight=0;
            layer.blendingMode=AnimatorLayerBlendingMode.Override;
            controller.layers=layers;
            // On D14 these two head axes have the opposite sign to their clip labels.
            var sm=layer.stateMachine;
            sm.defaultState=State(sm,"LookLeft",profile.Find("Run_Right").clip);
            State(sm,"LookRight",profile.Find("Run_Left2").clip);
            EditorUtility.SetDirty(controller);
        }

        [MenuItem("Tools/Sakuramachi Town/D14/1 Calibrate")]
        public static void Calibrate()
        {
            Directory.CreateDirectory(Data+"Clips"); Directory.CreateDirectory(Anim);
            Directory.CreateDirectory(Prefabs); Directory.CreateDirectory(Reports);
            AssetDatabase.Refresh();
            var p=AssetDatabase.LoadAssetAtPath<NpcMotionProfile>(ProfilePath);
            if(!p){p=ScriptableObject.CreateInstance<NpcMotionProfile>();AssetDatabase.CreateAsset(p,ProfilePath);}
            var motions=Sources.ToDictionary(s=>s,s=>Clip(Source(s)));
            motions["RawRun"]=motions["Run02"];
            motions["Run02"]=Variant("Run02","Run02",loop:true);
            foreach(string key in Sources.Where(s=>s.Contains("_Start")||s.Contains("_Stop")||s.StartsWith("Turn")))
                motions[key]=Variant(key,key);
            motions["Walk01_StopShort"]=Variant("Walk01_StopShort","Walk01_Stop",40,75);
            motions["Walk01_StopMedium"]=Variant("Walk01_StopMedium","Walk01_Stop",20,75);
            motions["Run02_StopShort"]=Variant("Run02_StopShort","Run02_Stop",22,49);
            motions["Run02_StopMedium"]=Variant("Run02_StopMedium","Run02_Stop",11,49);
            var scratch=AssetDatabase.GenerateUniqueAssetPath(Data+"Probe.controller");
            var single=Controller(scratch);
            foreach(var pair in motions)State(single.layers[0].stateMachine,pair.Key,pair.Value);
            var model=Object.Instantiate(Load<GameObject>(Model));
            try
            {
                var a=model.GetComponent<Animator>();
                a.runtimeAnimatorController=single;
                a.applyRootMotion=true;
                a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                a.Rebind();
                a.Update(0);
                p.avatar=a.avatar;
                var avatarPath=AssetDatabase.GetAssetPath(a.avatar);
                p.avatarGuid=AssetDatabase.AssetPathToGUID(avatarPath);
                p.avatarHash=AssetDatabase.GetAssetDependencyHash(avatarPath).ToString();
                p.modelHash=AssetDatabase.GetAssetDependencyHash(Model).ToString();
                p.scale=a.transform.localScale;
                p.unity=Application.unityVersion;
                p.soles=Soles(a);
                p.takes=motions.Select(pair=>Sample(a,p,pair.Key,pair.Value)).ToArray();
                p.controller=Configure(p);
                a.runtimeAnimatorController=p.controller;
                p.gaitSpeeds=MeasureBlend(a);
                NpcPoseAuthoring.Apply((AnimatorController)p.controller, p);
                if(p.gaitSpeeds.Any(v=>v<=0 || float.IsNaN(v) || float.IsInfinity(v)))throw new InvalidOperationException("Invalid gait speed");
                EditorUtility.SetDirty(p);
                AssetDatabase.SaveAssets();
                Debug.Log($"D14 CALIBRATED avatar={p.avatarGuid} soles={p.soles.Length} scale={p.scale} humanScale={a.humanScale}");
            }
            finally
            {
                Object.DestroyImmediate(model);
                AssetDatabase.DeleteAsset(scratch);
            }
        }
    }
}
