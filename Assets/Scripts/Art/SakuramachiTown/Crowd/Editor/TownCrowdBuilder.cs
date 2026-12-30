using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sakuramachi.Crowd.Editor
{
    // Authoring data is editor-only. Players load the baked prefab and its direct asset references.
    public static class TownCrowdBuilder
    {
        const string Root = "Assets/Art/Scenes/SakuramachiTown/Crowd";
        const string Controllers = "Assets/Art/Animation/Controllers/TownCrowd";
        const string Plan = "Assets/Scripts/Art/SakuramachiTown/Crowd/Editor/TownCrowdPlan.json";
        public const string Prefab = Root + "/TownPopulation.prefab";

#pragma warning disable 0649
        [Serializable] class Recipe { public Row[] rows; }
        [Serializable] class Row
        {
            public int id;
            public string site, identity, model, activity, main, rest, greet;
            public Vector2 start, end;
            public bool phone;
            public float rate, phase, floor, yaw, seat, scale = 1;
        }
#pragma warning restore 0649

        [MenuItem("Tools/Sakuramachi/Crowd/Rebuild population prefab")]
        public static void Bake()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Use Edit Mode.");
            var rows = JsonUtility.FromJson<Recipe>(File.ReadAllText(Plan)).rows;
            if (rows.Length == 0 || rows.Select(p=>p.id).Distinct().Count()!=rows.Length)
                throw new InvalidDataException("Empty or duplicate crowd slots.");
            if (!AssetDatabase.IsValidFolder(Controllers))
                AssetDatabase.CreateFolder("Assets/Art/Animation/Controllers","TownCrowd");
            var root = new GameObject("TownPopulation");
            try
            {
                var population = root.AddComponent<TownPopulation>();
                population.neighbours = new Component[1];
                population.residents = rows.Select(row=>Create(row,root.transform)).ToArray();
                if (!PrefabUtility.SaveAsPrefabAsset(root,Prefab)) throw new IOException(Prefab);
                AssetDatabase.SaveAssets();
                Debug.Log("Crowd baked: " + rows.Length);
            }
            finally { Object.DestroyImmediate(root); }
        }

        static TownResident Create(Row row, Transform parent)
        {
            var go = new GameObject($"{row.id:00} {row.site}");
            go.transform.SetParent(parent,false);
            var end = TownCrowdLayout.Place(go.transform,row.start,row.end,row.floor,row.yaw);
            float seat = row.seat;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(row.model);
            if (!source) throw new FileNotFoundException(row.model);
            var main = Motion(row.main);
            var fit = HumanoidFit.Measure(source, main, seat/row.scale, row.start!=row.end, row.phone);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source,go.transform);
            var animator = model.GetComponentInChildren<Animator>();
            model.transform.localPosition = fit.offset * row.scale;
            model.transform.localScale *= row.scale;
            model.transform.localRotation = Quaternion.identity;
            TownCrowdMaterials.Apply(model);
            // Mesh import bounds are based on the standing bind pose. The low seated
            // poses can otherwise cull just the head and hair at close range.
            if (seat >= 0)
            {
                foreach (var part in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    part.updateWhenOffscreen = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(part);
                }
            }
            if (row.phone) Phone(animator,fit);
            if (model.GetComponentsInChildren<Collider>(true).Length!=0)
                throw new InvalidDataException("Crowd models must be collision free: "+row.model);
            animator.runtimeAnimatorController = Controller(row,main);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            var resident = go.AddComponent<TownResident>();
            resident.number = row.id;
            resident.identity = row.identity;
            resident.activity = row.activity;
            resident.body = animator;
            resident.phase = row.phase;
            resident.welcomes = !string.IsNullOrEmpty(row.greet);
            resident.localDestination = parent.InverseTransformPoint(end);
            resident.speed = fit.metresPerSecond * row.rate * row.scale;
            Debug.Log($"SLOT {row.id} {go.transform.position:F3} yaw={go.transform.eulerAngles.y:F1} seat={seat:F3} speed={resident.speed:F3}");
            return resident;
        }

        static AnimationClip Motion(string path)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c=>c.humanMotion && !c.name.StartsWith("__preview__"));
            if (!clip) throw new InvalidDataException("Missing Humanoid clip: "+path);
            return clip;
        }

        static AnimatorController Controller(Row row,AnimationClip clip)
        {
            var path = $"{Controllers}/Town_{row.id:00}.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!controller) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            foreach (var child in machine.states)
            {
                foreach (var link in child.state.transitions) Object.DestroyImmediate(link,true);
                machine.RemoveState(child.state);
                if (child.state) Object.DestroyImmediate(child.state,true);
            }
            AnimatorState Add(string name, AnimationClip motion, int line)
            {
                var state = machine.AddState(name,new Vector3(300,60+line*90,0));
                state.motion = motion;
                state.writeDefaultValues = false;
                return state;
            }
            var everyday = Add("Activity",clip,0);
            everyday.speed = row.rate;
            machine.defaultState = everyday;
            var normal = everyday;
            if (!string.IsNullOrEmpty(row.rest))
            {
                normal = Add("Breathing",Motion(row.rest),1);
                Connect(everyday,normal);
                Connect(normal,everyday);
            }
            else if (!clip.isLooping)
            {
                // The phone take has no loop flag. Blend into a second take before the last key.
                var repeat = Add("Repeat",clip,1);
                repeat.speed = row.rate;
                Connect(everyday,repeat);
                Connect(repeat,everyday);
            }
            if (!string.IsNullOrEmpty(row.greet))
                Connect(Add("Greeting", Motion(row.greet),2),normal);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static void Connect(AnimatorState from,AnimatorState to)
        {
            var change = from.AddTransition(to);
            change.hasExitTime = true;
            change.hasFixedDuration = true;
            change.duration = .32f;
            change.exitTime = 1f-change.duration*from.speed/((AnimationClip)from.motion).length;
        }

        static void Phone(Animator body,HumanoidFit.Result fit)
        {
            var grip = new GameObject("Phone").transform;
            grip.SetParent(body.GetBoneTransform(HumanBodyBones.RightHand),false);
            grip.localPosition = fit.grip;
            grip.localRotation = fit.gripRotation;
            void Part(string label,Vector3 size,Vector3 centre,Color colour)
            {
                string path = $"{Root}/Materials/Phone_{label}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat)
                {
                    mat = new Material(Shader.Find("SakuramachiTown/Crowd"));
                    mat.SetColor("_BaseColor",colour);
                    AssetDatabase.CreateAsset(mat,path);
                }
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.name = label;
                piece.transform.SetParent(grip,false);
                piece.transform.localScale = size;
                piece.transform.localPosition = centre;
                piece.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            Part("Case", new Vector3(.073f,.148f,.010f),Vector3.zero,new Color(.20f,.14f,.25f));
            Part("Screen",new Vector3(.066f,.135f,.001f),Vector3.forward*.0055f,new Color(.52f,.82f,.96f));
            Part("Lens",new Vector3(.016f,.023f,.002f),new Vector3(-.022f,.052f,-.006f),new Color(.04f,.045f,.065f));
        }
    }
}
