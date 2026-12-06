using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    internal sealed class HumanoidFbxExport : IDisposable
    {
        private static readonly ImportAssetOptions ImportNow =
            ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport;
        private static readonly Regex MetaGuid = new Regex(@"(?m)^(guid: )[0-9a-f]{32}(?=\r?$)");
        private static readonly HumanBodyBones[] Bones = Enumerable.Range(0, (int)HumanBodyBones.LastBone)
            .Select(id => (HumanBodyBones)id).ToArray();
        private const float AngleTolerance = 3f;
        private const float PositionTolerance = .025f;
        private const float RootTolerance = .025f;
        private const float BodyPositionLimit = .05f;
        private const float BodyAngleLimit = 8f;
        private const float FingerAngleLimit = 15f;

        private readonly string sourcePath;
        private readonly string sourceGuid;
        private readonly long clipId;
        private readonly string stageFolder;
        private readonly string stagePath;
        private readonly byte[] originalHash;
        private readonly string meta;
        private readonly string replacementMeta;
        private readonly ClipContract contract;
        private readonly GameObject target;
        private readonly PoseSnapshot[] expected;
        private readonly bool hasChanges;
        private readonly bool canReplace;

        internal string SourcePath => sourcePath;
        internal string Validation { get; }
        internal bool HasApproximation { get; }
        internal bool CanReplace => canReplace;

        private HumanoidFbxExport(MotionRetargetSession session, Action<string, int, int> progress)
        {
            var profile = session.Profile;
            target = profile.target;
            var clip = profile.clip;
            sourcePath = AssetDatabase.GetAssetPath(clip);
            var importer = AssetImporter.GetAtPath(sourcePath) as ModelImporter;
            if (EditorApplication.isPlayingOrWillChangePlaymode || importer == null ||
                !sourcePath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !string.Equals(Path.GetExtension(sourcePath), ".fbx", StringComparison.OrdinalIgnoreCase) ||
                !clip.humanMotion || !session.Target.Animator.isHuman || !session.Target.Animator.avatar.isValid)
                throw new InvalidOperationException("请选择项目中已经以 Humanoid 导入的 FBX 片段，以及具备有效 Avatar 的目标模型。");
            if (profile.firstFrame != 0 || (profile.lastFrame >= 0 && profile.lastFrame != session.LastFrame) ||
                profile.frameStep != 1)
                throw new InvalidOperationException("Humanoid FBX 保存原 Take 的帧序和时长。请设置起始帧 0、结束帧 -1、步长 1。");

            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(clip, out sourceGuid, out clipId))
                throw new InvalidOperationException("无法读取源动画的资产引用。");
            contract = new ClipContract(clip);
            var definitions = importer.clipAnimations;
            if (definitions.Length == 0)
                definitions = importer.defaultClipAnimations;
            if (definitions.Length != 1 || definitions[0].name != clip.name)
                throw new InvalidOperationException("Humanoid FBX 导出目前需要一个导入片段。");
            var definition = definitions[0];
            float rate = importer.importedTakeInfos.FirstOrDefault(take => take.name == definition.takeName).sampleRate;
            if (rate <= 0)
                rate = clip.frameRate;
            double clipStart = definition.firstFrame / (double)rate;

            var sourceModel = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (!sourceModel)
                throw new InvalidOperationException("源 FBX 无法加载为角色骨架。");
            canReplace = SupportsWriteback(sourceModel, sourcePath);

            meta = File.ReadAllText(sourcePath + ".meta");
            if (!MetaGuid.IsMatch(meta))
                throw new InvalidOperationException("源 FBX 的 .meta 无法验证。");
            originalHash = HashFile(sourcePath);
            var sourceTree = AssetIdentities(sourcePath);
            var sourceMeshes = MeshFingerprints(sourcePath);
            string name = "MotionRetarget_Staging_" + Guid.NewGuid().ToString("N");
            stageFolder = "Assets/" + name;
            stagePath = stageFolder + "/" + Path.GetFileName(sourcePath);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets", name)))
                throw new IOException("无法建立 FBX 验证目录。");
            try
            {
                Vector3 poseOffset = profile.rootOffset;
                if (!definition.lockRootPositionXZ)
                    poseOffset = Vector3.Project(poseOffset, Vector3.up);
                if (!definition.lockRootHeightY)
                    poseOffset.y = 0;
                var samples = Sample(session, sourceModel, poseOffset, progress);
                float importScale = importer.globalScale * importer.fileScale;
                FbxTakeWriter.Write(Path.GetFullPath(sourcePath), Path.GetFullPath(stagePath),
                    definition.takeName, samples.Times, importScale, samples.Edits, clipStart);
                File.WriteAllText(stagePath + ".meta", MetaGuid.Replace(meta, match =>
                    match.Groups[1].Value + Guid.NewGuid().ToString("N"), 1));
                AssetDatabase.ImportAsset(stagePath, ImportNow);
                var candidate = FindClip(stagePath, clipId, null, contract);
                candidate = FitBakedPlacement(session, candidate, samples, definition, importScale, clipStart, progress);
                replacementMeta = MetaGuid.Replace(File.ReadAllText(stagePath + ".meta"), "${1}" + sourceGuid, 1);
                hasChanges = replacementMeta != meta || !originalHash.SequenceEqual(HashFile(stagePath));
                if (!sourceTree.SetEquals(AssetIdentities(stagePath)))
                    throw new InvalidOperationException("重导入后的子资产列表发生变化，FBX 验证未通过。");
                if (!sourceMeshes.SetEquals(MeshFingerprints(stagePath)))
                    throw new InvalidOperationException("重导入后检测到网格内容改变，FBX 验证未通过。");
                expected = samples.Expected;
                Validation = VerifyPlayback(target, candidate, expected, progress, out bool approximation);
                HasApproximation = approximation;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static HumanoidFbxExport Prepare(MotionRetargetSession session, Action<string, int, int> progress = null) =>
            new HumanoidFbxExport(session, progress);

        internal AnimationClip SaveNew(string destination)
        {
            string error = AssetDatabase.MoveAsset(stagePath, destination);
            if (!string.IsNullOrEmpty(error))
                throw new IOException(error);
            try
            {
                return FindClip(destination, clipId, null, contract);
            }
            catch
            {
                AssetDatabase.DeleteAsset(destination);
                throw;
            }
        }

        internal AnimationClip ReplaceOriginal(out string backupPath)
        {
            backupPath = null;
            if (!CanReplace)
                throw new InvalidOperationException("含 FBX 内嵌纹理、相机或灯光的文件请使用另存。");
            if (!originalHash.SequenceEqual(HashFile(sourcePath)) ||
                File.ReadAllText(sourcePath + ".meta") != meta)
                throw new InvalidOperationException("验证期间源 FBX 或导入设置发生变化，请重新生成候选。");
            if (!hasChanges)
                return FindClip(sourcePath, clipId, sourceGuid, contract);

            string directory = Path.Combine("UserSettings", "MotionRetargetBackups",
                DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(directory);
            string backup = Path.Combine(directory, Path.GetFileName(sourcePath));
            File.Copy(sourcePath + ".meta", backup + ".meta");
            // Use a sibling staging file on the same volume for an atomic Windows replace.
            string temp = sourcePath + "." + Guid.NewGuid().ToString("N") + ".tmp~";
            bool replaced = false;
            try
            {
                File.Copy(stagePath, temp);
                File.Replace(temp, sourcePath, backup);
                replaced = true;
                if (replacementMeta != meta)
                    File.WriteAllText(sourcePath + ".meta", replacementMeta);
                AssetDatabase.ImportAsset(sourcePath, ImportNow);
                var clip = FindClip(sourcePath, clipId, sourceGuid, contract);
                if (File.ReadAllText(sourcePath + ".meta") != replacementMeta)
                    throw new InvalidOperationException("写回后导入配置发生变化，正在还原原文件。");
                VerifyPlayback(target, clip, expected, null, out _);
                backupPath = Path.GetFullPath(backup);
                return clip;
            }
            catch
            {
                if (replaced)
                {
                    try
                    {
                        File.Copy(backup, temp);
                        File.Replace(temp, sourcePath, null);
                        File.Copy(backup + ".meta", sourcePath + ".meta", true);
                        AssetDatabase.ImportAsset(sourcePath, ImportNow);
                        FindClip(sourcePath, clipId, sourceGuid, contract);
                    }
                    catch (Exception rollback)
                    {
                        throw new IOException("写回失败，自动还原也失败。原始 FBX 和 .meta 备份位于 " + Path.GetFullPath(backup), rollback);
                    }
                }
                throw;
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        public void Dispose()
        {
            if (AssetDatabase.IsValidFolder(stageFolder))
                AssetDatabase.DeleteAsset(stageFolder);
        }

        private static byte[] HashFile(string path)
        {
            using (var file = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return hash.ComputeHash(file);
        }

        private static bool SupportsWriteback(GameObject model, string path)
        {
            return model.GetComponentsInChildren<Camera>(true).Length == 0 &&
                model.GetComponentsInChildren<Light>(true).Length == 0 &&
                !AssetDatabase.LoadAllAssetsAtPath(path).Any(asset => asset is Texture);
        }

        private static HashSet<(long, string)> MeshFingerprints(string path)
        {
            var result = new HashSet<(long, string)>();
            foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>())
            {
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mesh, out string _, out long id))
                    throw new InvalidOperationException("无法校验源网格：" + mesh.name);
                using (var meshes = MeshUtility.AcquireReadOnlyMeshData(mesh))
                using (var stream = new MemoryStream())
                using (var writer = new BinaryWriter(stream))
                using (var hash = SHA256.Create())
                {
                    var data = meshes[0];
                    writer.Write(data.vertexCount);
                    writer.Write(data.vertexBufferCount);
                    for (int buffer = 0; buffer < data.vertexBufferCount; buffer++)
                    {
                        byte[] vertices = data.GetVertexData<byte>(buffer).ToArray();
                        writer.Write(vertices.Length);
                        writer.Write(vertices);
                    }
                    writer.Write((int)mesh.indexFormat);
                    writer.Write(data.GetIndexData<byte>().ToArray());
                    for (int i = 0; i < data.subMeshCount; i++)
                    {
                        var subMesh = data.GetSubMesh(i);
                        writer.Write((int)subMesh.topology);
                        writer.Write(subMesh.indexStart);
                        writer.Write(subMesh.indexCount);
                        writer.Write(subMesh.baseVertex);
                    }
                    writer.Flush();
                    stream.Position = 0;
                    result.Add((id, Convert.ToBase64String(hash.ComputeHash(stream))));
                }
            }
            return result;
        }

        private static Samples Sample(MotionRetargetSession session, GameObject sourceModel, Vector3 poseOffset,
            Action<string, int, int> progress)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(sourceModel, scene);
                var source = new RetargetRig(model);
                if (!source.Animator.isHuman || !source.Animator.avatar.isValid)
                    throw new InvalidOperationException("原 FBX 的骨架缺少有效的 Humanoid Avatar。");

                int count = session.LastFrame + 1;
                Transform[] sourceBones = Bones.Select(source.Bone).Where(bone => bone).Distinct().ToArray();
                var result = new Samples(count, sourceBones);
                int targetHips = session.Target.Index(HumanBodyBones.Hips);
                int sourceHips = Array.IndexOf(sourceBones, source.Bone(HumanBodyBones.Hips));
                result.Hips = result.Edits[sourceHips];
                var hipEdit = session.Profile.adjustments.Find(edit => session.Target.Index(edit.path) == targetHips);
                result.FitPlacement = (hipEdit != null && hipEdit.position.sqrMagnitude > .00000001f) ||
                    poseOffset.sqrMagnitude > .00000001f;
                if (result.FitPlacement)
                    result.HipSpaces = new Matrix4x4[count];
                var checks = GetBoneChecks(session.Target, session.Profile);
                if (session.Profile.lockFootContacts && session.HasLegs && !session.ContactsCurrent)
                    session.AnalyzeContacts((i, n) => progress?.Invoke("分析脚部支撑", i, n));
                using (var sampleSource = new MotionSampler(source, session.Profile.clip))
                using (var targetHandler = new HumanPoseHandler(session.Target.Animator.avatar, session.Target.Root))
                using (var sourceHandler = new HumanPoseHandler(source.Animator.avatar, source.Root))
                {
                    var offsets = new JointPose[sourceBones.Length];
                    var rawTarget = new HumanPose();
                    var corrected = new HumanPose();
                    var projected = new HumanPose();
                    float targetScale = session.Target.HumanScale;
                    float sourceScale = source.HumanScale;
                    for (int frame = 0; frame < count; frame++)
                    {
                        progress?.Invoke("转换站台 Humanoid 姿态", frame, count);
                        result.Times[frame] = session.TimeAtFrame(frame);
                        session.Evaluate(frame, false);
                        targetHandler.GetHumanPose(ref rawTarget);
                        Quaternion targetAxes = Quaternion.Inverse(session.Target.Root.rotation);
                        session.Evaluate(frame, true);
                        targetHandler.GetHumanPose(ref corrected);
                        result.Expected[frame] = new PoseSnapshot(session.Target, checks, poseOffset);

                        sampleSource.Sample(result.Times[frame]);
                        sourceHandler.GetHumanPose(ref projected);
                        projected.bodyPosition = source.Root.InverseTransformPoint(projected.bodyPosition * sourceScale) / sourceScale;
                        projected.bodyRotation = Quaternion.Inverse(source.Root.rotation) * projected.bodyRotation;
                        sourceHandler.SetHumanPose(ref projected);
                        if (result.FitPlacement)
                        {
                            var parent = sourceBones[sourceHips].parent;
                            result.HipSpaces[frame] = parent.worldToLocalMatrix *
                                Matrix4x4.Rotate(source.Root.rotation * targetAxes) *
                                Matrix4x4.Scale(Vector3.one * (sourceScale / targetScale));
                        }
                        for (int i = 0; i < sourceBones.Length; i++)
                            offsets[i] = new JointPose(sourceBones[i]);

                        // Transfer only differences from the target preview. This retains
                        // the original source curves for channels that weren't edited.
                        for (int muscle = 0; muscle < projected.muscles.Length; muscle++)
                            projected.muscles[muscle] += corrected.muscles[muscle] - rawTarget.muscles[muscle];
                        projected.bodyPosition += targetAxes * (corrected.bodyPosition - rawTarget.bodyPosition);
                        var delta = corrected.bodyRotation * Quaternion.Inverse(rawTarget.bodyRotation);
                        projected.bodyRotation = targetAxes * delta * Quaternion.Inverse(targetAxes) * projected.bodyRotation;
                        sourceHandler.SetHumanPose(ref projected);

                        for (int i = 0; i < sourceBones.Length; i++)
                        {
                            var bone = sourceBones[i];
                            result.Edits[i].Set(frame, Quaternion.Inverse(offsets[i].Rotation) * bone.localRotation,
                                bone.localPosition - offsets[i].Position);
                        }
                    }
                }
                return result;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private AnimationClip FitBakedPlacement(MotionRetargetSession session, AnimationClip candidate, Samples samples,
            ModelImporterClipAnimation definition, float importScale, double clipStart, Action<string, int, int> progress)
        {
            if (!samples.FitPlacement || (!definition.lockRootPositionXZ && !definition.lockRootHeightY))
                return candidate;

            progress?.Invoke("补偿重导入后的骨盆位移", 0, 1);
            Vector3 error = HipPositionError(session, candidate, samples);
            var horizontal = new Vector3(error.x, 0, error.z);
            if (definition.lockRootPositionXZ && horizontal.sqrMagnitude > .000001f)
            {
                if (!definition.keepOriginalPositionXZ)
                {
                    candidate = ReimportPlacement(clip => clip.keepOriginalPositionXZ = true);
                    error = HipPositionError(session, candidate, samples);
                    horizontal = new Vector3(error.x, 0, error.z);
                }
                for (int frame = 0; frame < samples.Times.Length; frame++)
                {
                    var hips = samples.Hips;
                    hips.Set(frame, hips.Rotations[frame], hips.Translations[frame] +
                        samples.HipSpaces[frame].MultiplyVector(horizontal));
                }
                string fitPath = stageFolder + "/" + Guid.NewGuid().ToString("N") + ".fbx";
                FbxTakeWriter.Write(Path.GetFullPath(sourcePath), Path.GetFullPath(fitPath),
                    definition.takeName, samples.Times, importScale, samples.Edits, clipStart);
                File.Replace(fitPath, stagePath, null);
                AssetDatabase.ImportAsset(stagePath, ImportNow);
                candidate = FindClip(stagePath, clipId, null, contract);
                error = HipPositionError(session, candidate, samples);
            }
            if (definition.lockRootHeightY && Mathf.Abs(error.y) > .001f)
            {
                // Importer height offsets shift the extracted root in normalized Avatar units.
                candidate = ReimportPlacement(clip => clip.heightOffset -= error.y / session.Target.HumanScale);
            }
            return candidate;
        }

        private AnimationClip ReimportPlacement(Action<ModelImporterClipAnimation> edit)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(stagePath);
            var definitions = importer.clipAnimations;
            if (definitions.Length == 0)
                definitions = importer.defaultClipAnimations;
            edit(definitions[0]);
            importer.clipAnimations = definitions;
            importer.SaveAndReimport();
            return FindClip(stagePath, clipId, null, contract);
        }

        private static Vector3 HipPositionError(MotionRetargetSession source, AnimationClip candidate, Samples samples)
        {
            var profile = ScriptableObject.CreateInstance<MotionRetargetProfile>();
            profile.target = source.Profile.target;
            profile.clip = candidate;
            try
            {
                using (var replay = new MotionRetargetSession(profile))
                {
                    replay.Evaluate(0, false);
                    int hips = replay.Target.Index(HumanBodyBones.Hips);
                    var expected = samples.Expected[0];
                    return expected.Bones.First(pose => pose.Index == hips).Position - replay.Target.Joints[hips].position;
                }
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        private static Dictionary<int, (float PositionWarning, float AngleLimit)> GetBoneChecks(
            RetargetRig rig, MotionRetargetProfile profile)
        {
            var checks = Bones.Where(bone => rig.Index(bone) > 0).GroupBy(rig.Index)
                .ToDictionary(group => group.Key, group => (PositionTolerance,
                    IsFinger(group.First()) ? FingerAngleLimit : BodyAngleLimit));
            foreach (var edit in profile.adjustments)
            {
                int index = rig.Index(edit.path);
                if (index <= 0)
                    continue;
                float distance = edit.position.magnitude;
                float warning = distance > 0 ? Mathf.Clamp(distance * .25f, .002f, PositionTolerance) : PositionTolerance;
                checks[index] = (warning, checks.TryGetValue(index, out var check) ? check.Item2 : BodyAngleLimit);
            }
            return checks;
        }

        private static bool IsFinger(HumanBodyBones bone) =>
            bone >= HumanBodyBones.LeftThumbProximal && bone <= HumanBodyBones.RightLittleDistal;

        private static string VerifyPlayback(GameObject target, AnimationClip candidate, PoseSnapshot[] samples,
            Action<string, int, int> progress, out bool approximation)
        {
            var profile = ScriptableObject.CreateInstance<MotionRetargetProfile>();
            profile.target = target;
            profile.clip = candidate;
            try
            {
                using (var replay = new MotionRetargetSession(profile))
                {
                    float maxRoot = 0;
                    float maxPos = 0;
                    float maxAngle = 0;
                    string worst = null;
                    float largest = 1;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        progress?.Invoke("对照重导入后的 Humanoid 动作", i, samples.Length);
                        replay.Evaluate(i, false);
                        var expected = samples[i];
                        float root = Vector3.Distance(replay.Target.Root.position, expected.RootPosition);
                        float rootAngle = Quaternion.Angle(replay.Target.Root.rotation, expected.RootRotation);
                        if (!(root <= RootTolerance && rootAngle <= AngleTolerance))
                            throw new InvalidOperationException($"Humanoid 重导入后第 {i} 帧的根运动有偏差（{root * 100:F1} cm / {rootAngle:F1}°）。原片段尚未替换。");
                        maxRoot = Mathf.Max(maxRoot, root);
                        foreach (var pose in expected.Bones)
                        {
                            Transform bone = replay.Target.Joints[pose.Index];
                            float position = Vector3.Distance(pose.Position, bone.position);
                            float angle = Quaternion.Angle(pose.Rotation, bone.rotation);
                            if (!(position <= BodyPositionLimit && angle <= pose.AngleLimit))
                                throw new InvalidOperationException(
                                    $"第 {i} 帧的「{bone.name}」与校准后预览偏差过大（{position * 100:F1} cm / {angle:F1}°）。若需保留这条逐骨曲线，可烘焙到新 .anim。原片段尚未替换。");
                            float error = Mathf.Max(position / pose.PositionWarning, angle / AngleTolerance);
                            if (error > largest)
                            {
                                largest = error;
                                worst = $"最大差异位于第 {i} 帧「{bone.name}」（{position * 100:F1} cm / {angle:F1}°）。";
                            }
                            maxPos = Mathf.Max(maxPos, position);
                            maxAngle = Mathf.Max(maxAngle, angle);
                        }
                    }
                    approximation = worst != null;
                    string result = $"已检查 {samples.Length} 帧，根位置最大误差 {maxRoot * 100:F2} cm，骨骼最大误差 {maxPos * 100:F2} cm / {maxAngle:F2}°。";
                    return approximation ? result + "\nHumanoid 会近似播放部分姿态。" + worst : result;
                }
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        private static AnimationClip FindClip(string path, long id, string guid, ClipContract expected)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().SingleOrDefault(asset =>
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string actualGuid, out long actualId) &&
                actualId == id && (guid == null || guid == actualGuid));
            if (!clip || !clip.humanMotion || clip.name != expected.Name || clip.isLooping != expected.Loop ||
                Mathf.Abs(clip.frameRate - expected.Rate) > .001f || Mathf.Abs(clip.length - expected.Length) > .002f)
                throw new InvalidOperationException("重导入后片段身份、Humanoid 类型、时长、帧率或循环标记发生变化。");
            return clip;
        }

        private static HashSet<(long, Type)> AssetIdentities(string path)
        {
            var result = new HashSet<(long, Type)>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long id))
                    result.Add((id, asset.GetType()));
            return result;
        }

        private readonly struct ClipContract
        {
            internal readonly string Name;
            internal readonly float Rate;
            internal readonly float Length;
            internal readonly bool Loop;

            internal ClipContract(AnimationClip clip)
            {
                Name = clip.name;
                Rate = clip.frameRate;
                Length = clip.length;
                Loop = clip.isLooping;
            }
        }

        private sealed class Samples
        {
            internal readonly float[] Times;
            internal readonly PoseSnapshot[] Expected;
            internal readonly FbxTakeWriter.JointEdits[] Edits;
            internal FbxTakeWriter.JointEdits Hips;
            internal Matrix4x4[] HipSpaces;
            internal bool FitPlacement;

            internal Samples(int count, Transform[] sourceBones)
            {
                Times = new float[count];
                Expected = new PoseSnapshot[count];
                Edits = sourceBones.Select(bone => new FbxTakeWriter.JointEdits(bone.name, count)).ToArray();
            }
        }

        private readonly struct PoseSnapshot
        {
            internal readonly Vector3 RootPosition;
            internal readonly Quaternion RootRotation;
            internal readonly BoneSnapshot[] Bones;

            internal PoseSnapshot(RetargetRig rig, Dictionary<int, (float PositionWarning, float AngleLimit)> checks,
                Vector3 poseOffset)
            {
                // A baked axis keeps the GameObject at its scene anchor. The bones still match the adjusted preview.
                RootPosition = rig.Root.position - poseOffset;
                RootRotation = rig.Root.rotation;
                Bones = checks.Select(pair => new BoneSnapshot(pair.Key, pair.Value.PositionWarning, pair.Value.AngleLimit, rig)).ToArray();
            }
        }

        private readonly struct BoneSnapshot
        {
            internal readonly int Index;
            internal readonly Vector3 Position;
            internal readonly Quaternion Rotation;
            internal readonly float PositionWarning;
            internal readonly float AngleLimit;

            internal BoneSnapshot(int index, float positionWarning, float angleLimit, RetargetRig rig)
            {
                Index = index;
                Position = rig.Joints[index].position;
                Rotation = rig.Joints[index].rotation;
                PositionWarning = positionWarning;
                AngleLimit = angleLimit;
            }
        }
    }
}
