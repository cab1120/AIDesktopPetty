using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Sakuramachi.Crowd.Editor
{
    // Measure a disposable instance. Never write sampled transforms to the source prefab.
    internal static class HumanoidFit
    {
        public struct Result
        {
            public Vector3 offset;
            public float metresPerSecond;
            public Vector3 grip;
            public Quaternion gripRotation;
        }

        public static Result Measure(GameObject source, AnimationClip clip, float seat, bool walking, bool phone)
        {
            var model = UnityEngine.Object.Instantiate(source);
            var graph = PlayableGraph.Create("Crowd fit");
            var mesh = new Mesh();
            try
            {
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var animator = model.GetComponentInChildren<Animator>();
                if (!animator || !animator.isHuman || !animator.avatar.isValid || !clip.humanMotion)
                    throw new InvalidOperationException("Invalid Humanoid pairing: " + source.name + " / " + clip.name);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var player = AnimationClipPlayable.Create(graph, clip);
                player.SetApplyFootIK(false);
                AnimationPlayableOutput.Create(graph,"Measure",animator).SetSourcePlayable(player);
                graph.Play();
                var result = new Result();
                var soles = new List<float>();
                var contacts = new List<float>();
                var hips = new List<Vector3>();
                var vertices = new List<Vector3>();
                const int samples = 48;
                Vector3[] previous = new Vector3[2];
                var feet = new [] {HumanBodyBones.LeftFoot,HumanBodyBones.RightFoot};
                var toes = new [] {HumanBodyBones.LeftToes,HumanBodyBones.RightToes};
                var dt = clip.length / samples;
                for (int i = 0; i < samples; i++)
                {
                    if (!walking && i % 6 != 0) continue;
                    player.SetTime(dt*i);
                    graph.Evaluate(0);
                    var hip = (animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position +
                        animator.GetBoneTransform(HumanBodyBones.RightUpperLeg).position)*.5f;
                    if (walking)
                    {
                        for (int side = 0; side < 2; side++)
                        {
                            var foot = animator.GetBoneTransform(feet[side]);
                            var toe = animator.GetBoneTransform(toes[side]);
                            Vector3 sole = toe ? Vector3.Lerp(foot.position, toe.position, .65f) : foot.position;
                            if (i != 0 && sole.y < animator.humanScale*.14f && sole.z < previous[side].z)
                                contacts.Add((previous[side].z - sole.z)/dt);
                            previous[side] = sole;
                        }
                    }
                    if (i % 6 != 0) continue;
                    if (i == 24 && phone) FitGrip(animator,ref result);
                    var left = animator.GetBoneTransform(feet[0]).position;
                    var right = animator.GetBoneTransform(feet[1]).position;
                    float low = float.MaxValue;
                    foreach (var skin in skins)
                    {
                        if (!skin.enabled || !skin.sharedMesh) continue;
                        skin.BakeMesh(mesh);
                        mesh.GetVertices(vertices);
                        Matrix4x4 matrix = skin.localToWorldMatrix;
                        foreach (var vertex in vertices)
                        {
                            Vector3 p = matrix.MultiplyPoint3x4(vertex);
                            // Exclude trailing hair and cloth below the ankles from the sole sample.
                            if (seat < 0 && Mathf.Min((p-left).sqrMagnitude,(p-right).sqrMagnitude) > .14f*.14f) continue;
                            if (seat > 0 && (Mathf.Abs(p.z-hip.z)>.105f || Mathf.Abs(p.x-hip.x)>.16f)) continue;
                            low = Mathf.Min(p.y,low);
                        }
                    }
                    if (low == float.MaxValue) throw new InvalidOperationException("No seat or sole found " + source.name);
                    soles.Add(low);
                    hips.Add(hip);
                }
                soles.Sort();
                var centre = Vector3.zero;
                foreach(var p in hips) centre += p / hips.Count;
                if (seat >= 0) result.offset = new Vector3(-centre.x,0,-centre.z);
                result.offset.y = Mathf.Max(0,seat) - soles[seat>=0 ? 4 : 2] + (seat>0 ? -.007f : .003f);
                if (walking)
                {
                    if (contacts.Count < 5) throw new InvalidOperationException("No planted steps: " + source.name);
                    contacts.Sort();
                    result.metresPerSecond = contacts[contacts.Count/2];
                }
                Debug.Log($"FIT {source.name} {clip.name} height={animator.humanScale:F3} hip={centre:F3} bottom={soles[0]:F3}..{soles[7]:F3} offset={result.offset:F3} mps={result.metresPerSecond:F3}");
                return result;
            }
            finally
            {
                graph.Destroy();
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        static void FitGrip(Animator animator,ref Result fit)
        {
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var finger = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            var head = animator.GetBoneTransform(HumanBodyBones.Head).position;
            var palm = finger ? finger.position : hand.position;
            var screen = Quaternion.LookRotation((head-palm).normalized,Vector3.up);
            fit.grip = hand.InverseTransformPoint(palm + screen * new Vector3(.012f,.024f,.014f));
            fit.gripRotation = Quaternion.Inverse(hand.rotation) * screen;
            Debug.Log($"GRIP hand={hand.position:F3} finger={palm:F3} left={animator.GetBoneTransform(HumanBodyBones.LeftHand).position:F3} head={head:F3}");
        }
    }
}
