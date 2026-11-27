using System;
using System.Collections;
using UnityEngine;
using XLua;

public sealed class LuaRuntimeService : MonoBehaviour
{
    private const string ModuleName = "aidp.vending";

    private HotContentService content;
    private LuaEnv env;
    private LuaFunction factory;
    private VendingLuaFlow activeFlow;

    public string ContentVersion { get; private set; }
    public bool IsReady => isActiveAndEnabled && ContentVersion != null;

    public VendingContentConfig Config => content?.Config;
    public AudioClip FeedbackClip => content?.FeedbackClip;

    private IEnumerator Start()
    {
        content = new HotContentService();

        using (var loader = content.LoadBuiltin())
        {
            while (true)
            {
                object waitFor;
                try
                {
                    if (!loader.MoveNext())
                    {
                        ActivateBuiltin();
                        break;
                    }

                    waitFor = loader.Current;
                }
                catch (Exception exception)
                {
                    Debug.LogError("[HotContent] 内置 A 启动失败：" +
                        exception.Message, this);
                    Debug.LogException(exception, this);
                    DisposeRuntime();
                    yield break;
                }

                yield return waitFor;
            }
        }
    }

    private void ActivateBuiltin()
    {
        env = new LuaEnv();
        env.AddLoader(LoadScriptBytes);

        // 括号把表达式限制为第一个返回值。
        // Lua 5.4 的 require 还可能返回 loader 信息。
        object[] values = env.DoString(
            "return (require('" + ModuleName + "'))", "load_vending");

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

        // 先验证一份模块的 apiVersion 和 Start / OnResult / Cancel。
        using (CreateFlow()) { }

        ContentVersion = content.PackageVersion;
        Debug.Log($"[HotContent] Ready Builtin {HotContentService.PackageName}" +
            $" {ContentVersion} | audio={FeedbackClip.name}", this);
    }

    private byte[] LoadScriptBytes(ref string moduleName)
    {
        if (moduleName != ModuleName)
            return null;

        moduleName = "vending.lua.txt";
        return content.ScriptBytes;
    }

    public VendingLuaFlow OpenVendingFlow()
    {
        if (!IsReady || activeFlow != null)
            throw new InvalidOperationException("Lua 未就绪或已有交互在运行");

        activeFlow = CreateFlow();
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
        DisposeRuntime();
    }

    private void DisposeRuntime()
    {
        ContentVersion = null;

        try
        {
            CloseVendingFlow(activeFlow, false);
            factory?.Dispose();
            factory = null;
            env?.Dispose();
            env = null;
        }
        finally
        {
            content?.Dispose();
            content = null;
        }
    }
}