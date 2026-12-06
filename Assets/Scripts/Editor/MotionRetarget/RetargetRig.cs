using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    internal sealed class RetargetRig
    {
        internal readonly Animator Animator;
        internal readonly Transform Root;
        internal readonly Transform[] Joints;
        internal readonly string[] Paths;
        internal readonly JointPose[] Rest;
        internal readonly Vector3[] ModelRestPositions;
        internal readonly Quaternion[] ModelRestRotations;
        internal readonly Bounds RestBounds;
        internal readonly float HumanScale;

        private readonly Dictionary<string, int> indices = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<HumanBodyBones, int> humanoid = new Dictionary<HumanBodyBones, int>();

        internal RetargetRig(GameObject clone)
        {
            var animators = clone.GetComponentsInChildren<Animator>(true);
            if (animators.Length > 1)
                throw new InvalidOperationException("模型含有多个 Animator，请选择单个角色的模型资产。");
            Animator = animators.Length == 1 ? animators[0] : clone.AddComponent<Animator>();
            if (!Animator.gameObject.activeInHierarchy)
                throw new InvalidOperationException("请使用 Animator 已激活的角色模型资产。");
            Animator.runtimeAnimatorController = null;
            Animator.applyRootMotion = true;
            Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                if (behaviour && behaviour != Animator)
                    behaviour.enabled = false;
            foreach (var body in clone.GetComponentsInChildren<Rigidbody>(true))
                body.isKinematic = true;

            Root = Animator.transform;
            Joints = Root.GetComponentsInChildren<Transform>(true);
            Paths = new string[Joints.Length];
            Rest = new JointPose[Joints.Length];
            ModelRestPositions = new Vector3[Joints.Length];
            ModelRestRotations = new Quaternion[Joints.Length];
            Quaternion inverseRoot = Quaternion.Inverse(Root.rotation);
            for (int i = 0; i < Joints.Length; i++)
            {
                Transform joint = Joints[i];
                string path = AnimationUtility.CalculateTransformPath(joint, Root);
                if (indices.ContainsKey(path))
                    throw new InvalidOperationException("模型内存在重复骨骼路径：" + path);
                Paths[i] = path;
                indices.Add(path, i);
                Rest[i] = new JointPose(joint);
                ModelRestPositions[i] = Root.InverseTransformPoint(joint.position);
                ModelRestRotations[i] = inverseRoot * joint.rotation;
            }

            if (Animator.isHuman)
            {
                HumanScale = Animator.humanScale;
                for (int id = 0; id < (int)HumanBodyBones.LastBone; id++)
                {
                    var humanBone = (HumanBodyBones)id;
                    Transform bone = Animator.GetBoneTransform(humanBone);
                    if (bone)
                        humanoid.Add(humanBone, Index(AnimationUtility.CalculateTransformPath(bone, Root)));
                }
            }

            var renderers = Root.GetComponentsInChildren<Renderer>(true);
            var bounds = new Bounds(Root.position, Vector3.zero);
            if (renderers.Length != 0)
            {
                bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                    bounds.Encapsulate(renderer.bounds);
            }
            RestBounds = bounds;
        }

        internal int Index(string path) => path != null && indices.TryGetValue(path, out int index) ? index : -1;
        internal int Index(HumanBodyBones id) => humanoid.TryGetValue(id, out int index) ? index : -1;
        internal Transform Bone(HumanBodyBones id)
        {
            int index = Index(id);
            return index >= 0 ? Joints[index] : null;
        }
        internal Vector3 RootLocalDisplacement => Root.localPosition - Rest[0].Position;
        internal Quaternion RootLocalRotation => Quaternion.Inverse(Rest[0].Rotation) * Root.localRotation;

        internal void Restore(JointPose[] pose)
        {
            for (int i = 0; i < Joints.Length; i++)
                pose[i].Apply(Joints[i]);
        }

        internal List<BoneMapping> FindMappings(RetargetRig target)
        {
            var matches = new Dictionary<int, int>();
            foreach (var entry in target.humanoid)
                if (humanoid.TryGetValue(entry.Key, out int sourceIndex))
                    matches[entry.Value] = sourceIndex;

            var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < Joints.Length; i++)
            {
                string key = ShortName(Joints[i].name);
                if (!byName.TryAdd(key, i))
                    byName[key] = -1;
            }

            var result = new List<BoneMapping>();
            for (int i = 1; i < target.Joints.Length; i++)
            {
                if (!matches.TryGetValue(i, out int sourceIndex) &&
                    !byName.TryGetValue(ShortName(target.Joints[i].name), out sourceIndex))
                    continue;
                if (sourceIndex > 0)
                    result.Add(new BoneMapping { source = Paths[sourceIndex], target = target.Paths[i] });
            }
            return result;
        }

        private static string ShortName(string name)
        {
            int separator = name.LastIndexOf(':');
            return separator < 0 ? name : name.Substring(separator + 1);
        }
    }

    internal readonly struct JointPose
    {
        internal readonly Vector3 Position;
        internal readonly Quaternion Rotation;
        internal readonly Vector3 Scale;

        internal JointPose(Transform joint)
        {
            Position = joint.localPosition;
            Rotation = joint.localRotation;
            Scale = joint.localScale;
        }

        internal void Apply(Transform joint)
        {
            joint.localPosition = Position;
            joint.localRotation = Rotation;
            joint.localScale = Scale;
        }
    }

    internal sealed class MotionSampler : IDisposable
    {
        private readonly RetargetRig rig;
        private readonly AnimationClip clip;
        private readonly bool usesMecanimRoot;
        private readonly JointPose[] poses;
        private readonly AnimationModeDriver driver;
        private PlayableGraph graph;
        private JointPose sampledRoot;

        internal MotionSampler(RetargetRig rig, AnimationClip clip)
        {
            this.rig = rig;
            this.clip = clip;
            usesMecanimRoot = clip.humanMotion || AnimationUtility.GetCurveBindings(clip).Any(binding =>
                binding.type == typeof(Animator) && (binding.propertyName.StartsWith("RootT.", StringComparison.Ordinal) ||
                binding.propertyName.StartsWith("RootQ.", StringComparison.Ordinal) ||
                binding.propertyName.StartsWith("MotionT.", StringComparison.Ordinal) ||
                binding.propertyName.StartsWith("MotionQ.", StringComparison.Ordinal)));
            // Literal skeletal curves must bypass the Avatar's humanoid pose reconstruction and scale.
            if (!clip.humanMotion)
                rig.Animator.avatar = null;
            rig.Animator.applyRootMotion = usesMecanimRoot;
            if (!usesMecanimRoot)
                return;

            sampledRoot = rig.Rest[0];
            poses = new JointPose[rig.Joints.Length];
            driver = ScriptableObject.CreateInstance<AnimationModeDriver>();
            driver.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                graph = PlayableGraph.Create("Motion Retarget");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                var output = AnimationPlayableOutput.Create(graph, "Motion", rig.Animator);
                output.SetSourcePlayable(playable);
                graph.Play();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Sample(float time)
        {
            if (!usesMecanimRoot)
            {
                rig.Restore(rig.Rest);
                clip.SampleAnimation(rig.Root.gameObject, time);
                return;
            }

            if (AnimationMode.InAnimationMode() && !AnimationMode.InAnimationMode(driver))
                throw new InvalidOperationException("请先退出其他动画窗口的预览或录制，再建立动作预览。");

            rig.Restore(rig.Rest);
            // Mecanim moves the root by the change since the graph's previous sample.
            sampledRoot.Apply(rig.Root);
            AnimationMode.StartAnimationMode(driver);
            try
            {
                AnimationMode.BeginSampling();
                try
                {
                    AnimationMode.SamplePlayableGraph(graph, 0, time);
                }
                finally
                {
                    AnimationMode.EndSampling();
                }
                for (int i = 0; i < poses.Length; i++)
                    poses[i] = new JointPose(rig.Joints[i]);
                sampledRoot = poses[0];
            }
            finally
            {
                AnimationMode.StopAnimationMode(driver);
            }
            rig.Restore(poses);
        }

        public void Dispose()
        {
            if (graph.IsValid())
                graph.Destroy();
            if (driver)
                UnityEngine.Object.DestroyImmediate(driver);
        }
    }
}
