using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AIDesktopPetty.Art.Character1682;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    public static class Character1682Validation
    {
        [MenuItem("Tools/AIDesktopPetty/1682/Validate action playback", true)]
        private static bool CanValidate() =>
            !EditorApplication.isPlayingOrWillChangePlaymode &&
            !UnityEngine.SceneManagement.SceneManager.GetSceneByPath(Character1682Import.PreviewPath).isLoaded;

        [MenuItem("Tools/AIDesktopPetty/1682/Validate action playback")]
        public static void Run()
        {
            string output = Environment.GetEnvironmentVariable("PET1682_QA_DIR");
            if (string.IsNullOrWhiteSpace(output))
                output = Path.GetFullPath(Path.Combine("Logs", "Character1682"));
            Directory.CreateDirectory(output);
            var scene = EditorSceneManager.OpenScene(Character1682Import.PreviewPath, OpenSceneMode.Additive);
            var view = scene.GetRootGameObjects().Select(root => root.GetComponent<Character1682Playback>())
                .Single(item => item);
            const int qaLayer = 31;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                    transform.gameObject.layer = qaLayer;
            view.ViewCamera.cullingMask = 1 << qaLayer;
            var animator = view.Animator;
            var renderers = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            CheckMaterials(renderers);
            var body = renderers.Single(renderer => renderer.name == "Body");
            var meshes = new MeshSafetySample[] {
                new MeshSafetySample(body),
                new MeshSafetySample(renderers.Single(renderer => renderer.name == "Top")),
                new MeshSafetySample(renderers.Single(renderer => renderer.name == "Skirt"))
            };
            var graph = PlayableGraph.Create("1682 Animator QA");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            try
            {
                var controller = AnimatorControllerPlayable.Create(graph, animator.runtimeAnimatorController);
                var outputBinding = AnimationPlayableOutput.Create(graph, "Character1682", animator);
                outputBinding.SetSourcePlayable(controller);
                graph.Play();
                graph.Evaluate(0f);
                var report = new List<string>();
                var diagnostics = new List<string>();
                var failures = new List<string>();
                Vector3 initial = view.ViewCamera.transform.position;
                try
                {
                    foreach (string name in Character1682Playback.States)
                    {
                        foreach (var mesh in meshes)
                            mesh.Reset();
                        try
                        {
                            report.Add(ValidateState(graph, controller, view, meshes, output, initial, name));
                        }
                        catch (Exception error)
                        {
                            failures.Add(error.ToString());
                        }
                        foreach (var mesh in meshes)
                            if (mesh.Diagnostic != null)
                                diagnostics.Add(mesh.Diagnostic);
                    }

                    controller.Play(Character1682Playback.ControllerStateHash(Character1682Playback.States[0]), 0, .05f);
                    graph.Evaluate(0);
                    view.ViewCamera.transform.position = initial;
                    try { CheckFringeRendering(view, output, report); }
                    catch (Exception error) { failures.Add(error.ToString()); }

                    if (diagnostics.Count > 0 || failures.Count > 0)
                        throw new InvalidOperationException($"1682 QA found {diagnostics.Count} deformed mesh samples and {failures.Count} other failures. See animation-checks.txt.");
                }
                finally
                {
                    File.WriteAllLines(Path.Combine(output, "animation-checks.txt"), report.Concat(diagnostics).Concat(failures));
                }
                Debug.Log("1682_QA_PASS four motions, idle and masked eye reveal through the built controller.");
            }
            finally
            {
                graph.Destroy();
                foreach (var sample in meshes)
                    sample.Dispose();
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void CheckMaterials(IEnumerable<SkinnedMeshRenderer> renderers)
        {
            foreach (var renderer in renderers)
            foreach (var material in renderer.sharedMaterials)
            {
                if (!material || !material.shader || !material.shader.isSupported || ShaderUtil.ShaderHasError(material.shader))
                    throw new InvalidOperationException("Shader failure on " + renderer.name);
            }
        }

        private static string ValidateState(PlayableGraph graph, AnimatorControllerPlayable controller,
            Character1682Playback view, MeshSafetySample[] meshes, string output, Vector3 camera, string name)
        {
            string path = Character1682Import.Folder + "/Animations/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            int hash = Character1682Playback.ControllerStateHash(name);
            if (!controller.HasState(0, hash))
                throw new InvalidOperationException("Animator controller is missing " + Character1682Playback.ControllerStateName(name));
            controller.Play(hash, 0, 0f);
            graph.Evaluate(0f);
            int frames = Mathf.RoundToInt(clip.frameRate * clip.length);
            Transform target = view.Animator.transform;
            var bones = target.GetComponentsInChildren<Transform>(true);
            var joints = bones.Where(bone => bone.name.StartsWith("Left") || bone.name.StartsWith("Right"))
                .ToDictionary(bone => bone.name, StringComparer.Ordinal);
            var posedRenderers = target.GetComponentsInChildren<SkinnedMeshRenderer>();
            var first = bones.Select(bone => bone.localRotation).ToArray();
            float maxMotion = 0f;
            float maxTime = 0f;
            float maxStretch = 1f;
            float minArm = 180f;
            float minKnee = 180f;
            int minArmFrame = 0;
            int minKneeFrame = 0;
            for (int frame = 0; frame <= frames; frame++)
            {
                if (frame > 0)
                    graph.Evaluate(1f / clip.frameRate);
                var state = controller.GetCurrentAnimatorStateInfo(0);
                if (state.fullPathHash != hash)
                    throw new InvalidOperationException($"Animator failed to play {name} at frame {frame} (state {state.fullPathHash}, expected {hash}).");
                maxTime = Mathf.Max(maxTime, state.normalizedTime);
                for (int i = 0; i < bones.Length; i++)
                {
                    var p = bones[i].localPosition;
                    var r = bones[i].localRotation;
                    if (!Finite(p.x) || !Finite(p.y) || !Finite(p.z) ||
                        !Finite(r.x) || !Finite(r.y) || !Finite(r.z) || !Finite(r.w))
                        throw new InvalidOperationException(name + " contains an invalid pose for " + bones[i].name);
                    maxMotion = Mathf.Max(maxMotion, Quaternion.Angle(first[i], r));
                }

                foreach (string side in new[] { "Left", "Right" })
                {
                    Vector3 arm = joints[side + "LowerArm"].position - joints[side + "UpperArm"].position;
                    float elevation = Vector3.Angle(arm, Vector3.up);
                    Vector3 knee = joints[side + "LowerLeg"].position;
                    float kneeAngle = Vector3.Angle(joints[side + "UpperLeg"].position - knee,
                        joints[side + "Foot"].position - knee);
                    if (elevation < minArm) { minArm = elevation; minArmFrame = frame; }
                    if (kneeAngle < minKnee) { minKnee = kneeAngle; minKneeFrame = frame; }
                }

                if (frame % 12 == 0 || frame == frames)
                {
                    foreach (var mesh in meshes)
                        maxStretch = Mathf.Max(maxStretch, mesh.Check(name, frame));
                }

                if (name != "Idea2.0" && Enumerable.Range(0, 5).Any(i => frame == frames * (i + 1) / 6))
                {
                    Bounds bounds = meshes[0].Bounds;
                    Vector3 center = Vector3.up * bounds.center.y;
                    center.x = bounds.center.x;
                    center.z = bounds.center.z;
                    Vector3 cameraOffset = camera - Vector3.up * .86f;
                    view.ViewCamera.transform.position = center + cameraOffset;
                    view.ViewCamera.transform.LookAt(center);
                    CapturePose(view.ViewCamera, posedRenderers, Path.Combine(output, $"{name}-{frame:D4}.png"));
                }
            }

            float expectedMotion = name == Character1682Playback.States[0] ? 4f : 20f;
            if (maxTime < .97f || maxMotion < expectedMotion)
                throw new InvalidOperationException($"{name} did not show the expected motion through the clip ({maxMotion:F1} deg).");
            if (name == "Stretch" || name == "Sit")
            {
                if ((name == "Stretch" && minArm > 75f) || (name == "Sit" && minKnee > 125f))
                    throw new InvalidOperationException($"{name} lost its main joint pose (arm {minArm:F1} deg, knee {minKnee:F1} deg).");
                int poseFrame = name == "Stretch" ? minArmFrame : minKneeFrame;
                controller.Play(hash, 0, (float)poseFrame / frames);
                graph.Evaluate(0);
                var focus = posedRenderers.First(renderer => renderer.name == "Body").bounds.center;
                view.ViewCamera.transform.position = focus + camera - Vector3.up * .86f;
                view.ViewCamera.transform.LookAt(focus);
                CapturePose(view.ViewCamera, posedRenderers, Path.Combine(output, $"{name}-peak-{poseFrame:D4}.png"));
            }
            string text = $"{name} | {clip.length:F3}s | {frames} frames | norm {maxTime:F3} | joint {maxMotion:F1} deg | edge {maxStretch:F2}x | arm {minArm:F1} deg at {minArmFrame} | knee {minKnee:F1} deg at {minKneeFrame}";
            Debug.Log("1682_MOTION_OK " + text);
            return text;
        }

        private static void CapturePose(Camera camera, SkinnedMeshRenderer[] skins, string path)
        {
            var snapshots = new List<(SkinnedMeshRenderer source, GameObject node, Mesh mesh)>();
            try
            {
                foreach (var skin in skins)
                {
                    if (!skin.enabled)
                        continue;
                    var mesh = new Mesh();
                    var snapshot = new GameObject(skin.name + " sample");
                    snapshots.Add((skin, snapshot, mesh));
                    snapshot.layer = skin.gameObject.layer;
                    snapshot.transform.SetParent(skin.transform, false);
                    snapshot.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = snapshot.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = skin.sharedMaterials;
                    renderer.shadowCastingMode = skin.shadowCastingMode;
                    renderer.receiveShadows = skin.receiveShadows;
                    skin.BakeMesh(mesh);
                    skin.forceRenderingOff = true;
                }
                Capture(camera, path, 640, 760);
            }
            finally
            {
                foreach (var snapshot in snapshots)
                {
                    snapshot.source.forceRenderingOff = false;
                    Object.DestroyImmediate(snapshot.node);
                    Object.DestroyImmediate(snapshot.mesh);
                }
            }
        }

        private static void CheckFringeRendering(Character1682Playback view, string output, ICollection<string> report)
        {
            var all = view.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var mask = all.Single(renderer => renderer.name == "Fringe Eye Mask");
            var left = all.Single(renderer => renderer.name == "Eye.L Reveal");
            var right = all.Single(renderer => renderer.name == "Eye.R Reveal");
            var eye = all.Single(renderer => renderer.name == "Eye.L");
            var eye2 = all.Single(renderer => renderer.name == "Eye.R");
            var center = (eye.bounds.center + eye2.bounds.center) * .5f + Vector3.up * .04f;
            var direction = (view.ViewCamera.transform.position - center);
            direction.y = 0;
            direction.Normalize();
            var camera = view.ViewCamera;
            camera.orthographicSize = .265f;
            int largestDifference = 0;
            var maskOptions = new MaterialPropertyBlock();
            foreach (int angle in new[] { 0, 25, -25, 42, -42, 55, -55, 65, -65, 180 })
            {
                camera.transform.position = center + Quaternion.Euler(0, angle, 0) * direction * 2.3f;
                camera.transform.LookAt(center);
                mask.enabled = left.enabled = right.enabled = false;
                Color32[] off = Capture(camera, Path.Combine(output, $"eyes-{angle}-off.png"), 520, 520);
                mask.enabled = left.enabled = right.enabled = true;
                Color32[] on = Capture(camera, Path.Combine(output, $"eyes-{angle}-on.png"), 520, 520);
                int difference = off.Zip(on, (a, b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b))
                    .Count(delta => delta >= 7);
                int marked = 0;
                if (difference < 10 && Math.Abs(angle) <= 65)
                {
                    left.enabled = right.enabled = false;
                    maskOptions.SetFloat("_MaskColorWrite", 15);
                    mask.SetPropertyBlock(maskOptions);
                    var coverage = Capture(camera, Path.Combine(output, $"fringe-{angle}.png"), 520, 520);
                    marked = coverage.Count(pixel => pixel.r > 220 && pixel.b > 220 && pixel.g < 25);
                    mask.SetPropertyBlock(null);
                }
                report.Add($"Eye reveal {angle,4} deg | {difference} changed pixels | {marked} diagnostic mask pixels");
                if (Math.Abs(angle) <= 65)
                    largestDifference = Math.Max(largestDifference, difference);
                if (angle == 180 && difference > 12)
                    throw new InvalidOperationException("Eye reveal is visible from behind.");
            }

            if (largestDifference < 10)
                throw new InvalidOperationException("No visible change from the eye reveal.");
        }

        private static Color32[] Capture(Camera camera, string path, int width, int height)
        {
            var previous = RenderTexture.active;
            var targetBefore = camera.targetTexture;
            var descriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) {
                depthStencilFormat = GraphicsFormat.D24_UNorm_S8_UInt
            };
            var rt = new RenderTexture(descriptor);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply(false);
                var colors = pixels.GetPixels32();
                if (!colors.Any(color => color.r > 130 || color.g > 130 || color.b > 130))
                    throw new InvalidOperationException("Render is blank at " + path);
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                return colors;
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = targetBefore;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(pixels);
            }
        }

        private static bool Finite(float number) => !float.IsNaN(number) && !float.IsInfinity(number);

        private sealed class MeshSafetySample : IDisposable
        {
            private readonly SkinnedMeshRenderer renderer;
            private readonly Mesh result = new Mesh();
            private readonly Vector3[] raw;
            private readonly BoneWeight[] weights;
            private readonly List<Vector3> posed = new List<Vector3>();
            private readonly List<(int a, int b, float length)> edges = new List<(int, int, float)>();
            private float longestWarning;
            internal string Diagnostic { get; private set; }
            internal Bounds Bounds { get; private set; }

            internal MeshSafetySample(SkinnedMeshRenderer mesh)
            {
                renderer = mesh;
                raw = mesh.sharedMesh.vertices;
                weights = mesh.sharedMesh.boneWeights;
                var indices = mesh.sharedMesh.triangles;
                var seen = new HashSet<ulong>();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Add(indices[i], indices[i + 1], raw, seen);
                    Add(indices[i + 1], indices[i + 2], raw, seen);
                    Add(indices[i + 2], indices[i], raw, seen);
                }
            }

            internal void Reset()
            {
                longestWarning = 0;
                Diagnostic = null;
            }

            private void Add(int x, int y, Vector3[] raw, HashSet<ulong> seen)
            {
                int a = Math.Min(x, y), b = Math.Max(x, y);
                ulong id = ((ulong)a << 32) | (uint)b;
                if (!seen.Add(id))
                    return;
                float length = Vector3.Distance(raw[a], raw[b]);
                if (length >= .0035f)
                    edges.Add((a, b, length));
            }

            internal float Check(string clip, int frame)
            {
                renderer.BakeMesh(result);
                result.GetVertices(posed);
                Bounds = renderer.bounds;
                if (posed.Count == 0 || result.bounds.size.magnitude > 3.1f)
                    throw new InvalidOperationException($"{clip} frame {frame}: invalid bounds on {renderer.name}");
                float max = 1f;
                foreach (var edge in edges)
                {
                    float length = Vector3.Distance(posed[edge.a], posed[edge.b]);
                    if (!Finite(length))
                        throw new InvalidOperationException($"{clip} frame {frame}: invalid vertex on {renderer.name}");
                    float ratio = length / edge.length;
                    max = Mathf.Max(max, ratio);
                    if (ratio > 4.2f && length > .065f && length > longestWarning)
                    {
                        longestWarning = length;
                        Diagnostic = $"{clip} frame {frame} {renderer.name} stretched {ratio:F2}x for {length:F4} m. " +
                            $"Rest {edge.length:F4} m. {Describe(edge.a)} {Describe(edge.b)}";
                    }
                }
                return max;
            }

            private string Describe(int vertex)
            {
                var weight = weights[vertex];
                int[] ids = { weight.boneIndex0, weight.boneIndex1, weight.boneIndex2, weight.boneIndex3 };
                float[] values = { weight.weight0, weight.weight1, weight.weight2, weight.weight3 };
                string bones = string.Join(",", ids.Zip(values, (id, value) =>
                    value > 0 ? $"{renderer.bones[id].name}:{value:F2}" : "").Where(value => value.Length > 0));
                return $"v{vertex} rest {raw[vertex].ToString("F4")} pose {posed[vertex].ToString("F4")} weights [{bones}]";
            }

            public void Dispose()
            {
                Object.DestroyImmediate(result);
            }
        }
    }
}


