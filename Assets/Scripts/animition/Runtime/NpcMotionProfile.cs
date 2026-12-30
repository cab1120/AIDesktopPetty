using System;
using UnityEngine;

namespace Sakuramachi.Town
{
    // Calibration belongs to the retargeted rig. No request or live pose state is stored here.
    public sealed class NpcMotionProfile : ScriptableObject
    {
        [Serializable]
        public struct Sole
        {
            public bool right;
            public Vector3 footLocal, toeLocal;
            public float toeWeight;
        }

        [Serializable]
        public sealed class Take
        {
            public string name, sourceGuid, importHash;
            public AnimationClip clip;
            public float length, yaw, peakYaw;
            public Vector3 displacement;
            public float[] forward, lateral, height, degrees, left, right, turn;
            public int[] contact;
            public float Speed => length > 0 ? displacement.z / length : 0;
            public float Sample(float[] values, float time)
            {
                float f = Mathf.Clamp01(time / length) * (values.Length - 1);
                int i = (int)f;
                return Mathf.Lerp(values[i], values[Mathf.Min(i+1, values.Length-1)], f-i);
            }
        }

        public Avatar avatar;
        public string avatarGuid, avatarHash, modelHash, unity;
        public Vector3 scale;
        public int sampleRate = 120;
        public Sole[] soles;
        public Take[] takes;
        public float[] gaitSpeeds;
        public float runOffset = .164f;
        public float blendSeconds = .14f;
        public float walk = 1.2f, run = 3.2f;
        public float agentHeight = 1.65f, radius = .24f;
        public RuntimeAnimatorController controller;

        public Take Find(string name)
        {
            if (takes != null)
                foreach (var t in takes) if (t != null && t.name == name) return t;
            return null;
        }

        public float NaturalSpeed(float gait)
        {
            float f = Mathf.Clamp01(gait)*(gaitSpeeds.Length-1);
            int i = (int)f;
            return Mathf.Lerp(gaitSpeeds[i],gaitSpeeds[Mathf.Min(i+1,gaitSpeeds.Length-1)],f-i);
        }

        public bool Matches(Animator a)
        {
            return a && a.avatar && a.avatar == avatar && avatar.isValid && avatar.isHuman &&
                   a.runtimeAnimatorController && a.runtimeAnimatorController == controller &&
                   (a.transform.localScale-scale).sqrMagnitude < .000001f &&
                   takes != null && Find("Walk01")?.clip && Find("Run02")?.clip &&
                   gaitSpeeds != null && gaitSpeeds.Length >= 2 && soles != null && soles.Length > 0;
        }
    }
}
