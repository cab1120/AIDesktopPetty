using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Daps15
{
    // Editor-side self-test. No AssetDatabase operations or scene/asset saves.
    public static class D14HumanCheck
    {
        static void Check(bool ok, string context)
        {
            if (!ok) throw new InvalidOperationException("D14 Humanoid: " + context);
        }

        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);

        // Independently check the actual transforms returned by the instantiated
        // Animator. Names in the FBX file alone cannot establish Humanoid validity.
        static string Expected(string slot)
        {
            if (slot == "Jaw") return null;
            if (!slot.StartsWith("Left", StringComparison.Ordinal) &&
                !slot.StartsWith("Right", StringComparison.Ordinal)) return "J_Bip_C_" + slot;
            string part = slot.Substring(slot[0] == 'L' ? 4 : 5);
            if (part == "Eye") return "J_Adj_" + slot[0] + "_FaceEye";
            if (part == "Toes") part = "ToeBase";
            part = part.Replace("Proximal", "1").Replace("Intermediate", "2").Replace("Distal", "3");
            return "J_Bip_" + slot[0] + "_" + part;
        }

        static int VerifySlots(Animator a)
        {
            var seen = new HashSet<Transform>();
            for (int i = 0; i < (int)HumanBodyBones.LastBone; ++i)
            {
                var slot = (HumanBodyBones)i;
                string expected = Expected(slot.ToString());
                if (expected == null) continue;
                Transform bone = a.GetBoneTransform(slot);
                Check(bone != null, "unbound " + slot);
                Check(bone.name == expected, slot + " bound to " + bone.name + ", expected " + expected);
                Check(bone.IsChildOf(a.transform) && seen.Add(bone), "detached or reused " + slot);
            }
            Check(seen.Count == 54, "mapped count " + seen.Count);
            return seen.Count;
        }

        static HumanPose Read(HumanPoseHandler handler)
        {
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            Check(pose.muscles != null && pose.muscles.Length == HumanTrait.MuscleCount, "missing muscles");
            foreach (float v in pose.muscles) Check(Finite(v), "invalid muscle output");
            Check(Finite(pose.bodyPosition.sqrMagnitude) && Finite(Quaternion.Dot(pose.bodyRotation, pose.bodyRotation)),
                  "invalid body pose");
            return pose;
        }

        static string Exercise(Animator a, HumanPoseHandler handler, HumanPose neutral, string muscle,
                               HumanBodyBones jointSlot, HumanBodyBones endSlot, float amount)
        {
            int index = Array.IndexOf(HumanTrait.MuscleName, muscle);
            Check(index >= 0, "missing muscle " + muscle);
            Transform joint = a.GetBoneTransform(jointSlot);
            Transform tip = a.GetBoneTransform(endSlot);
            handler.SetHumanPose(ref neutral);
            var before = Read(handler);
            Quaternion rest = joint.localRotation;
            // Check a segment relative to its parent. Root motion, world orientation,
            // FBX centimetres, and outer prefab scale must not look like limb motion.
            Vector3 start = joint.parent.InverseTransformVector(tip.position - joint.position);
            Check(start.sqrMagnitude > 0f, "zero segment " + jointSlot);

            var target = neutral;
            target.muscles = (float[])neutral.muscles.Clone();
            target.muscles[index] = amount;
            handler.SetHumanPose(ref target);
            var after = Read(handler);
            float response = after.muscles[index] - before.muscles[index];
            float rotation = Quaternion.Angle(rest, joint.localRotation);
            Vector3 end = joint.parent.InverseTransformVector(tip.position - joint.position);
            float swing = Vector3.Angle(start, end);
            Check(Mathf.Abs(response - amount) < .12f, muscle + " requested " + amount + ", read delta " + response);
            Check(rotation > 2f && swing > 2f, muscle + " failed to drive the limb");

            handler.SetHumanPose(ref neutral);
            var recovered = Read(handler);
            float residual = Quaternion.Angle(rest, joint.localRotation);
            Check(residual < .5f && Mathf.Abs(recovered.muscles[index] - before.muscles[index]) < .01f,
                  muscle + " did not return to baseline");
            return string.Format(CultureInfo.InvariantCulture,
                "{0} input={1:F3} readDelta={2:F3} joint={3:F2}deg swing={4:F2}deg reset={5:F3}deg",
                muscle, amount, response, rotation, swing, residual);
        }

        public static string Verify(GameObject instance)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            var holder = new GameObject("D14 transient humanoid check") { hideFlags = HideFlags.HideAndDontSave };
            holder.SetActive(false);
            try
            {
                var clone = UnityEngine.Object.Instantiate(instance, holder.transform, false);
                clone.name = instance.name;
                var a = clone.GetComponentInChildren<Animator>(true);
                Check(a != null && a.avatar != null && a.avatar.isValid && a.avatar.isHuman, "invalid or absent Avatar");
                foreach (var b in clone.GetComponentsInChildren<Behaviour>(true))
                    if (b != null && b != a) b.enabled = false;
                foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                if (a.transform.parent != holder.transform) a.transform.SetParent(holder.transform, false);
                a.transform.localPosition = Vector3.zero;
                a.transform.localRotation = Quaternion.identity;
                a.transform.localScale = Vector3.one;
                a.runtimeAnimatorController = null;
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.enabled = true;
                a.gameObject.SetActive(true);
                holder.SetActive(true);
                a.Rebind();
                Check(a.isHuman && Finite(a.humanScale) && a.humanScale > 0f, "invalid Animator or human scale");
                int slots = VerifySlots(a);
                using (var handler = new HumanPoseHandler(a.avatar, a.transform))
                {
                    // A zero-muscle reference is reproducible, unlike an arbitrary T-pose
                    // that may be close to an anatomical limit. Keep native body coordinates.
                    var neutral = Read(handler);
                    neutral.muscles = new float[HumanTrait.MuscleCount];
                    string arm = Exercise(a, handler, neutral, "Left Arm Front-Back",
                                          HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, .38f);
                    string knee = Exercise(a, handler, neutral, "Right Lower Leg Stretch",
                                           HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -.42f);
                    return string.Format(CultureInfo.InvariantCulture,
                        "Humanoid PASS {0}/54, humanScale={1:F5}, muscles={2} | {3} | {4}",
                        slots, a.humanScale, HumanTrait.MuscleCount, arm, knee);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }
    }
}


