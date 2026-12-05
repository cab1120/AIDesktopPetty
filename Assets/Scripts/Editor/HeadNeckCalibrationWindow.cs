using AIDesktopPetty.Character.World;
using UnityEditor;
using UnityEngine;

public sealed class HeadNeckCalibrationWindow : EditorWindow
{
    private const string IrohaProfilePath = "Assets/Config/Worlds/IrohaHeadNeckCalibration.asset";
    private const float AngleLimit = 45f;

    [SerializeField] private HeadNeckCalibrationProfile profile;
    private SerializedObject profileProperties;

    [MenuItem("Tools/AIDesktopPetty/头颈校准")]
    public static void Open()
    {
        GetWindow<HeadNeckCalibrationWindow>("头颈校准").minSize = new Vector2(300f, 270f);
    }

    private void OnEnable()
    {
        if (profile == null)
            profile = AssetDatabase.LoadAssetAtPath<HeadNeckCalibrationProfile>(IrohaProfilePath);
    }

    private void OnDisable()
    {
        profileProperties?.Dispose();
        profileProperties = null;
    }

    private void OnGUI()
    {
        profile = (HeadNeckCalibrationProfile)EditorGUILayout.ObjectField("角色配置", profile,
            typeof(HeadNeckCalibrationProfile), false);

        if (profile == null)
            return;

        if (profileProperties == null || profileProperties.targetObject != profile)
        {
            profileProperties?.Dispose();
            profileProperties = new SerializedObject(profile);
        }

        profileProperties.Update();
        EditorGUILayout.HelpBox("进入 Play Mode 后，在 Game 视图对照动作。角度沿角色模型的坐标轴计算。",
            MessageType.Info);
        EditorGUILayout.PropertyField(profileProperties.FindProperty("applyCalibration"),
            new GUIContent("启用校准", "取消勾选可实时对照原姿态，保留已调角度。"));

        SerializedProperty neck = profileProperties.FindProperty("neckDegrees");
        SerializedProperty head = profileProperties.FindProperty("headDegrees");
        using (new EditorGUI.DisabledScope(!profileProperties.FindProperty("applyCalibration").boolValue))
        {
            DrawAngles("颈部", neck);
            DrawAngles("头部", head);
        }

        bool save;
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("角度归零"))
            {
                neck.vector3Value = Vector3.zero;
                head.vector3Value = Vector3.zero;
            }

            save = GUILayout.Button("保存配置");
        }

        profileProperties.ApplyModifiedProperties();
        if (save)
        {
            AssetDatabase.SaveAssetIfDirty(profile);
            ShowNotification(new GUIContent("已保存配置"));
        }
    }

    private static void DrawAngles(string label, SerializedProperty angles)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        Vector3 value = angles.vector3Value;
        EditorGUI.BeginChangeCheck();
        value.x = EditorGUILayout.Slider("俯仰 X (°)", value.x, -AngleLimit, AngleLimit);
        value.y = EditorGUILayout.Slider("偏航 Y (°)", value.y, -AngleLimit, AngleLimit);
        value.z = EditorGUILayout.Slider("侧倾 Z (°)", value.z, -AngleLimit, AngleLimit);
        if (EditorGUI.EndChangeCheck())
            angles.vector3Value = value;
    }
}
