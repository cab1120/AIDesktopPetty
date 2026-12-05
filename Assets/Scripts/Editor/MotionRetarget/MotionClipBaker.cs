using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    internal static class MotionClipBaker
    {
        private static readonly string[] Channels = {
            "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z"
        };

        internal static AnimationClip Bake(MotionRetargetSession session, Action<string, int, int> progress = null)
        {
            var settings = session.Profile;
            int start = Mathf.Clamp(settings.firstFrame, 0, session.LastFrame);
            int end = settings.lastFrame < 0 ? session.LastFrame : Mathf.Clamp(settings.lastFrame, 0, session.LastFrame);
            if (end <= start)
                throw new InvalidOperationException("结束帧须大于起始帧。");

            int step = Mathf.Clamp(settings.frameStep, 1, end - start);
            var frames = new List<int>();
            for (int frame = start; frame < end; frame += step)
                frames.Add(frame);
            frames.Add(end);

            session.UpdateBindings();
            if (settings.lockFootContacts && !session.ContactsCurrent && session.HasLegs)
                session.AnalyzeContacts((index, count) => progress?.Invoke("分析脚部支撑", index, count));

            Transform[] joints = session.Target.Joints;
            var samples = new JointPose[frames.Count][];
            var times = new float[frames.Count];
            float origin = session.TimeAtFrame(start);
            for (int sample = 0; sample < frames.Count; sample++)
            {
                progress?.Invoke("采样动作", sample, frames.Count);
                int frame = frames[sample];
                session.Evaluate(frame, true);
                times[sample] = session.TimeAtFrame(frame) - origin;
                samples[sample] = new JointPose[joints.Length];
                for (int joint = 0; joint < joints.Length; joint++)
                    samples[sample][joint] = new JointPose(joints[joint]);
            }

            var clip = new AnimationClip { frameRate = session.Rate };
            try
            {
                var bindings = new List<EditorCurveBinding>();
                var curves = new List<AnimationCurve>();
                var values = new float[Channels.Length][];
                for (int channel = 0; channel < values.Length; channel++)
                    values[channel] = new float[frames.Count];

                for (int joint = 0; joint < joints.Length; joint++)
                {
                    progress?.Invoke("写入骨骼曲线", joint, joints.Length);
                    FillChannels(values, samples, joint);
                    JointPose rest = session.Target.Rest[joint];
                    string path = session.Target.Paths[joint];
                    if (joint == 0 || AnyPositionChanged(samples, joint, rest))
                        AddGroup(bindings, curves, path, times, values, 0, 3);
                    if (AnyRotationChanged(samples, joint, rest))
                        AddGroup(bindings, curves, path, times, values, 3, 4);
                    if (AnyScaleChanged(samples, joint, rest))
                        AddGroup(bindings, curves, path, times, values, 7, 3);
                }

                AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
                clip.EnsureQuaternionContinuity();
                var clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
                clipSettings.loopTime = settings.loopOutput;
                AnimationUtility.SetAnimationClipSettings(clip, clipSettings);
                return clip;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(clip);
                throw;
            }
        }

        private static bool AnyPositionChanged(JointPose[][] samples, int joint, JointPose rest)
        {
            foreach (var sample in samples)
                if ((sample[joint].Position - rest.Position).sqrMagnitude > 2.5e-9f)
                    return true;
            return false;
        }

        private static bool AnyRotationChanged(JointPose[][] samples, int joint, JointPose rest)
        {
            foreach (var sample in samples)
                if (Quaternion.Angle(sample[joint].Rotation, rest.Rotation) > .04f)
                    return true;
            return false;
        }

        private static bool AnyScaleChanged(JointPose[][] samples, int joint, JointPose rest)
        {
            foreach (var sample in samples)
                if ((sample[joint].Scale - rest.Scale).sqrMagnitude > 1e-8f)
                    return true;
            return false;
        }

        private static void AddGroup(List<EditorCurveBinding> bindings, List<AnimationCurve> curves,
            string path, float[] times, float[][] values, int start, int size)
        {
            for (int channel = start; channel < start + size; channel++)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), Channels[channel]));
                curves.Add(CreateCurve(times, values[channel]));
            }
        }

        private static void FillChannels(float[][] values, JointPose[][] poses, int joint)
        {
            Quaternion previous = poses[0][joint].Rotation;
            for (int i = 0; i < poses.Length; i++)
            {
                JointPose pose = poses[i][joint];
                Quaternion q = pose.Rotation;
                if (Quaternion.Dot(previous, q) < 0)
                    q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                previous = q;
                values[0][i] = pose.Position.x;
                values[1][i] = pose.Position.y;
                values[2][i] = pose.Position.z;
                values[3][i] = q.x;
                values[4][i] = q.y;
                values[5][i] = q.z;
                values[6][i] = q.w;
                values[7][i] = pose.Scale.x;
                values[8][i] = pose.Scale.y;
                values[9][i] = pose.Scale.z;
            }
        }

        private static AnimationCurve CreateCurve(float[] times, float[] values)
        {
            float first = values[0];
            bool constant = true;
            for (int i = 1; i < values.Length; i++)
            {
                if (Mathf.Abs(values[i] - first) < .0000001f)
                    continue;
                constant = false;
                break;
            }
            if (constant)
                return AnimationCurve.Constant(0, times[times.Length - 1], first);

            var keys = new Keyframe[times.Length];
            float previousSlope = 0;
            for (int i = 0; i < times.Length; i++)
            {
                float nextSlope = i + 1 < times.Length ? (values[i + 1] - values[i]) / (times[i + 1] - times[i]) : 0;
                keys[i] = new Keyframe(times[i], values[i], previousSlope, nextSlope);
                previousSlope = nextSlope;
            }
            return new AnimationCurve(keys);
        }
    }
}
