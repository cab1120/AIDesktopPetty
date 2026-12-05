using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    internal sealed class MotionRetargetSession : IDisposable
    {
        internal readonly PreviewRenderUtility View;
        internal readonly RetargetRig Target;
        internal readonly RetargetRig Source;
        internal readonly MotionRetargetProfile Profile;
        internal readonly Vector3 FocusOffset;
        internal readonly float CameraSize;
        internal readonly float RestGround;

        private MotionSampler sampler;
        private Scene sourceScene;
        private Quaternion firstHead;
        private Quaternion firstNeck;
        private readonly Limb leftLeg;
        private readonly Limb rightLeg;
        private readonly Limb leftArm;
        private readonly Limb rightArm;
        private readonly int[] map;
        private readonly BoneAdjustment[] edits;
        private FootContacts contacts;
        private string analyzedSettings;

        internal float Rate => Profile.clip.frameRate;
        internal int LastFrame => Mathf.Max(1, Mathf.CeilToInt(Profile.clip.length * Rate - .0001f));
        internal float Ground => RestGround + Profile.groundHeight;
        internal bool HasLegs => leftLeg.Valid && rightLeg.Valid;
        internal bool HasArms => leftArm.Valid && rightArm.Valid;
        internal bool CanMatchSourceFeet => HasLegs && Source != null
            && map[Target.Index(HumanBodyBones.LeftFoot)] > 0 && map[Target.Index(HumanBodyBones.RightFoot)] > 0;
        internal bool ContactsCurrent => contacts != null && analyzedSettings == EditorJsonUtility.ToJson(Profile);
        internal int ContactCount => ContactsCurrent ? contacts.Count : 0;

        internal MotionRetargetSession(MotionRetargetProfile settings)
        {
            Profile = settings;
            if (!settings.target || !settings.clip)
                throw new InvalidOperationException("请选择目标模型和源动作。");
            if (settings.clip.legacy || settings.clip.length <= 0f || settings.clip.frameRate <= 0f)
                throw new InvalidOperationException("请选择有时长的 Mecanim 动作。FBX 的 Rig 可设为 Humanoid 或 Generic。");
            if (settings.input == MotionInput.SourceSkeleton && !settings.source)
                throw new InvalidOperationException("骨架映射模式需要选择源模型。");
            if (settings.input == MotionInput.Humanoid && !settings.clip.humanMotion)
                throw new InvalidOperationException("Humanoid 模式需要 Humanoid 动作。Generic 动作可使用骨架映射或接管模式。");

            View = new PreviewRenderUtility();
            try
            {
                Target = new RetargetRig(View.InstantiatePrefabInScene(settings.target));
                if (settings.input == MotionInput.SourceSkeleton)
                {
                    sourceScene = EditorSceneManager.NewPreviewScene();
                    Source = new RetargetRig((GameObject)PrefabUtility.InstantiatePrefab(settings.source, sourceScene));
                }
                var sampled = Source ?? Target;
                if (settings.clip.humanMotion && !sampled.Animator.isHuman)
                    throw new InvalidOperationException("采样 Humanoid 动作需要有效的 Humanoid Avatar。");
                sampler = new MotionSampler(sampled, settings.clip);

                map = new int[Target.Joints.Length];
                edits = new BoneAdjustment[Target.Joints.Length];
                leftLeg = new Limb(Target, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
                rightLeg = new Limb(Target, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
                leftArm = new Limb(Target, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
                rightArm = new Limb(Target, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
                RestGround = HasLegs
                    ? Mathf.Min(leftLeg.End.position.y, rightLeg.End.position.y) - .08f
                    : Target.RestBounds.min.y;
                FocusOffset = Target.RestBounds.center - Target.Root.position;
                CameraSize = Mathf.Max(Target.RestBounds.size.magnitude * .5f, .3f);
                if (Target.RestBounds.size.sqrMagnitude < .01f)
                {
                    FocusOffset = (RestGround - Target.Root.position.y + .8f) * Vector3.up;
                    CameraSize = 1.1f;
                }

                UpdateBindings();
                RefreshReference();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal List<BoneMapping> AutoMap() => Source?.FindMappings(Target) ?? new List<BoneMapping>();

        internal void RefreshReference()
        {
            SampleBase(0);
            firstHead = ModelRotation(HumanBodyBones.Head);
            firstNeck = ModelRotation(HumanBodyBones.Neck);
            contacts = null;
        }

        internal void UpdateBindings()
        {
            Array.Fill(map, -1);
            Array.Clear(edits, 0, edits.Length);
            if (Source != null)
                foreach (var entry in Profile.mappings)
                {
                    int dst = Target.Index(entry.target);
                    if (dst > 0)
                        map[dst] = Source.Index(entry.source);
                }

            foreach (var entry in Profile.adjustments)
            {
                int dst = Target.Index(entry.path);
                if (dst > 0)
                    edits[dst] = entry;
            }
        }

        internal float TimeAtFrame(int frame) => Mathf.Min(frame / Rate, Profile.clip.length);

        internal void Evaluate(int frame, bool corrected)
        {
            SampleBase(TimeAtFrame(frame));
            if (!corrected)
                return;

            ApplyAdjustments();
            if (CanMatchSourceFeet && Profile.sourceFootPositions)
            {
                MatchFoot(leftLeg, HumanBodyBones.LeftFoot);
                MatchFoot(rightLeg, HumanBodyBones.RightFoot);
            }
            if (HasLegs)
            {
                var support = Profile.lockFootContacts && ContactsCurrent ? contacts : null;
                FitFoot(leftLeg, support?.Left, frame);
                FitFoot(rightLeg, support?.Right, frame);
            }
        }

        internal void AnalyzeContacts(Action<int, int> progress = null)
        {
            if (!HasLegs)
                throw new InvalidOperationException("脚部分析需要目标 Avatar 的左右大腿、小腿和脚骨。");

            var left = new Vector3[LastFrame + 1];
            var right = new Vector3[left.Length];
            for (int frame = 0; frame < left.Length; frame++)
            {
                progress?.Invoke(frame, left.Length);
                SampleBase(TimeAtFrame(frame));
                ApplyAdjustments();
                if (CanMatchSourceFeet && Profile.sourceFootPositions)
                {
                    MatchFoot(leftLeg, HumanBodyBones.LeftFoot);
                    MatchFoot(rightLeg, HumanBodyBones.RightFoot);
                }
                left[frame] = leftLeg.End.position;
                right[frame] = rightLeg.End.position;
            }

            contacts = new FootContacts(left, right, Ground + Profile.ankleHeightCm * .01f,
                Profile.contactHeightCm * .01f, Profile.contactSpeedCm * .01f, Rate);
            analyzedSettings = EditorJsonUtility.ToJson(Profile);
        }

        private void SampleBase(float time)
        {
            sampler.Sample(time);
            if (Source == null)
                return;

            Target.Restore(Target.Rest);
            float scale = BodyScale();
            Target.Root.localPosition += Source.RootLocalDisplacement * scale;
            Target.Root.localRotation *= Source.RootLocalRotation;
            Quaternion inverse = Quaternion.Inverse(Source.Root.rotation);
            Quaternion sampledRoot = Target.Root.rotation;
            int hips = Target.Index(HumanBodyBones.Hips);

            for (int i = 1; i < map.Length; i++)
            {
                int src = map[i];
                if (src < 1)
                    continue;

                Transform joint = Target.Joints[i];
                Quaternion delta = inverse * Source.Joints[src].rotation * Quaternion.Inverse(Source.ModelRestRotations[src]);
                joint.rotation = sampledRoot * delta * Target.ModelRestRotations[i];
                if (i == hips)
                    joint.position = Target.Root.TransformPoint(Target.ModelRestPositions[i] + SourceDisplacement(src) * scale);
            }
        }

        private void ApplyAdjustments()
        {
            var root = Target.Root;
            var yaw = Quaternion.Euler(0, Profile.yaw, 0);
            Vector3 origin = WorldRestRoot();
            root.position = origin + yaw * ((root.position - origin) * Profile.translationScale) + Profile.rootOffset;
            root.rotation = yaw * root.rotation;
            Transform chest = Target.Bone(HumanBodyBones.Chest) ?? Target.Bone(HumanBodyBones.UpperChest);
            RotateInModel(chest, Quaternion.Euler(Profile.chestDegrees));

            int neckIndex = Target.Index(HumanBodyBones.Neck);
            int headIndex = Target.Index(HumanBodyBones.Head);
            Quaternion neckCorrection = Quaternion.identity;
            if (neckIndex >= 0)
            {
                neckCorrection = Quaternion.Slerp(Quaternion.identity,
                    Target.ModelRestRotations[neckIndex] * Quaternion.Inverse(firstNeck), Mathf.Clamp01(Profile.neckReference));
                RotateInModel(Target.Joints[neckIndex], Quaternion.Euler(Profile.neckDegrees) * neckCorrection);
            }

            if (headIndex >= 0)
            {
                Quaternion headCorrection = Quaternion.Slerp(Quaternion.identity,
                    Target.ModelRestRotations[headIndex] * Quaternion.Inverse(neckCorrection * firstHead),
                    Mathf.Clamp01(Profile.headReference));
                RotateInModel(Target.Joints[headIndex], Quaternion.Euler(Profile.headDegrees) * headCorrection);
            }

            ApplyHeadLift(neckIndex, headIndex);
            ApplyFingerStrength();
            if (HasArms && !Mathf.Approximately(Profile.handSpacing, 1))
            {
                Vector3 center = (leftArm.End.position + rightArm.End.position) * .5f;
                leftArm.Solve(center + (leftArm.End.position - center) * Profile.handSpacing);
                rightArm.Solve(center + (rightArm.End.position - center) * Profile.handSpacing);
            }
            ApplyBoneEdits();
        }

        private void ApplyHeadLift(int neck, int head)
        {
            if (head < 0 || Mathf.Approximately(Profile.headLiftCm, 0))
                return;
            Vector3 offset = Target.Root.up * (Profile.headLiftCm * .01f);
            float share = neck < 0 ? 0 : Mathf.Clamp01(Profile.neckLiftShare);
            if (neck >= 0)
                Target.Joints[neck].position += offset * share;
            Target.Joints[head].position += offset * (1f - share);
        }

        private void ApplyFingerStrength()
        {
            if (Mathf.Approximately(Profile.fingerStrength, 1))
                return;
            for (int id = (int)HumanBodyBones.LeftThumbProximal; id <= (int)HumanBodyBones.RightLittleDistal; id++)
            {
                int index = Target.Index((HumanBodyBones)id);
                if (index >= 0)
                {
                    var bone = Target.Joints[index];
                    bone.localRotation = Quaternion.Slerp(Target.Rest[index].Rotation, bone.localRotation, Profile.fingerStrength);
                }
            }
        }

        private void ApplyBoneEdits()
        {
            for (int i = 1; i < edits.Length; i++)
            {
                var edit = edits[i];
                if (edit == null || (edit.position == Vector3.zero && edit.degrees == Vector3.zero))
                    continue;
                var joint = Target.Joints[i];
                Quaternion rotation = Quaternion.Euler(edit.degrees);
                if (edit.space == OffsetSpace.Bone)
                {
                    joint.position += joint.rotation * edit.position;
                    joint.localRotation *= rotation;
                }
                else
                {
                    joint.position += edit.position;
                    joint.rotation = rotation * joint.rotation;
                }
            }
        }

        private Vector3 WorldRestRoot()
        {
            return Target.Root.parent ? Target.Root.parent.TransformPoint(Target.Rest[0].Position) : Target.Rest[0].Position;
        }

        private void FitFoot(Limb limb, FootContactTrack support, int frame)
        {
            Vector3 goal = limb.End.position;
            if (Profile.groundFeet)
                goal.y = Mathf.Max(goal.y, Ground + Profile.ankleHeightCm * .01f);
            if (support != null && support.TryGet(frame, Rate, out var anchor, out float weight))
            {
                goal.x = Mathf.Lerp(goal.x, anchor.x, weight);
                goal.z = Mathf.Lerp(goal.z, anchor.z, weight);
            }
            if ((goal - limb.End.position).sqrMagnitude > .00000001f)
                limb.Solve(goal);
        }

        private void MatchFoot(Limb limb, HumanBodyBones foot)
        {
            int dst = Target.Index(foot);
            int src = map[dst];
            if (src < 1)
                return;
            var position = Target.ModelRestPositions[dst] + SourceDisplacement(src) * BodyScale();
            limb.Solve(Target.Root.TransformPoint(position));
        }

        private Vector3 SourceDisplacement(int index)
        {
            return Source.Root.InverseTransformPoint(Source.Joints[index].position) - Source.ModelRestPositions[index];
        }

        private float BodyScale()
        {
            if (Target.HumanScale > .01f && Source.HumanScale > .01f)
                return Target.HumanScale / Source.HumanScale;
            return 1;
        }

        private Quaternion ModelRotation(HumanBodyBones id)
        {
            Transform bone = Target.Bone(id);
            return bone ? Quaternion.Inverse(Target.Root.rotation) * bone.rotation : Quaternion.identity;
        }

        private void RotateInModel(Transform bone, Quaternion offset)
        {
            if (bone)
            {
                Quaternion basis = Target.Root.rotation;
                bone.rotation = basis * offset * Quaternion.Inverse(basis) * bone.rotation;
            }
        }

        public void Dispose()
        {
            sampler?.Dispose();
            sampler = null;
            if (sourceScene.IsValid())
                EditorSceneManager.ClosePreviewScene(sourceScene);
            View.Cleanup();
        }
    }
}
