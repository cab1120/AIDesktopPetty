using System;
using System.Collections.Generic;
using Autodesk.Fbx;
using UnityEngine;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    // Edit only the animated TR channels of the original take. The SDK keeps
    // the FBX skeleton, rest pose, mesh, and any unrelated curves in the scene.
    internal static class FbxTakeWriter
    {
        private static readonly string[] Axes = { "X", "Y", "Z" };
        private const FbxNode.EPivotSet Pivot = FbxNode.EPivotSet.eSourcePivot;

        internal sealed class JointEdits
        {
            internal readonly string Name;
            internal readonly Quaternion[] Rotations;
            internal readonly Vector3[] Translations;
            internal bool HasRotation;
            internal bool HasTranslation;

            internal JointEdits(string name, int count)
            {
                Name = name;
                Rotations = new Quaternion[count];
                Translations = new Vector3[count];
            }

            internal void Set(int frame, Quaternion rotation, Vector3 translation)
            {
                Rotations[frame] = rotation;
                Translations[frame] = translation;
                HasRotation |= Quaternion.Angle(rotation, Quaternion.identity) >= .04f;
                HasTranslation |= translation.sqrMagnitude >= .00000001f;
            }
        }

        internal static bool Write(string source, string output, string takeName, float[] times,
            float importerScale, IReadOnlyList<JointEdits> edits, double clipStart = 0)
        {
            using (var manager = FbxManager.Create())
            using (var settings = FbxIOSettings.Create(manager, Globals.IOSROOT))
            using (var importer = FbxImporter.Create(manager, "Source motion"))
            using (var scene = FbxScene.Create(manager, "Motion"))
            {
                manager.SetIOSettings(settings);
                settings.SetBoolProp(Globals.IMP_FBX_EXTRACT_EMBEDDED_DATA, false);
                if (!importer.Initialize(source, -1, settings) || !importer.Import(scene))
                    throw new InvalidOperationException("Autodesk FBX SDK 无法读取源文件。");
                var stack = scene.GetCurrentAnimationStack();
                if (importer.GetAnimStackCount() != 1 || stack == null ||
                    stack.GetName() != takeName || stack.GetAnimLayerMember(1) != null)
                    throw new InvalidOperationException("Humanoid FBX 导出目前需要一条源 Take、一个动画层及相同的 Take 名称。");

                var globals = scene.GetGlobalSettings();
                using (var axis = globals.GetAxisSystem())
                    if (axis.GetUpVector() != FbxAxisSystem.EUpVector.eYAxis ||
                        axis.GetCoorSystem() != FbxAxisSystem.ECoordSystem.eRightHanded)
                        throw new InvalidOperationException("当前 Humanoid FBX 写入支持 Y 轴朝上的右手源骨架。");

                using (var span = stack.GetLocalTimeSpan())
                using (var start = span.GetStart())
                using (var end = span.GetStop())
                using (var unit = globals.GetSystemUnit())
                {
                    double nativeStart = start.GetSecondDouble() + clipStart;
                    if (clipStart < 0 || nativeStart + times[times.Length - 1] > end.GetSecondDouble() + .002)
                        throw new InvalidOperationException("导入片段的帧范围超出原 FBX 的 Take，无法对齐关键帧。");
                    double nativeEnd = end.GetSecondDouble();
                    double first = Math.Max(start.GetSecondDouble(), nativeStart - times[1]);
                    double last = Math.Min(nativeEnd, nativeStart + times[times.Length - 1] + times[1]);
                    // Keep one guard sample where Unity can interpolate across a trim boundary.
                    var keys = new List<(double Time, int Frame)>(times.Length + 2);
                    if (first < nativeStart - .00001)
                        keys.Add((first, 0));
                    for (int i = 0; i < times.Length; i++)
                        keys.Add((nativeStart + times[i], i));
                    if (last > nativeStart + times[times.Length - 1] + .00001)
                        keys.Add((last, times.Length - 1));

                    float toNative = 100f / ((float)unit.GetScaleFactor() * importerScale);
                    var nodes = new Dictionary<string, FbxNode>(StringComparer.Ordinal);
                    CollectNodes(scene.GetRootNode(), nodes);
                    var layer = stack.GetAnimLayerMember();
                    if (layer == null)
                        throw new InvalidOperationException("源 FBX 没有可写的动画层。");

                    bool changed = false;
                    foreach (var edit in edits)
                    {
                        if (!edit.HasRotation && !edit.HasTranslation)
                            continue;
                        if (!nodes.TryGetValue(edit.Name, out var node) || node == null)
                            throw new InvalidOperationException("源 FBX 的骨骼名无法唯一匹配：" + edit.Name);

                        UpdateNode(node, layer, keys, edit, toNative);
                        changed = true;
                    }

                    if (!changed)
                    {
                        // Copy untouched bytes when there is no representable curve change.
                        // Playback validation still detects an offset lost by Humanoid projection.
                        System.IO.File.Copy(source, output);
                        return false;
                    }
                }

                using (var exporter = FbxExporter.Create(manager, "Motion export"))
                {
                    if (!exporter.Initialize(output, -1, settings) || !exporter.Export(scene))
                        throw new InvalidOperationException("Autodesk FBX SDK 无法写出动作。");
                }
                return true;
            }
        }

        private static void CollectNodes(FbxNode root, Dictionary<string, FbxNode> nodes)
        {
            for (int i = 0; i < root.GetChildCount(); i++)
            {
                FbxNode child = root.GetChild(i);
                string name = child.GetName();
                if (nodes.ContainsKey(name))
                    nodes[name] = null;
                else
                    nodes.Add(name, child);
                CollectNodes(child, nodes);
            }
        }

        private static void UpdateNode(FbxNode node, FbxAnimLayer layer, IReadOnlyList<(double Time, int Frame)> keys,
            JointEdits edit, float toNative)
        {
            node.GetRotationOrder(Pivot, out int order);
            if (edit.HasRotation && order != (int)FbxEuler.EOrder.eOrderXYZ)
                throw new InvalidOperationException("暂不支持该源骨骼的旋转顺序：" + edit.Name);
            if (HasPivot(node))
                throw new InvalidOperationException("源骨骼含旋转或缩放枢轴，无法安全写入：" + edit.Name);

            var positions = new Vector3[keys.Count];
            var rotations = new Vector3[keys.Count];
            using (var matrix = new FbxAMatrix())
            {
                matrix.SetR(node.GetPreRotation(Pivot));
                Quaternion pre = Rotation(matrix);
                matrix.SetR(node.GetPostRotation(Pivot));
                Quaternion post = Rotation(matrix);
                for (int i = 0; i < keys.Count; i++)
                {
                    using (var time = FbxTime.FromSecondDouble(keys[i].Time))
                    {
                        var sampled = node.EvaluateLocalTransform(time, Pivot, false, true);
                        if (edit.HasTranslation)
                        {
                            Vector3 delta = edit.Translations[keys[i].Frame];
                            positions[i] = Vector(sampled.GetT()) + new Vector3(-delta.x, delta.y, delta.z) * toNative;
                        }
                        if (edit.HasRotation)
                        {
                            Quaternion delta = edit.Rotations[keys[i].Frame];
                            var converted = new Quaternion(delta.x, -delta.y, -delta.z, delta.w);
                            var local = Quaternion.Inverse(pre) * Rotation(sampled) * converted * post;
                            matrix.SetQ(new FbxQuaternion(local.x, local.y, local.z, local.w));
                            var angles = Vector(matrix.GetR());
                            rotations[i] = i == 0 ? angles : Unwrap(rotations[i - 1], angles);
                        }
                    }
                }
            }

            if (edit.HasTranslation)
                WriteKeys(node.LclTranslation, layer, keys, positions);
            if (edit.HasRotation)
                WriteKeys(node.LclRotation, layer, keys, rotations);
        }

        private static bool HasPivot(FbxNode node) =>
            Vector(node.GetRotationPivot(Pivot)).sqrMagnitude > .00000001f ||
            Vector(node.GetScalingPivot(Pivot)).sqrMagnitude > .00000001f ||
            Vector(node.GetRotationOffset(Pivot)).sqrMagnitude > .00000001f ||
            Vector(node.GetScalingOffset(Pivot)).sqrMagnitude > .00000001f;

        private static Vector3 Vector(FbxVector4 value) => new Vector3((float)value[0], (float)value[1], (float)value[2]);

        private static Quaternion Rotation(FbxAMatrix matrix)
        {
            var q = matrix.GetQ();
            return new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]);
        }

        private static Vector3 Unwrap(Vector3 previous, Vector3 angle) => new Vector3(
            previous.x + Mathf.DeltaAngle(previous.x, angle.x),
            previous.y + Mathf.DeltaAngle(previous.y, angle.y),
            previous.z + Mathf.DeltaAngle(previous.z, angle.z));

        private static void WriteKeys(FbxProperty property, FbxAnimLayer layer,
            IReadOnlyList<(double Time, int Frame)> keys, Vector3[] values)
        {
            for (int axis = 0; axis < Axes.Length; axis++)
            {
                var curve = property.GetCurve(layer, Axes[axis], true);
                curve.KeyModifyBegin();
                try
                {
                    const double timeTolerance = .00001;
                    double start = keys[0].Time;
                    double end = keys[keys.Count - 1].Time;
                    for (int key = curve.KeyGetCount() - 1; key >= 0; key--)
                    {
                        using (var time = curve.KeyGetTime(key))
                            if (time.GetSecondDouble() >= start - timeTolerance && time.GetSecondDouble() <= end + timeTolerance)
                                curve.KeyRemove(key);
                    }
                    for (int i = 0; i < keys.Count; i++)
                    {
                        using (var time = FbxTime.FromSecondDouble(keys[i].Time))
                        {
                            int key = curve.KeyAdd(time);
                            curve.KeySet(key, time, values[i][axis], FbxAnimCurveDef.EInterpolationType.eInterpolationLinear);
                        }
                    }
                }
                finally
                {
                    curve.KeyModifyEnd();
                }
            }
        }
    }
}
