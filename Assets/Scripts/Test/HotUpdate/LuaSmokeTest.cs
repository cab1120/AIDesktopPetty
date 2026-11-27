using System;
using UnityEngine;
using XLua;

public sealed class LuaSmokeTest : MonoBehaviour
{
    [SerializeField] private TextAsset script;

    private string status = "Waiting...";
    private bool passed;

    private void Start()
    {
        try
        {
            if (script == null)
            {
                throw new InvalidOperationException(
                    "没有绑定 smoke.lua.txt");
            }

            string runtimeVersion;
            string jitVersion;
            string message;
            double sum;

            // 本例执行一次后立即释放环境。
            using (var env = new LuaEnv())
            {
                object[] exports = env.DoString(
                    script.text,
                    "smoke.lua.txt");

                if (exports == null || exports.Length != 1)
                {
                    throw new InvalidOperationException(
                        "Lua 文件必须返回一个模块 table");
                }

                using (var module = exports[0] as LuaTable)
                {
                    if (module == null)
                    {
                        throw new InvalidOperationException(
                            "Lua 返回值不是 table");
                    }

                    int apiVersion =
                        module.Get<int>("apiVersion");

                    if (apiVersion != 1)
                    {
                        throw new InvalidOperationException(
                            "不支持的模块 API 版本：" + apiVersion);
                    }

                    runtimeVersion =
                        module.Get<string>("runtimeVersion");

                    jitVersion =
                        module.Get<string>("jitVersion");

                    using (var run =
                        module.Get<LuaFunction>("Run"))
                    {
                        if (run == null)
                        {
                            throw new InvalidOperationException(
                                "Lua 模块缺少 Run 函数");
                        }

                        object[] results = run.Call(2, 3);

                        if (results == null ||
                            results.Length != 2)
                        {
                            throw new InvalidOperationException(
                                "Run 必须返回计算结果和说明文字");
                        }

                        sum = Convert.ToDouble(results[0]);
                        message = results[1] as string;

                        if (sum != 5d ||
                            message != "Lua call succeeded")
                        {
                            throw new InvalidOperationException(
                                "Lua 返回结果不符合预期");
                        }
                    }
                }
            }

            // 走到这里，函数、模块和环境均已完成释放。
            passed = true;

            status =
                $"PASS | Backend={GetBackendName()}\n" +
                $"VM={runtimeVersion} | JIT={jitVersion}\n" +
                $"Result={sum} | {message}\n" +
                $"Unity={Application.unityVersion} | " +
                $"64-bit process={Environment.Is64BitProcess}";

            Debug.Log("[LuaSmoke] " + status);
        }
        catch (Exception exception)
        {
            passed = false;
            status = "FAIL | " + exception.Message;

            Debug.LogError("[LuaSmoke] " + status);
            Debug.LogException(exception);
        }
    }

    private void OnGUI()
    {
        GUI.color = passed ? Color.green : Color.white;

        GUILayout.BeginArea(
            new Rect(20f, 20f, 1000f, 180f),
            GUI.skin.box);

        GUILayout.Label("xLua Smoke Test");
        GUILayout.Label(status);

        GUILayout.EndArea();

        GUI.color = Color.white;
    }

    private static string GetBackendName()
    {
#if UNITY_EDITOR
        return "Editor";
#elif ENABLE_IL2CPP
        return "IL2CPP";
#elif ENABLE_MONO
        return "Mono";
#else
        return "Unknown";
#endif
    }
}