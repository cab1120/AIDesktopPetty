
using AIDesktopPetty.Art.Scenes;
using UnityEngine;

public sealed class WorldActionDebugInput : MonoBehaviour
{
    [Header("M2 动作系统")]
    [SerializeField] private WorldActionQueue queue;
    [SerializeField] private CharacterFacade facade;
    [SerializeField] private WorldPOIRegistry registry;

    [Header("M2-05 完整交互")]
    [SerializeField]
    private VendingInteractionRunner vendingRunner;

    [SerializeField] private SakuramachiActorActions actorActions;
    
    [SerializeField]
    private WelcomeSequenceController welcome;

    [Header("独立 3DScene 测试")]
    [SerializeField]
    private bool standaloneTestMode = true;

    private bool standaloneInitialized;

    private const string RedVendingId =
        "sakuramachi.vending.red";

    private const string HomeId =
        "sakuramachi.home";

    private static readonly KeyCode[] CharacterActionKeys =
    {
        KeyCode.Alpha1, KeyCode.Keypad1, KeyCode.Alpha2, KeyCode.Keypad2,
        KeyCode.Alpha3, KeyCode.Keypad3, KeyCode.Alpha4, KeyCode.Keypad4,
        KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9
    };

    private void OnEnable()
    {
        if (queue != null)
            queue.ActionFinished += OnFinished;
    }

    private void Start()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (standaloneTestMode)
            InitializeStandalone();
#endif
    }

    // =====================================================
    // 独立场景初始化
    // =====================================================

    private void InitializeStandalone()
    {
        if (!standaloneTestMode)
        {
            Debug.LogWarning(
                "[M2] 当前不是独立场景测试模式");
            return;
        }

        if (queue == null ||
            facade == null ||
            registry == null)
        {
            Debug.LogError(
                "[M2] 初始化失败：Queue、Facade 或 Registry 未绑定");
            return;
        }

        if (!queue.isActiveAndEnabled ||
            !registry.isActiveAndEnabled)
        {
            Debug.LogError(
                "[M2] Queue 或 Registry 组件未启用");
            return;
        }

        if (standaloneInitialized && queue.IsAccepting)
        {
            Debug.Log("[M2] 动作系统已经初始化");
            return;
        }

        // 1. 初始化角色
        if (!facade.TryActivate(out string characterError))
        {
            Debug.LogError(
                "[M2] CharacterFacade 初始化失败：" +
                characterError);
            return;
        }

        // 2. 建立 POI 索引
        if (!registry.TryBuild(out string poiError))
        {
            Debug.LogError(
                "[M2] POIRegistry 初始化失败：" +
                poiError);

            facade.Deactivate();
            return;
        }

        // 3. 激活 ActionQueue
        // 仅用于独立场景测试，不代替 M1 的世界身份校验
        queue.Activate(() =>
            this != null &&
            isActiveAndEnabled &&
            facade != null &&
            facade.IsReady &&
            registry != null &&
            registry.isActiveAndEnabled &&
            registry.IsInitialized);

        standaloneInitialized = true;

        Debug.Log(
            "[M2] 独立场景初始化成功！" +
            $" CharacterReady={facade.IsReady}," +
            $" RegistryReady={registry.IsInitialized}," +
            $" QueueAccepting={queue.IsAccepting}");

        if (vendingRunner == null)
        {
            Debug.LogWarning(
                "[M2] 尚未绑定 VendingInteractionRunner，" +
                "基础动作可测试，完整饮料机交互不可用");
        }
    }

    // =====================================================
    // 按键输入
    // =====================================================

    private void Update()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD

        // F1：保留之前的独立场景初始化逻辑
        if (standaloneTestMode &&
            Input.GetKeyDown(KeyCode.F1))
        {
            InitializeStandalone();
            return;
        }
        
        if (welcome != null && welcome.IsActive)
            return;

        if (queue == null || !queue.IsAccepting)
            return;

#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        if (Input.GetKeyDown(KeyCode.F8) &&
            vendingRunner != null && vendingRunner.IsRunning)
        {
            Debug.Log("[VendingLua] TEST: invalidate the active session version", this);
            GlobalSession.InvalidateVersionForLuaVendingTest();
            return;
        }
#endif

        // 取消优先级最高，完整交互中也必须生效
        if (Pressed(KeyCode.Alpha0, KeyCode.Keypad0))
        {
            CancelAction();
            return;
        }

        foreach (KeyCode key in CharacterActionKeys)
        {
            if (!Input.GetKeyDown(key))
                continue;

            bool injectFailure = false;
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
            injectFailure = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
            if (!TryDispatchCharacterKey(key, out string error, injectFailure))
                Debug.LogWarning("[M2] 场景动作未启动：" + error, this);
            return;
        }

        // 完整交互正在运行时，禁止基础动作插队
        if (vendingRunner != null && vendingRunner.IsRunning)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Home))
        {
            Move(HomeId);
        }

        // -------------------------------------------------
        // 5 / 6：单独 LookAt
        // -------------------------------------------------

        else if (Input.GetKeyDown(KeyCode.Alpha5))
        {
            Look(RedVendingId);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha6))
        {
            Look(HomeId);
        }

        // -------------------------------------------------
        // 7：Wait
        // -------------------------------------------------

        else if (Input.GetKeyDown(KeyCode.Alpha7))
        {
            Submit(new WorldActionRequest(
                WorldActionKind.Wait,
                durationSeconds: 1f,
                timeoutSeconds: 3f));
        }

        // -------------------------------------------------
        // 8：Speak
        // -------------------------------------------------

        else if (Input.GetKeyDown(KeyCode.Alpha8))
        {
            Submit(new WorldActionRequest(
                WorldActionKind.Speak,
                parameter: "这里的风景真不错。"));
        }

        // -------------------------------------------------
        // 9：PlayEmote
        // -------------------------------------------------

        else if (Input.GetKeyDown(KeyCode.Alpha9))
        {
            Submit(new WorldActionRequest(
                WorldActionKind.PlayEmote,
                parameter: "Wave",
                durationSeconds: 1.5f));
        }

#endif
    }

    private static bool Pressed(
        KeyCode top,
        KeyCode keypad)
    {
        return Input.GetKeyDown(top) ||
               Input.GetKeyDown(keypad);
    }

    // =====================================================
    // 单独基础动作
    // =====================================================

    private void Move(string poiId)
    {
        Submit(new WorldActionRequest(
            WorldActionKind.MoveToPOI,
            poiId: poiId,
            timeoutSeconds: 15f));
    }

    private void Look(string poiId)
    {
        Submit(new WorldActionRequest(
            WorldActionKind.LookAt,
            poiId: poiId,
            timeoutSeconds: 4f));
    }

    private void Submit(WorldActionRequest request)
    {
        if (queue == null || !queue.IsAccepting)
        {
            Debug.LogWarning(
                "[M2] ActionQueue 尚未准备好");
            return;
        }

        if (vendingRunner != null && vendingRunner.IsRunning)
        {
            Debug.LogWarning(
                "[M2] 完整交互正在执行，不能插入基础动作");
            return;
        }

        if (!queue.TryEnqueue(request, out string error))
        {
            Debug.LogWarning(
                "[ActionQueue] 拒绝请求：" + error);
            return;
        }

        Debug.Log(
            $"[ActionQueue] 接受 {request.Kind}" +
            $" / RequestId={request.RequestId}");
    }

    // =====================================================
    // 检查用按键只转发至站台动作入口
    // =====================================================

    internal bool TryDispatchCharacterKey(KeyCode key, out string error, bool injectFailure = false)
    {
        SakuramachiActorAction action;
        switch (key)
        {
            case KeyCode.Alpha1:
            case KeyCode.Keypad1:
                action = SakuramachiActorAction.BuyRed;
                break;
            case KeyCode.Alpha2:
            case KeyCode.Keypad2:
                action = SakuramachiActorAction.BuyWhite;
                break;
            case KeyCode.Alpha3:
            case KeyCode.Keypad3:
                action = SakuramachiActorAction.Stretch;
                break;
            case KeyCode.Alpha4:
            case KeyCode.Keypad4:
                action = SakuramachiActorAction.Sit;
                break;
            case KeyCode.Keypad5:
                action = SakuramachiActorAction.Creative;
                break;
            case KeyCode.Keypad6:
                action = SakuramachiActorAction.Lonely;
                break;
            case KeyCode.Keypad7:
                action = SakuramachiActorAction.Protective;
                break;
            case KeyCode.Keypad8:
                action = SakuramachiActorAction.Soft;
                break;
            case KeyCode.Keypad9:
                action = SakuramachiActorAction.SlightlyHappy;
                break;
            default:
                error = "按键未绑定场景动作";
                return false;
        }

        if (actorActions == null)
        {
            error = "站台动作入口未绑定";
            return false;
        }

        bool started = actorActions.TryStart(action, injectFailure, out error);
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        if (started && injectFailure &&
            (action == SakuramachiActorAction.BuyRed || action == SakuramachiActorAction.BuyWhite))
            faultLabelUntil = Time.realtimeSinceStartup + 6f;
#endif
        return started;
    }

    // =====================================================
    // 取消
    // =====================================================

    private void CancelAction()
    {
        if (vendingRunner != null && vendingRunner.IsRunning)
        {
            // 先阻止交互流程提交后续动作
            vendingRunner.Cancel();

            Debug.Log("[M2] 已取消完整饮料机交互");
            return;
        }

        // 基础动作仍保持原来的取消语义
        queue?.CancelCurrent();

        Debug.Log("[M2] 已请求取消当前基础动作");
    }

    // =====================================================
    // 结果输出
    // =====================================================

    private void OnFinished(
        WorldActionRequest request,
        WorldActionResult result)
    {
        Debug.Log(
            $"[ActionQueue] " +
            $"RequestId={request.RequestId}, " +
            $"Kind={request.Kind}, " +
            $"Status={result.Status}, " +
            $"Detail={result.Detail}");
    }

    // =====================================================
    // 生命周期
    // =====================================================

#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
    private float faultLabelUntil;

    private void OnGUI()
    {
        if (Time.realtimeSinceStartup < faultLabelUntil)
        {
            GUI.Box(new Rect(16f, 16f, 360f, 36f),
                "TEST: injected first vending move failure");
        }
    }
#endif

    private void OnDisable()
    {
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        faultLabelUntil = 0f;
#endif
        if (queue != null)
            queue.ActionFinished -= OnFinished;

        // 只有本组件亲自创建的独立测试生命周期，
        // 才由它负责释放。
        // M1 正式世界的生命周期由 WorldBindings 管理。
        if (!standaloneInitialized)
            return;

        vendingRunner?.Cancel();

        if (queue != null)
            queue.Deactivate();

        if (facade != null)
            facade.Deactivate();

        if (registry != null)
            registry.Clear();

        standaloneInitialized = false;

        Debug.Log("[M2] 独立测试资源已清理");
    }
}
