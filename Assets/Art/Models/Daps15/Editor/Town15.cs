using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Daps15
{
    public static class Town15
    {
        const string Town = "Assets/Scenes/SakuramachiTown.unity";
        const string Output = "Library/Daps15QA";
        const string Controller = "Assets/Art/Animations/IrohaAnimatorController.controller";
        const string Menu = "Tools/DAPS 15/樱町 · 放置角色预览";
        const string Actor = "DAPS 15 · 樱町预览";

        static string Digest()
        {
            using (var stream = File.OpenRead(Town))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static GameObject Place(Scene scene, bool manual, StringBuilder report)
        {
            var home = scene.GetRootGameObjects().Single(g => g.name == "Home").transform;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/Daps15/D15.prefab")
                ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/Daps15/D14.prefab");
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Controller);
            if (!prefab || !controller) throw new InvalidOperationException("Missing DAPS 15 prefab or production controller");
            var source = prefab.GetComponent<Animator>();
            if (!source || !source.avatar || !source.avatar.isValid || !source.avatar.isHuman)
                throw new InvalidOperationException("A valid Humanoid Avatar is required.");
            var anchor = home.position + home.forward * 3.6f;
            Physics.SyncTransforms();
            var ground = Physics.RaycastAll(anchor + Vector3.up * 1.4f, Vector3.down, 4, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => h.collider.gameObject.scene == scene && h.normal.y > .7f && Mathf.Abs(h.point.y - anchor.y) < .8f)
                .OrderBy(h => h.distance).FirstOrDefault();
            if (!ground.collider) throw new InvalidOperationException("No walkable surface near Home.");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            if (manual) Undo.RegisterCreatedObjectUndo(instance, "放置樱町预览角色");
            var animator = instance.GetComponent<Animator>();
            if (manual) Undo.RecordObjects(new Object[] { instance, instance.transform, animator }, "设置樱町预览角色");
            report?.AppendLine("Prefab " + AssetDatabase.GetAssetPath(prefab) + " / avatar " + animator.avatar.name);
            report?.AppendLine("Original root " + Pose(instance.transform) + " / RootMotion " + animator.applyRootMotion);
            instance.name = Actor;
            instance.transform.SetPositionAndRotation(ground.point, Quaternion.LookRotation(-home.forward, Vector3.up));
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            if (manual)
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                EditorSceneManager.MarkSceneDirty(scene);
            }
            report?.AppendLine("Home " + Pose(home) + " / ground " + ground.collider.name + " " + ground.point.ToString("F5"));
            report?.AppendLine("Actor " + Pose(instance.transform) + " / controller " + Controller + " / RootMotion " + animator.applyRootMotion);
            return instance;
        }

        static string Pose(Transform t) => t.position.ToString("F5") + " / Euler " + t.eulerAngles.ToString("F3");

        [MenuItem(Menu, true)]
        static bool CanPlace() => !EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().path == Town;

        [MenuItem(Menu)]
        static void Preview()
        {
            if (!CanPlace()) return;
            var scene = SceneManager.GetActiveScene();
            var existing = scene.GetRootGameObjects().FirstOrDefault(g => g.name == Actor);
            if (existing) { Selection.activeGameObject = existing; return; }
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            try
            {
                Selection.activeGameObject = Place(scene, true, null);
                Undo.CollapseUndoOperations(group);
                Debug.Log("已放置樱町预览角色。按 Play 查看待机，停止后可撤销。场景尚未保存。");
            }
            catch { Undo.RevertAllDownToGroup(group); throw; }
        }

        static Bounds Geometry(GameObject actor)
        {
            var mesh = new Mesh();
            bool any = false;
            Bounds bounds = default;
            try
            {
                foreach (var r in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!r.enabled || !r.sharedMesh) continue;
                    r.BakeMesh(mesh, false);
                    var mat = r.localToWorldMatrix;
                    foreach (var v in mesh.vertices)
                    {
                        var p = mat.MultiplyPoint3x4(v);
                        if (any) bounds.Encapsulate(p);
                        else { any = true; bounds = new Bounds(p, Vector3.zero); }
                    }
                }
            }
            finally { Object.DestroyImmediate(mesh); }
            if (!any || bounds.size.y < 1 || bounds.size.y > 2.4f)
                throw new InvalidOperationException("Unexpected model size " + bounds);
            return bounds;
        }

        static void Shot(Camera cam, Transform actor, Bounds bounds, bool near, StringBuilder report, string detail = null, string output = null)
        {
            string name = output!=null ? output+".png" : detail!=null ? detail+".png" : near ? "TownNear.png" : "Town.png";
            const int w = 1280, h = 1320;
            float height = bounds.size.y;
            float distance = near ? 2.18f : 3.95f;
            var target = actor.position + Vector3.up * (bounds.min.y - actor.position.y + height * (near ? .75f : .50f));
            var eye = target + Quaternion.AngleAxis(near ? -16 : 10, Vector3.up) * actor.forward * distance
                       + Vector3.up * (near ? .11f : .24f);
            if(detail!=null){
                bool back = detail=="TownFlow", turn = detail=="TownTurn";
                var angle = back ? 154 : turn ? 56 : -16;
                target = actor.position+Vector3.up*(bounds.min.y-actor.position.y+height*(back?.764f:.862f));
                eye = target+Quaternion.AngleAxis(angle,Vector3.up)*actor.forward*distance+Vector3.up*(back?.22f:.106f);
            }
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            cam.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(height * (near ? .339f : .59f) / distance);
            if(detail!=null)cam.fieldOfView=2*Mathf.Rad2Deg*Mathf.Atan(height*(detail=="TownFlow"?.273f:.164f)/distance);
            cam.aspect = (float)w / h;
            RenderShot(cam, report, name, w, h);
        }

        static void RenderShot(Camera cam, StringBuilder report, string name, int w, int h)
        {
            report.AppendLine(name + " / camera " + Pose(cam.transform) + " / FOV " + cam.fieldOfView + " / " + w + "x" + h);
            var active = RenderTexture.active;
            var previous = cam.targetTexture;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(w, h, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(Output, name), pixels.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(pixels);
            }
        }

        // Mirror the presentation's static render settings only. Do not call gameplay,
        // weather, camera control or the presentation's Play Mode lifecycle.
        static void TownProfiles(Scene scene, Camera cam, Transform actor, Bounds bounds, StringBuilder report,
            Vector3 homePos, Quaternion homeRot, float homeFov, float homeAspect)
        {
            var component = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                .FirstOrDefault(x => x && x.GetType().Name == "TownPresentation");
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (!component || !data)
            {
                report.AppendLine("SKIP HIGH / ECO. TownPresentation or URP camera data missing.");
                return;
            }
            var source = new SerializedObject(component);
            var high = source.FindProperty("qualityPipeline")?.objectReferenceValue as UniversalRenderPipelineAsset;
            var eco = source.FindProperty("fastPipeline")?.objectReferenceValue as UniversalRenderPipelineAsset;
            var sun = source.FindProperty("sun")?.objectReferenceValue as Light;
            var grade = source.FindProperty("grade")?.objectReferenceValue as Volume;
            var view = source.FindProperty("view")?.objectReferenceValue as Camera;
            if (!high || !eco || !sun || !grade || view != cam)
            {
                report.AppendLine("SKIP HIGH / ECO. Presentation profile, light, volume or matching camera missing.");
                return;
            }
            var prior = QualitySettings.renderPipeline;
            var priorActive = GraphicsSettings.currentRenderPipeline;
            var lod = QualitySettings.lodBias;
            float global = Shader.GetGlobalFloat("_TownEco"), volume = grade.weight;
            bool post = data.renderPostProcessing;
            var shadows = sun.shadows;
            var p = cam.transform.position;
            var r = cam.transform.rotation;
            float fov = cam.fieldOfView, aspect = cam.aspect;
            report.AppendLine("Static HIGH / ECO profile comparison. Same paused pose. No Play Mode weather simulation.");
            using(var cover=new TownContact(actor.GetComponent<D15Light>()))
            foreach (bool fast in new[] { false, true })
            {
                var pipeline = fast ? eco : high;
                string group = fast ? "TownEco" : "TownHigh";
                try
                {
                    QualitySettings.renderPipeline = pipeline;
                    QualitySettings.lodBias = fast ? .74f : 1.18f;
                    grade.weight = fast ? 0f : 1f;
                    data.renderPostProcessing = !fast;
                    sun.shadows = fast ? LightShadows.Hard : LightShadows.Soft;
                    Shader.SetGlobalFloat("_TownEco", fast ? 1f : 0f);
                    report.AppendLine(group + " / " + AssetDatabase.GetAssetPath(pipeline) + " / LOD " + QualitySettings.lodBias +
                        " / grade " + grade.weight + " / post " + data.renderPostProcessing + " / shadows " + sun.shadows +
                        " / _TownEco " + Shader.GetGlobalFloat("_TownEco"));
                    Shot(cam, actor, bounds, true, report, null, group);
                    if (GraphicsSettings.currentRenderPipeline != pipeline)
                        throw new InvalidOperationException(group + " pipeline activation failed.");
                    report.AppendLine("Active profile " + GraphicsSettings.currentRenderPipeline.name + " / renderer " +
                        data.scriptableRenderer?.GetType().Name);
                    Shot(cam, actor, bounds, true, report, "TownFace", group + "Face");
                    if (!fast)
                    {
                        report.AppendLine("Contact balance passes "+cover.executions);
                        try{
                            cover.active=false;
                            Shot(cam,actor,bounds,true,report,"TownFace","TownHighRawFace");
                            Shot(cam,actor,bounds,true,report,null,"TownHighRaw");
                        }finally{cover.active=true;}
                        Shot(cam, actor, bounds, false, report, null, "TownHighFull");
                        Shot(cam, actor, bounds, true, report, "TownFlow", "TownHighFlow");
                        cam.transform.SetPositionAndRotation(homePos, homeRot);
                        cam.fieldOfView = homeFov;
                        cam.aspect = homeAspect;
                        RenderShot(cam, report, "TownHighMain.png", Mathf.Max(1, Mathf.RoundToInt(1320f * homeAspect)), 1320);
                    }
                }
                finally
                {
                    cam.transform.SetPositionAndRotation(p, r);
                    cam.fieldOfView = fov;
                    cam.aspect = aspect;
                    sun.shadows = shadows;
                    data.renderPostProcessing = post;
                    grade.weight = volume;
                    Shader.SetGlobalFloat("_TownEco", global);
                    QualitySettings.lodBias = lod;
                    QualitySettings.renderPipeline = prior;
                    report.AppendLine(group + " restored / pipeline " + (GraphicsSettings.currentRenderPipeline == priorActive) +
                        " / LOD " + QualitySettings.lodBias + " / grade " + grade.weight + " / post " + data.renderPostProcessing +
                        " / shadows " + sun.shadows + " / _TownEco " + Shader.GetGlobalFloat("_TownEco"));
                }
            }
        }

        public static void Capture()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Batch Edit Mode only.");
            Directory.CreateDirectory(Output);
            string before = Digest();
            var report = new StringBuilder();
            report.AppendLine(Town + " / Unity " + Application.unityVersion + " / Edit Mode, static Humanoid sample");
            report.AppendLine("SHA256 before " + before);
            var scene = EditorSceneManager.OpenScene(Town, OpenSceneMode.Single);
            try
            {
                var cam = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>())
                    .Single(c => c.name == "Town Camera" && c.CompareTag("MainCamera"));
                report.AppendLine("Original camera " + Pose(cam.transform) + " / FOV " + cam.fieldOfView);
                var homePos = cam.transform.position;
                var homeRot = cam.transform.rotation;
                float homeFov = cam.fieldOfView, homeAspect = cam.aspect;
                var actor = Place(scene, false, report);
                var a = actor.GetComponent<Animator>();
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.Rebind();
                a.Update(0);
                int idle = Animator.StringToHash("Base Layer.Locomotion");
                if (!a.HasState(0, idle)) throw new InvalidOperationException("Missing Locomotion");
                a.SetFloat("Speed", 0);
                a.SetFloat("ActionPlaybackSpeed", 1);
                a.Play(idle, 0, .27f);
                a.Update(0);
                if (a.GetCurrentAnimatorStateInfo(0).fullPathHash != idle)
                    throw new InvalidOperationException("Locomotion sample failed.");
                actor.GetComponent<D15Ground>().Align();
                actor.GetComponent<D14Expression>().Rebind();
                actor.GetComponent<D14Expression>().ApplyNow();
                var sim=actor.GetComponent<D14Motion>();sim.ResetMotion();
                for(int i=0;i<32;i++)sim.Step(1f/60f);
                report.AppendLine("Secondary motion warmup 32 steps, final proxy depth mm "+sim.LastDepthAfterMM.ToString("F4"));
                actor.GetComponent<D15Light>().Apply();
                var bounds = Geometry(actor);
                report.AppendLine("Locomotion / Speed 0 / phase 0.27 / geometry " + bounds + " / sole delta m " +
                                  (bounds.min.y - actor.transform.position.y).ToString("F5"));
                if(Mathf.Abs(bounds.min.y-actor.transform.position.y)>.013f)throw new InvalidOperationException("Ground contact mismatch");
                Shot(cam, actor.transform, bounds, false, report);
                Shot(cam, actor.transform, bounds, true, report);
                foreach(var k in new[]{"TownFace","TownTurn","TownFlow"}) Shot(cam,actor.transform,bounds,true,report,k);
                foreach(var lamp in Object.FindObjectsOfType<Light>().Where(g=>g.type==LightType.Directional&&g.isActiveAndEnabled))
                    report.AppendLine("Directional toward "+(-lamp.transform.forward).ToString("F4")+" strength "+lamp.intensity+" RGB "+lamp.color);
                var hair=actor.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(g=>g.sharedMaterials).First(m=>m.name=="M_Hair");
                float line=hair.GetFloat("_Ink"),fiber=hair.GetFloat("_Fiber"),rim=hair.GetFloat("_Rim");
                try{
                    hair.SetFloat("_Ink",0);
                    Shot(cam,actor.transform,bounds,true,report,"TownHairNoInk");
                    hair.SetFloat("_Ink",line); hair.SetFloat("_Fiber",0);hair.SetFloat("_Rim",0);
                    Shot(cam,actor.transform,bounds,true,report,"TownHairFlat");
                }finally{hair.SetFloat("_Ink",line); hair.SetFloat("_Fiber",fiber);hair.SetFloat("_Rim",rim);}
                TownProfiles(scene, cam, actor.transform, bounds, report, homePos, homeRot, homeFov, homeAspect);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                string after = Digest();
                report.AppendLine("Closed without saving / SHA256 after " + after);
                File.WriteAllText(Path.Combine(Output, "Town.txt"), report.ToString(), new UTF8Encoding(false));
                if (after != before) throw new InvalidOperationException("Town scene file changed during verification.");
            }
        }
    }
}
