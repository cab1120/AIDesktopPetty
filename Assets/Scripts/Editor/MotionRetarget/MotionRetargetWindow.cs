using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    public sealed class MotionRetargetWindow : EditorWindow
    {
        private static readonly string[] Tabs = { "模型与动作", "姿态与比例", "逐骨调整", "脚部与地面", "烘焙" };
        private static readonly string[] InputModes = { "Humanoid 重定向", "源骨架映射", "接管现有动作" };

        [SerializeField] private MotionRetargetProfile working;
        [SerializeField] private MotionRetargetProfile config;
        [SerializeField] private int tab;
        private SerializedObject properties;
        private MotionRetargetSession session;
        private string issue;
        private string status;
        private string filter = "";
        private string selectedBone;
        private Vector2 scroll;
        private Vector2 orbit;
        private Vector3 pan;
        private float zoom = 1;
        private bool follow = true;
        private bool corrected = true;
        private bool playing;
        private double playStart;
        private int playFrom;
        private int frame;
        private Vector3 fixedCameraRoot;

        [MenuItem("Tools/AIDesktopPetty/动作重定向工作台")]
        public static void Open()
        {
            var window = GetWindow<MotionRetargetWindow>("动作重定向");
            window.minSize = new Vector2(780, 480);
        }

        private void OnEnable()
        {
            if (!working)
                working = CreateInstance<MotionRetargetProfile>();
            // The draft is temporary, but HideAndDontSave would also make its fields read-only.
            working.hideFlags = HideFlags.DontSave;
            properties = new SerializedObject(working);
            EditorApplication.update += Playback;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Undo.undoRedoPerformed += OnUndo;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Playback;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Undo.undoRedoPerformed -= OnUndo;
            ClosePreview();
            properties?.Dispose();
            properties = null;
        }

        private void OnDestroy()
        {
            if (working)
                DestroyImmediate(working);
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                ClosePreview();
        }

        private void OnUndo()
        {
            // An undo can replace the model, clip, or input mode used by the samplers.
            ClosePreview();
            Repaint();
        }

        private void OnGUI()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUILayout.HelpBox("退出 Play Mode 后可在工作台编辑和烘焙。", MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                float leftWidth = Mathf.Clamp(position.width * .46f, 355, 440);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(leftWidth)))
                {
                    int nextTab = GUILayout.Toolbar(tab, Tabs);
                    if (nextTab != tab)
                        scroll = Vector2.zero;
                    tab = nextTab;

                    using (var panel = new EditorGUILayout.ScrollViewScope(scroll, GUILayout.ExpandHeight(true)))
                    {
                        scroll = panel.scrollPosition;
                        DrawSettings();
                    }
                }

                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                    DrawPreview();
            }
        }

        private void DrawSettings()
        {
            properties.Update();
            switch (tab)
            {
                case 0:
                    DrawInputs();
                    break;
                case 1:
                    DrawPoseSettings();
                    break;
                case 2:
                    DrawBone();
                    break;
                case 3:
                    DrawFeet();
                    break;
                case 4:
                    DrawBake();
                    break;
            }

            if (properties.ApplyModifiedProperties())
                RefreshPose(false);
        }

        private void DrawInputs()
        {
            config = (MotionRetargetProfile)EditorGUILayout.ObjectField("配置资产", config, typeof(MotionRetargetProfile), false);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("新建配置"))
                {
                    ResetConfig();
                    return;
                }
                using (new EditorGUI.DisabledScope(config == null))
                    if (GUILayout.Button("读取配置"))
                        LoadConfig();
                if (GUILayout.Button("另存配置"))
                    Run(SaveConfig);
            }

            EditorGUILayout.Space();
            var previousClip = working.clip;
            var previousTarget = working.target;
            var previousSource = working.source;
            var previousMode = working.input;
            var input = properties.FindProperty(nameof(working.input));
            input.enumValueIndex = EditorGUILayout.Popup("输入方式", input.enumValueIndex, InputModes);
            Field(nameof(working.clip), "源动作");
            Field(nameof(working.target), "目标模型");
            if (input.enumValueIndex == (int)MotionInput.SourceSkeleton)
            {
                Field(nameof(working.source), "源模型");
                if (GUILayout.Button("从动作资产取源模型"))
                {
                    var clip = properties.FindProperty(nameof(working.clip)).objectReferenceValue;
                    var asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GetAssetPath(clip)) as GameObject;
                    if (asset)
                        properties.FindProperty(nameof(working.source)).objectReferenceValue = asset;
                    else
                        issue = "该动作没有同文件的模型。请拖入与动作匹配的源 FBX 或 Prefab。";
                }
            }

            if (!properties.ApplyModifiedProperties())
                return;

            if (previousClip != working.clip)
            {
                working.firstFrame = 0;
                working.lastFrame = -1;
                working.loopOutput = working.clip && working.clip.isLooping;
                frame = 0;
            }

            if (previousTarget != working.target)
            {
                working.adjustments.Clear();
                selectedBone = null;
            }

            if (previousTarget != working.target || previousSource != working.source)
                working.mappings.Clear();

            if (previousClip != working.clip || previousTarget != working.target ||
                previousSource != working.source || previousMode != working.input)
                ClosePreview();
            properties.Update();
        }

        private void DrawPoseSettings()
        {
            EditorGUILayout.LabelField("根节点", EditorStyles.boldLabel);
            Field(nameof(working.rootOffset), "根位移 · 世界 XYZ（米）");
            Slider(nameof(working.translationScale), "位移比例", 0, 3);
            Slider(nameof(working.yaw), "整体朝向 Y（°）", -180, 180);
            if (GUILayout.Button("根位移归零"))
                properties.FindProperty(nameof(working.rootOffset)).vector3Value = Vector3.zero;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("头、颈、胸", EditorStyles.boldLabel);
            Field(nameof(working.headDegrees), "头部 XYZ（°）");
            Field(nameof(working.neckDegrees), "颈部 XYZ（°）");
            Field(nameof(working.chestDegrees), "胸部 XYZ（°）");
            Slider(nameof(working.headReference), "头部首帧对齐", 0, 1);
            Slider(nameof(working.neckReference), "颈部首帧对齐", 0, 1);
            Slider(nameof(working.headLiftCm), "颈头抬升（厘米）", -20, 20);
            Slider(nameof(working.neckLiftShare), "分配给颈根", 0, 1);

            EditorGUILayout.Space();
            Slider(nameof(working.handSpacing), "双手间距比例", 0, 2);
            Slider(nameof(working.fingerStrength), "手指动作强度", 0, 1);
            if (session != null && !session.HasArms)
                EditorGUILayout.HelpBox("双手间距需要有效的左右 Humanoid 手臂映射。", MessageType.Info);
        }

        private void DrawBone()
        {
            if (session == null)
            {
                EditorGUILayout.HelpBox("建立预览后可搜索和编辑目标骨骼。", MessageType.Info);
                return;
            }

            if (session.Source != null && GUILayout.Button("重新自动映射"))
            {
                Undo.RecordObject(working, "重新自动映射");
                working.mappings = session.AutoMap();
                RefreshPose(true);
            }

            int mappingCount = working.mappings.Count;
            if (session.Source != null)
                EditorGUILayout.LabelField($"已映射 {mappingCount} 个目标节点");

            filter = EditorGUILayout.TextField("搜索目标骨骼", filter);
            string[] paths = session.Target.Paths.Skip(1)
                .Where(p => p.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (paths.Length == 0)
            {
                EditorGUILayout.HelpBox("没有匹配的骨骼路径。", MessageType.Info);
                return;
            }

            int choice = Mathf.Max(Array.IndexOf(paths, selectedBone), 0);
            selectedBone = paths[EditorGUILayout.Popup("目标骨骼", choice, paths.Select(Leaf).ToArray())];
            EditorGUILayout.SelectableLabel(selectedBone, EditorStyles.helpBox, GUILayout.Height(32));
            if (GUILayout.Button("聚焦目标骨骼"))
            {
                Transform joint = session.Target.Joints[session.Target.Index(selectedBone)];
                pan = joint.position - CameraOrigin();
                zoom = .38f;
            }

            if (session.Source != null)
                DrawMapping(selectedBone);

            var edit = working.adjustments.Find(item => item.path == selectedBone);
            EditorGUI.BeginChangeCheck();
            var space = (OffsetSpace)EditorGUILayout.Popup("坐标空间", (int)(edit?.space ?? OffsetSpace.Bone),
                new[] { "骨骼局部", "世界" });
            Vector3 degrees = EditorGUILayout.Vector3Field("旋转 XYZ（°）", edit?.degrees ?? Vector3.zero);
            Vector3 offset = EditorGUILayout.Vector3Field("位移 XYZ（米）", edit?.position ?? Vector3.zero);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(working, "调整骨骼");
                if (edit == null)
                {
                    edit = new BoneAdjustment { path = selectedBone };
                    working.adjustments.Add(edit);
                }
                edit.space = space;
                edit.degrees = degrees;
                edit.position = offset;
                RefreshPose(false);
            }

            using (new EditorGUI.DisabledScope(edit == null))
                if (GUILayout.Button("重置此骨微调"))
                {
                    Undo.RecordObject(working, "重置骨骼");
                    working.adjustments.Remove(edit);
                    RefreshPose(false);
                }

            if (working.adjustments.Count > 0)
                EditorGUILayout.LabelField($"已添加 {working.adjustments.Count} 条逐骨调整", EditorStyles.miniLabel);
        }

        private void DrawMapping(string targetPath)
        {
            var entry = working.mappings.Find(item => item.target == targetPath);
            string[] paths = session.Source.Paths;
            int current = Mathf.Max(Array.IndexOf(paths, entry?.source), 0);
            int next = EditorGUILayout.Popup("源骨骼", current,
                paths.Select((path, i) => i == 0 ? "(未映射)" : path).ToArray());
            if (next == current)
                return;

            Undo.RecordObject(working, "修改源骨骼映射");
            working.mappings.RemoveAll(item => item.target == targetPath);
            if (next > 0)
                working.mappings.Add(new BoneMapping { target = targetPath, source = paths[next] });
            RefreshPose(true);
        }

        private void DrawFeet()
        {
            using (new EditorGUI.DisabledScope(session != null && !session.CanMatchSourceFeet))
                Field(nameof(working.sourceFootPositions), "按源脚位置求解");
            Field(nameof(working.groundFeet), "防止脚踝穿过地面");
            Field(nameof(working.lockFootContacts), "支撑段防滑");
            Field(nameof(working.groundHeight), "地面高度偏移（米）");
            Slider(nameof(working.ankleHeightCm), "脚踝到脚底（厘米）", 0, 30);
            Slider(nameof(working.contactHeightCm), "接触高度阈值（厘米）", 0, 30);
            Slider(nameof(working.contactSpeedCm), "接触速度阈值（厘米/秒）", 0, 100);
            if (session == null)
                return;
            if (!session.HasLegs)
                EditorGUILayout.HelpBox("脚部求解需要目标 Avatar 的左右大腿、小腿和脚骨。", MessageType.Info);
            else
                EditorGUILayout.LabelField(session.ContactsCurrent ? $"已分析 {session.ContactCount} 个支撑区间" :
                    "当前参数尚未分析支撑区间。");

            using (new EditorGUI.DisabledScope(!session.HasLegs))
                if (GUILayout.Button("重新分析脚部支撑"))
                {
                    properties.ApplyModifiedProperties();
                    Run(() =>
                    {
                        session.AnalyzeContacts((i, count) => Progress("分析脚部支撑", i, count));
                        RefreshPose(false);
                    }, true);
                }
        }

        private void DrawBake()
        {
            Field(nameof(working.firstFrame), "起始帧");
            Field(nameof(working.lastFrame), "结束帧（-1 为动作末帧）");
            Field(nameof(working.frameStep), "帧步长");
            Field(nameof(working.loopOutput), "循环播放");
            Field(nameof(working.outputName), "新动作名称");
            EditorGUILayout.HelpBox("生成目标骨架的 Transform 曲线。独立 Animator 回放时，将 Avatar 设为 None，并关闭 Apply Root Motion。", MessageType.Info);
            using (new EditorGUI.DisabledScope(session == null))
            {
                if (GUILayout.Button("烘焙到新 .anim", GUILayout.Height(28)))
                {
                    properties.ApplyModifiedProperties();
                    Run(Bake, true);
                }
                if (GUILayout.Button("导出新 Humanoid FBX"))
                {
                    properties.ApplyModifiedProperties();
                    Run(() => ExportHumanoidFbx(false), true);
                }
                if (GUILayout.Button("验证并写回原 FBX 的 Motion"))
                {
                    properties.ApplyModifiedProperties();
                    Run(() => ExportHumanoidFbx(true), true);
                }
            }
        }

        private void DrawPreview()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!working.target || !working.clip))
                    if (GUILayout.Button(session == null ? "建立实时预览" : "重建预览"))
                        Run(BuildPreview);
                using (new EditorGUI.DisabledScope(session == null))
                    if (GUILayout.Button("关闭预览"))
                        ClosePreview();
            }
            if (!string.IsNullOrEmpty(issue))
                EditorGUILayout.HelpBox(issue, MessageType.Warning);
            if (!string.IsNullOrEmpty(status))
                EditorGUILayout.LabelField(status, EditorStyles.wordWrappedMiniLabel);

            if (session == null)
            {
                GUILayout.FlexibleSpace();
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "暂停" : "播放", GUILayout.Width(50)))
                {
                    playing = !playing;
                    playStart = EditorApplication.timeSinceStartup;
                    playFrom = frame;
                }
                bool next = GUILayout.Toolbar(corrected ? 1 : 0, new[] { "原姿态", "校准后" }) == 1;
                if (next != corrected)
                {
                    corrected = next;
                    RefreshPose(false);
                }
                follow = GUILayout.Toggle(follow, "跟随", EditorStyles.miniButton, GUILayout.Width(45));
                if (GUILayout.Button("重置镜头", GUILayout.Width(70)))
                    ResetCamera();
            }

            int nextFrame = EditorGUILayout.IntSlider("当前帧", frame, 0, session.LastFrame);
            if (nextFrame != frame)
            {
                playing = false;
                frame = nextFrame;
                RefreshPose(false);
            }

            Rect rect = GUILayoutUtility.GetRect(10, 220, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            HandleCamera(rect);
            if (Event.current.type == EventType.Repaint)
                Render(rect);
            EditorGUILayout.LabelField("左键旋转 · 右键平移 · 滚轮缩放", EditorStyles.centeredGreyMiniLabel);
        }

        private void Render(Rect rect)
        {
            if (rect.width < 1 || rect.height < 1)
                return;
            var view = session.View;
            var cam = view.camera;
            float size = session.CameraSize * zoom;
            float groundY = session.Ground;
            Vector3 center = CameraOrigin() + pan;
            var rotation = Quaternion.Euler(orbit.y, orbit.x, 0);
            cam.transform.SetPositionAndRotation(center + rotation * new Vector3(0, 0, size * 4.5f), rotation * Quaternion.Euler(0, 180, 0));
            cam.orthographic = true;
            cam.orthographicSize = size;
            cam.nearClipPlane = .01f;
            cam.farClipPlane = Mathf.Max(30, size * 15);
            cam.clearFlags = CameraClearFlags.Color;
            cam.backgroundColor = new Color(.14f, .16f, .2f);
            view.lights[0].transform.rotation = Quaternion.Euler(30, 210, 0);
            view.lights[1].transform.rotation = Quaternion.Euler(25, 20, 0);
            view.ambientColor = new Color(.5f, .5f, .5f);
            view.BeginPreview(rect, GUIStyle.none);
            try
            {
                view.Render(true);
            }
            finally
            {
                view.EndAndDrawPreview(rect);
            }

            // Keep an orienting horizontal grid visible even when the clip travels.
            Handles.BeginGUI();
            Color saved = Handles.color;
            Handles.color = new Color(.4f, .65f, .82f, .46f);
            Vector3 anchor = new Vector3(center.x, groundY, center.z);
            float span = size * .8f;
            DrawGroundLine(rect, cam, anchor + Vector3.right * span, anchor - Vector3.right * span);
            DrawGroundLine(rect, cam, anchor + Vector3.forward * span, anchor - Vector3.forward * span);
            Handles.color = saved;
            Handles.EndGUI();
            if (tab == 2)
                DrawSelectedBone(rect, cam);
        }

        private void DrawSelectedBone(Rect rect, Camera camera)
        {
            int index = session.Target.Index(selectedBone);
            if (index <= 0)
                return;
            Vector3 point = camera.WorldToViewportPoint(session.Target.Joints[index].position);
            if (point.z <= 0 || point.x < 0 || point.x > 1 || point.y < 0 || point.y > 1)
                return;
            float x = rect.x + point.x * rect.width;
            float y = rect.y + (1 - point.y) * rect.height;
            EditorGUI.DrawRect(new Rect(x - 4, y - 4, 8, 8), new Color(.12f, .21f, .26f));
            EditorGUI.DrawRect(new Rect(x - 2, y - 2, 4, 4), new Color(.45f, .93f, 1f));
        }

        private static void DrawGroundLine(Rect rect, Camera camera, Vector3 start, Vector3 end)
        {
            Vector3 a = camera.WorldToViewportPoint(start);
            Vector3 b = camera.WorldToViewportPoint(end);
            if (a.z <= 0 || b.z <= 0)
                return;
            GUI.BeginClip(rect);
            Handles.DrawLine(new Vector2(a.x * rect.width, (1 - a.y) * rect.height),
                new Vector2(b.x * rect.width, (1 - b.y) * rect.height));
            GUI.EndClip();
        }

        private void HandleCamera(Rect rect)
        {
            var evt = Event.current;
            if (!rect.Contains(evt.mousePosition))
                return;
            if (evt.type == EventType.MouseDrag && evt.button == 0)
            {
                orbit.x += evt.delta.x * .45f;
                orbit.y = Mathf.Clamp(orbit.y + evt.delta.y * .45f, -80, 80);
                evt.Use();
                Repaint();
            }
            if (evt.type == EventType.MouseDrag && evt.button == 1)
            {
                Camera cam = session.View.camera;
                float units = cam.orthographicSize * 2 / Mathf.Max(1, rect.height);
                pan += (-cam.transform.right * evt.delta.x + cam.transform.up * evt.delta.y) * units;
                evt.Use();
                Repaint();
            }
            if (evt.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom * Mathf.Exp(evt.delta.y * .045f), .24f, 3.2f);
                evt.Use();
                Repaint();
            }
        }

        private Vector3 CameraOrigin() =>
            (follow ? session.Target.Root.position : fixedCameraRoot) + session.FocusOffset;

        private void ResetCamera()
        {
            orbit = new Vector2(0, -8);
            pan = Vector3.zero;
            zoom = 1;
            if (session != null)
                fixedCameraRoot = session.Target.Root.position;
        }

        private void BuildPreview()
        {
            ClosePreview();
            session = new MotionRetargetSession(working);
            if (session.Source != null && working.mappings.Count == 0)
            {
                working.mappings = session.AutoMap();
                session.UpdateBindings();
                session.RefreshReference();
            }
            frame = Mathf.Clamp(frame, 0, session.LastFrame);
            ResetCamera();
            RefreshPose(false);
        }

        private void ClosePreview()
        {
            playing = false;
            session?.Dispose();
            session = null;
        }

        private void RefreshPose(bool mappingChanged)
        {
            if (session == null)
                return;
            Run(() =>
            {
                session.UpdateBindings();
                if (mappingChanged)
                    session.RefreshReference();
                session.Evaluate(frame, corrected);
                Repaint();
            });
        }

        private void Playback()
        {
            if (!playing || session == null)
                return;
            int next = Mathf.FloorToInt((float)(EditorApplication.timeSinceStartup - playStart) * session.Rate);
            next = (playFrom + next) % (session.LastFrame + 1);
            if (next == frame)
                return;
            frame = next;
            RefreshPose(false);
        }

        private void LoadConfig()
        {
            ReplaceConfig(config);
            status = "已读取 " + config.name;
            if (SourceChanged())
                issue = "源动作与保存配置时的版本不同，可能已经包含旧偏移。请切换「原姿态 / 校准后」确认。";
        }

        private bool SourceChanged() => !string.IsNullOrEmpty(working.sourceVersion) &&
            working.sourceVersion != SourceVersion();

        private string SourceVersion()
        {
            string path = AssetDatabase.GetAssetPath(working.clip);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.GetAssetDependencyHash(path).ToString();
        }

        private void ResetConfig()
        {
            var blank = CreateInstance<MotionRetargetProfile>();
            ReplaceConfig(blank);
            DestroyImmediate(blank);
            config = null;
            status = null;
        }

        private void ReplaceConfig(MotionRetargetProfile settings)
        {
            ClosePreview();
            Undo.RecordObject(working, "更换动作配置");
            EditorUtility.CopySerialized(settings, working);
            working.hideFlags = HideFlags.DontSave;
            properties.Update();
            frame = 0;
            selectedBone = null;
            issue = null;
        }

        private void SaveConfig()
        {
            properties.ApplyModifiedProperties();
            string path = EditorUtility.SaveFilePanelInProject("另存动作配置", OutputName() + "_配置", "asset", "选择保存位置");
            if (string.IsNullOrEmpty(path))
                return;
            var copy = Instantiate(working);
            copy.sourceVersion = SourceVersion();
            copy.hideFlags = HideFlags.None;
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssetIfDirty(copy);
            config = copy;
            status = "已保存 " + path;
            EditorGUIUtility.PingObject(copy);
        }

        private void Bake()
        {
            string path = EditorUtility.SaveFilePanelInProject("烘焙到新动作", OutputName(), "anim", "选择保存位置");
            if (string.IsNullOrEmpty(path))
                return;
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            playing = false;
            AnimationClip clip = MotionClipBaker.Bake(session, Progress);
            try
            {
                clip.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(clip, path);
                AssetDatabase.SaveAssetIfDirty(clip);
            }
            catch
            {
                if (!EditorUtility.IsPersistent(clip))
                    DestroyImmediate(clip);
                throw;
            }
            status = "已生成 " + path;
            EditorGUIUtility.PingObject(clip);
            RefreshPose(false);
        }

        private string OutputName()
        {
            string name = string.IsNullOrWhiteSpace(working.outputName)
                ? (working.clip ? Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(working.clip)) : "动作") + "_校准"
                : working.outputName.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, '_');
            return name;
        }

        private void ExportHumanoidFbx(bool replace)
        {
            string destination = null;
            if (!replace)
            {
                destination = EditorUtility.SaveFilePanelInProject("导出新 Humanoid FBX", OutputName(),
                    "fbx", "选择保存位置");
                if (string.IsNullOrEmpty(destination))
                    return;
                destination = AssetDatabase.GenerateUniqueAssetPath(destination);
            }

            playing = false;
            try
            {
                using (var export = HumanoidFbxExport.Prepare(session, Progress))
                {
                    EditorUtility.ClearProgressBar();
                    if (!replace)
                    {
                        EditorGUIUtility.PingObject(export.SaveNew(destination));
                        status = "已导出 " + destination + "。 " + export.Validation;
                        return;
                    }

                    if (!export.CanReplace)
                        throw new InvalidOperationException("源 FBX 含内嵌纹理、相机或灯光，请使用「导出新 Humanoid FBX」。");
                    string sourceNote = SourceChanged()
                        ? "\n这份配置保存后源动作已更新。确认当前预览中的叠加效果符合预期。"
                        : "";
                    if (!EditorUtility.DisplayDialog("写回原 FBX",
                            export.SourcePath + "\n\n" + export.Validation + sourceNote +
                            "\n片段引用校验通过。写回会先备份原 FBX 和 .meta。",
                            export.HasApproximation ? "接受近似效果并备份写回" : "备份并写回", "取消"))
                        return;

                    ClosePreview();
                    AnimationClip clip = export.ReplaceOriginal(out string backup);
                    if (backup == null)
                    {
                        status = "源文件已包含本次导出的 Humanoid 曲线和导入设置。\n" + export.Validation;
                        return;
                    }

                    // The reimported clip includes the offsets already. Start an empty
                    // draft against it so previewing doesn't apply the same offsets twice.
                    var clean = CreateInstance<MotionRetargetProfile>();
                    clean.target = working.target;
                    clean.clip = clip;
                    clean.loopOutput = clip.isLooping;
                    ReplaceConfig(clean);
                    DestroyImmediate(clean);
                    config = null;
                    status = "已写回。备份位于 " + backup + "\n" + export.Validation;
                    EditorGUIUtility.PingObject(clip);
                }
            }
            finally
            {
                RefreshPose(false);
            }
        }

        private void Run(Action operation, bool tracksProgress = false)
        {
            issue = null;
            try
            {
                operation();
            }
            catch (OperationCanceledException)
            {
                status = "已取消";
            }
            catch (Exception ex)
            {
                playing = false;
                issue = ex.Message;
                if (!(ex is InvalidOperationException))
                    Debug.LogException(ex);
            }
            finally
            {
                if (tracksProgress)
                    EditorUtility.ClearProgressBar();
            }
        }

        private static void Progress(string label, int index, int count)
        {
            if (index % 16 == 0 && EditorUtility.DisplayCancelableProgressBar("动作重定向", label, index / (float)count))
                throw new OperationCanceledException();
        }

        private void Field(string field, string label) =>
            EditorGUILayout.PropertyField(properties.FindProperty(field), new GUIContent(label));

        private void Slider(string field, string label, float min, float max) =>
            EditorGUILayout.Slider(properties.FindProperty(field), min, max, new GUIContent(label));

        private static string Leaf(string path) => path.Substring(path.LastIndexOf('/') + 1);
    }
}
