using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sakuramachi.Town
{
    // Retarget corrections for the D14 avatar. Keep the original imported takes, timings
    // and stride tables available to the planner. Only the controller uses the pose edits.
    public static class NpcPoseAuthoring
    {
        const string Data = "Assets/Art/Animation/D14Town/";
        const string Folder = Data + "Poses";
        const string Breath = "Assets/Art/Animation/Kawaii/Clips/@KA_Idle01_breathing.FBX";

        [MenuItem("Tools/Sakuramachi Town/D14/Bake posture clips")]
        public static void Bake()
        {
            var p = NpcMotionCalibrator.Load<NpcMotionProfile>(Data + "D14MotionProfile.asset");
            Apply((AnimatorController)p.controller, p);
        }

        internal static void Apply(AnimatorController controller, NpcMotionProfile profile)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Data.TrimEnd('/'), "Poses");
            var model = Object.Instantiate(NpcMotionCalibrator.Load<GameObject>(NpcMotionCalibrator.Model));
            try
            {
                var rig = model.GetComponent<Animator>();
                rig.runtimeAnimatorController = controller;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0);
                Bind(controller, profile, rig);
            }
            finally { Object.DestroyImmediate(model); }
        }

        static void Bind(AnimatorController controller, NpcMotionProfile profile, Animator rig)
        {
            var machine = controller.layers[0].stateMachine;
            AnimatorState State(string key) => machine.states.Single(x => x.state.name == key).state;
            var forward = (BlendTree)State("Forward").motion;
            var clips = forward.children;
            clips[0].motion = Edit(rig, profile.soles, "Walk01", profile.Find("Walk01").clip);
            clips[1].motion = Edit(rig, profile.soles, "Run02", profile.Find("Run02").clip);
            forward.children = clips;
            EditorUtility.SetDirty(forward);
            foreach (var take in profile.takes)
            {
                if (take.name != "Idle" && !take.name.Contains("_Start") && !take.name.Contains("_Stop")) continue;
                var state = State(take.name);
                state.motion = Edit(rig, profile.soles, take.name, take.clip);
                EditorUtility.SetDirty(state);
            }

            var breath = AssetDatabase.LoadAllAssetsAtPath(Breath).OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
            var breathing = machine.states.FirstOrDefault(x => x.state.name == "Breathing").state;
            if (!breathing) breathing = machine.AddState("Breathing", new Vector3(300, 720));
            breathing.motion = Edit(rig, profile.soles, "Breathing", breath);
            var idle = State("Idle");
            var transition = breathing.transitions.FirstOrDefault(t => t.destinationState == idle);
            if (!transition) transition = breathing.AddTransition(idle);
            transition.hasExitTime = true;
            transition.exitTime = .80f / breath.length;
            transition.hasFixedDuration = true;
            transition.duration = 1.45f;
            transition.offset = 0;
            EditorUtility.SetDirty(transition);
            EditorUtility.SetDirty(breathing);
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        static AnimationClip Edit(Animator rig, NpcMotionProfile.Sole[] soles, string name, AnimationClip source)
        {
            if (!source.isHumanMotion) throw new InvalidOperationException(name + " needs a Humanoid take");
            var copy = Object.Instantiate(source);
            copy.name = name;
            copy.hideFlags = HideFlags.None;
            bool idle = name == "Idle";
            float[] times = idle ? IdleClock(source.length) : null;
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (var b in AnimationUtility.GetCurveBindings(source))
            {
                string key = b.propertyName;
                if (key.StartsWith("Left ") || key.StartsWith("Right ")) key = key.Substring(key.IndexOf(' ') + 1);
                Grade(key, name, out float scale, out float offset);
                if (!idle && scale == 1 && offset == 0) continue;
                var curve = AnimationUtility.GetEditorCurve(source, b);
                if (idle) curve = EaseIdle(curve, times, source.length);
                if (scale != 1 || offset != 0)
                {
                    var keys = curve.keys;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        keys[i].value = keys[i].value * scale + offset;
                        keys[i].inTangent *= scale;
                        keys[i].outTangent *= scale;
                    }
                    curve.keys = keys;
                }
                bindings.Add(b);
                curves.Add(curve);
            }
            AnimationUtility.SetEditorCurves(copy, bindings.ToArray(), curves.ToArray());
            if (!idle && name != "Breathing") AlignSwing(rig, soles, copy, name == "Walk01" || name == "Run02");
            AlignFootGoals(copy, name);
            var settings = AnimationUtility.GetAnimationClipSettings(source);
            if (idle) settings.stopTime = (times.Length - 1) / 30f;
            AnimationUtility.SetAnimationClipSettings(copy, settings);
            string file = Folder + "/" + name + ".anim";
            var result = AssetDatabase.LoadAssetAtPath<AnimationClip>(file);
            if (!result)
            {
                AssetDatabase.CreateAsset(copy, file);
                result = copy;
            }
            else
            {
                EditorUtility.CopySerialized(copy, result);
                Object.DestroyImmediate(copy);
                EditorUtility.SetDirty(result);
            }
            if (!idle && Mathf.Abs(result.length - source.length) > .001f)
                throw new InvalidOperationException("Changed stride duration " + name);
            return result;
        }

        // Humanoid foot goals are stored separately from muscle curves. If these
        // stay in the source stance, enabling IK at contact snaps the ankle back.
        static void AlignFootGoals(AnimationClip clip, string take)
        {
            bool idle = take == "Idle", breath = take == "Breathing";
            bool running = take.StartsWith("Run", StringComparison.Ordinal);
            float toe = breath ? 19 : running ? 17.5f : 16.5f;
            float spread = idle ? 0 : breath ? .01f : running ? .022f : .015f;
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (int side in new[] { -1, 1 })
            {
                string foot = side < 0 ? "LeftFoot" : "RightFoot";
                var yaw = Quaternion.AngleAxis(side * toe, Vector3.up);
                var q = new AnimationCurve[4];
                for (int i = 0; i < 4; i++)
                {
                    var key = EditorCurveBinding.FloatCurve("", typeof(Animator), foot + "Q." + "xyzw"[i]);
                    q[i] = AnimationUtility.GetEditorCurve(clip, key);
                    bindings.Add(key);
                }
                for (int i = 0; i < 4; i++)
                {
                    var keys = q[i].keys;
                    for (int k = 0; k < keys.Length; k++)
                    {
                        float t = keys[k].time;
                        var rot = new Quaternion(q[0].Evaluate(t), q[1].Evaluate(t), q[2].Evaluate(t), q[3].Evaluate(t));
                        keys[k].value = (yaw * rot)[i];
                    }
                    var curve = new AnimationCurve(keys);
                    for (int k = 0; k < keys.Length; ++k) curve.SmoothTangents(k, 0);
                    curves.Add(curve);
                }
                if (spread == 0) continue;
                var x = EditorCurveBinding.FloatCurve("", typeof(Animator), foot + "T.x");
                var positions = AnimationUtility.GetEditorCurve(clip, x).keys;
                for (int i = 0; i < positions.Length; ++i) positions[i].value += side * spread;
                bindings.Add(x);
                curves.Add(new AnimationCurve(positions));
            }
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
        }

        // Work on the actual D14 skeleton. With a bent knee a constant anatomical
        // twist does not give a constant shoe heading. Measure the response to a
        // small change on this pose, then remove most of the lateral error.
        static void AlignSwing(Animator rig, NpcMotionProfile.Sole[] soles, AnimationClip clip, bool loop)
        {
            const float probe = .08f;
            var test = Object.Instantiate(clip);
            try
            {
                foreach (bool right in new[] { false, true })
                {
                    var foot = rig.GetBoneTransform(right ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
                    var toe = rig.GetBoneTransform(right ? HumanBodyBones.RightToes : HumanBodyBones.LeftToes);
                    string side = right ? "Right " : "Left ";
                    var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), side + "Lower Leg Twist In-Out");
                    var original = AnimationUtility.GetEditorCurve(clip, binding);
                    var keys = original.keys;
                    for (int i = 0; i < keys.Length; i++) keys[i].value += probe;
                    AnimationUtility.SetEditorCurve(test, binding, new AnimationCurve(keys));

                    // The toe bone slopes down even in a flat shoe. Use the actual
                    // heel and toe box from the same sole probes as contact IK.
                    var shoe = Array.FindAll(soles, p => p.right == right);
                    float lo = shoe.Min(p => p.footLocal.z), hi = shoe.Max(p => p.footLocal.z);
                    var heel = Array.FindAll(shoe, p => p.footLocal.z <= Mathf.Lerp(lo, hi, .15f));
                    var tip = Array.FindAll(shoe, p => p.footLocal.z >= Mathf.Lerp(lo, hi, .85f));
                    Vector3 Center(NpcMotionProfile.Sole[] points)
                    {
                        Vector3 sum = Vector3.zero;
                        foreach (var p in points)
                            sum += Vector3.Lerp(foot.TransformPoint(p.footLocal), toe.TransformPoint(p.toeLocal), p.toeWeight);
                        return sum / points.Length;
                    }

                    float SideError(AnimationClip sample, float t)
                    {
                        sample.SampleAnimation(rig.gameObject, t);
                        var axis = rig.transform.InverseTransformDirection(Center(tip) - Center(heel)).normalized;
                        // Use lateral distance rather than yaw, which becomes undefined at vertical.
                        return (right ? axis.x : -axis.x) - .046f * axis.z;
                    }

                    keys = original.keys;
                    var delta = new float[keys.Length];
                    for (int i = 0; i < keys.Length; i++)
                    {
                        float x = SideError(clip, keys[i].time);
                        float slope = (SideError(test, keys[i].time) - x) / probe;
                        delta[i] = Mathf.Clamp(-.92f * x * slope / (slope * slope + .05f), -.19f, .22f);
                    }
                    int last = keys.Length - 1;
                    float At(int i) => delta[loop ? (i + last) % last : Mathf.Clamp(i, 0, last)];
                    float Smooth(int i) => (At(i - 1) + 4 * At(i) + At(i + 1)) / 6;
                    for (int i = 0; i <= last; i++)
                    {
                        keys[i].value += Smooth(i);
                        float slope = (Smooth(i + 1) - Smooth(i - 1)) * .5f * clip.frameRate;
                        keys[i].inTangent += slope;
                        keys[i].outTangent += slope;
                    }
                    AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(keys));
                }
            }
            finally { Object.DestroyImmediate(test); }
        }

        // Muscle values use mirrored anatomical axes. Spread from the hip and split
        // external rotation between femur and shin so the knee follows the instep.
        static void Grade(string key, string take, out float scale, out float offset)
        {
            bool run = take.StartsWith("Run", StringComparison.Ordinal);
            bool idle = take == "Idle";
            bool breathing = take == "Breathing";
            scale = 1;
            offset = 0;
            switch (key)
            {
                case "Upper Leg In-Out": offset = idle ? 0 : breathing ? .032f : run ? .092f : .052f; break;
                case "Upper Leg Twist In-Out": offset = breathing ? .14f : idle ? .06f : .072f; break;
                case "Lower Leg Twist In-Out": offset = breathing ? .085f : idle ? .136f : run ? .11f : .13f; break;
                case "Hand In-Out": scale = idle ? .76f : .55f; break;
                case "Hand Down-Up": scale = idle ? .85f : .6f; break;
            }
            if (idle || breathing) return;
            switch (key)
            {
                case "Shoulder Down-Up": scale = run ? .54f : .85f; offset = -.04f; break;
                case "Shoulder Front-Back": scale = run ? .75f : .88f; break;
                case "Arm Down-Up": offset = run ? .14f : .02f; break;
                case "Arm Twist In-Out": offset = run ? .115f : 0; break;
                case "Arm Front-Back": scale = run ? .9f : 1f; break;
                case "Forearm Stretch": offset = run ? .035f : -.085f; break;
                case "Forearm Twist In-Out": scale = .78f; break;
                case "Chest Front-Back": offset = run ? -.06f : .05f; break;
                case "Spine Front-Back": offset = run ? -.025f : -.055f; break;
            }
        }

        // Source idle is 278 frames at 30 Hz. Integrate a continuous time stretch
        // around the four weight transfers, then invert once for every channel.
        static float[] IdleClock(float duration)
        {
            int n = Mathf.RoundToInt(duration * 120);
            var clock = new float[n + 1];
            for (int i = 1; i <= n; i++)
            {
                float f = (i - .5f) / n * 278;
                float Window(float centre, float sigma)
                {
                    float d = Mathf.Abs(f - centre);
                    d = Mathf.Min(d, 278 - d) / sigma;
                    return Mathf.Exp(-.5f * d * d);
                }
                float stretch = 1.19f + 1.18f * Window(48, 6) + .85f * Window(107, 9)
                                      + 1.6f * Window(190, 7) + 2.05f * Window(272, 6);
                clock[i] = clock[i-1] + duration * stretch / n;
            }
            int last = Mathf.RoundToInt(clock[n] * 30);
            var samples = new float[last + 1];
            int j = 1;
            for (int i = 0; i <= last; ++i)
            {
                float t = clock[n] * i / last;
                while (j < n && clock[j] < t) ++j;
                samples[i] = duration * (j - 1 + Mathf.InverseLerp(clock[j-1], clock[j], t)) / n;
            }
            return samples;
        }

        static AnimationCurve EaseIdle(AnimationCurve input, float[] times, float period)
        {
            // A symmetric kernel removes one-frame key spikes without delaying
            // the hands relative to the hips. Sample across the loop seam.
            var keys = new Keyframe[times.Length];
            float At(float t) => input.Evaluate(Mathf.Repeat(t, period));
            for (int i = 0; i < keys.Length; ++i)
            {
                float t = times[i], h = 1f / 30;
                float value = (At(t-2*h) + 4*At(t-h) + 6*At(t) + 4*At(t+h) + At(t+2*h)) / 16;
                keys[i] = new Keyframe(i * h, value);
            }
            int last = keys.Length - 1;
            for (int i = 0; i <= last; ++i)
            {
                float slope = (keys[(i + 1) % last].value - keys[(i + last - 1) % last].value) * 15;
                keys[i].inTangent = keys[i].outTangent = slope;
            }
            return new AnimationCurve(keys);
        }
    }
}
