using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using XLua;

public enum HotUpdatePhase
{
    Idle, Checking, Downloading, Preloading, Validating, Ready, Error
}

public sealed class LuaRuntimeService : MonoBehaviour
{
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
    private const bool RemoteEnabled = true;
#else
    private const bool RemoteEnabled = false;
#endif

    private HotContentService content;
    private IEnumerator<object> startupLoad;
    private LuaEnv env;
    private LuaFunction factory;
    private VendingLuaFlow activeFlow;
    private bool starting;

    public HotUpdatePhase Phase { get; private set; }
    public string StatusText { get; private set; } = "等待初始化";
    public string ContentVersion { get; private set; }
    public bool IsReady => isActiveAndEnabled &&
        Phase == HotUpdatePhase.Ready && ContentVersion != null;

    public bool CanUseBuiltin => isActiveAndEnabled &&
        !starting && Phase == HotUpdatePhase.Error;
    public bool CanRetryRemote => RemoteEnabled && CanUseBuiltin;

    public VendingContentConfig Config => content?.Config;
    public AudioClip FeedbackClip => content?.FeedbackClip;

    public event Action StateChanged;

    private void Start()
    {
        BeginStartup(builtin: !RemoteEnabled);
    }

    public void RetryRemote()
    {
        if (CanRetryRemote)
            BeginStartup(builtin: false);
    }

    public void UseBuiltin()
    {
        Debug.Log($"[HotContent] UseBuiltin requested | phase={Phase}", this);
        if (CanUseBuiltin)
            BeginStartup(builtin: true);
    }

    private void BeginStartup(bool builtin)
    {
        if (starting || Phase == HotUpdatePhase.Ready)
            return;

        starting = true;
        StartCoroutine(Boot(builtin));
    }

    private IEnumerator Boot(bool builtin)
    {
        while (true)
        {
            string source = builtin ? "Builtin" : "Remote";
            Debug.Log($"[HotContent] Starting {source}", this);
            content = new HotContentService();

            var load = content.Load(builtin, SetState);
            startupLoad = load;
            Exception failure = null;
            while (true)
            {
                object waitFor;
                try
                {
                    if (!load.MoveNext())
                    {
                        SetState(HotUpdatePhase.Validating,
                            "校验 Lua 模块 " + content.PackageVersion);
                        ActivateContent();
                        break;
                    }

                    waitFor = load.Current;
                }
                catch (Exception exception)
                {
                    failure = exception;
                    break;
                }

                yield return waitFor;
            }

            DisposeStartupLoad();
            if (failure == null)
            {
                starting = false;
                string ready = $"{source} {ContentVersion}";
                SetState(HotUpdatePhase.Ready, ready);
                Debug.Log($"[HotContent] Ready {ready} | audio={FeedbackClip.name}");
                yield break;
            }

            DisposeRuntime();
            if (!builtin && failure is HotContentService.OriginUnavailableException)
            {
                Debug.LogWarning($"[HotContent] Remote unavailable; falling back to Builtin: {failure.Message}", this);
                builtin = true;
                continue;
            }

            Debug.LogException(failure, this);
            starting = false;
            SetState(HotUpdatePhase.Error, failure.Message);
            yield break;
        }
    }

    private void SetState(HotUpdatePhase phase, string message)
    {
        if (Phase == phase && StatusText == message)
            return;

        Phase = phase;
        StatusText = message;

        var handlers = StateChanged;
        if (handlers == null)
            return;

        foreach (Action handler in handlers.GetInvocationList())
        {
            try
            {
                handler();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }
    }

    private void ActivateContent()
    {
        env = new LuaEnv();
        env.AddLoader(LoadScriptBytes);

        object[] values = env.DoString(
            "return (require('" + HotReleaseDescriptor.LuaModule + "'))",
            "load_vending");

        if (values == null || values.Length != 1 ||
            !(values[0] is LuaFunction loadedFactory))
        {
            foreach (object value in values ?? Array.Empty<object>())
            {
                if (value is LuaBase reference)
                    reference.Dispose();
            }

            throw new InvalidOperationException("饮料机 Lua 必须返回工厂函数");
        }

        factory = loadedFactory;
        using (CreateFlow()) { }

        // 校验通过后才发布版本，Boot 随后提交 Ready。
        ContentVersion = content.PackageVersion;
    }

    private byte[] LoadScriptBytes(ref string moduleName)
    {
        if (moduleName != HotReleaseDescriptor.LuaModule)
            return null;

        moduleName = "vending.lua.txt";
        return content.ScriptBytes;
    }

    public VendingLuaFlow OpenVendingFlow()
    {
        if (!IsReady || activeFlow != null)
            throw new InvalidOperationException("Lua 未就绪或已有交互在运行");

        activeFlow = CreateFlow();
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
        Debug.Log($"[VendingLua] Flow opened | {ContentVersion}", this);
#endif
        return activeFlow;
    }

    public void CloseVendingFlow(VendingLuaFlow flow, bool callCancel)
    {
        if (flow == null || !ReferenceEquals(activeFlow, flow))
            return;

        activeFlow = null;
        try
        {
            if (callCancel)
                flow.Cancel();
        }
        finally
        {
            flow.Dispose();
#if AIDP_LUA_TEST_PROFILE && DEVELOPMENT_BUILD
            Debug.Log("[VendingLua] Flow released", this);
#endif
        }
    }

    private VendingLuaFlow CreateFlow()
    {
        LuaTable module = VendingLuaFlow.TakeTable(factory.Call());
        try
        {
            return new VendingLuaFlow(env, module);
        }
        catch
        {
            module.Dispose();
            throw;
        }
    }

    private void Update()
    {
        env?.Tick();
    }

    private void OnDestroy()
    {
        StopAllCoroutines();
        DisposeStartupLoad();
        DisposeRuntime();
    }

    private void DisposeStartupLoad()
    {
        var oldLoad = startupLoad;
        startupLoad = null;
        DisposeResource(oldLoad);
    }

    private void DisposeRuntime()
    {
        ContentVersion = null;

        var oldFlow = activeFlow;
        var oldFactory = factory;
        var oldEnv = env;
        var oldContent = content;

        activeFlow = null;
        factory = null;
        env = null;
        content = null;

        DisposeResource(oldFlow);
        DisposeResource(oldFactory);
        DisposeResource(oldEnv);
        DisposeResource(oldContent);
    }

    private void DisposeResource(IDisposable resource)
    {
        try
        {
            resource?.Dispose();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }
    }
}
