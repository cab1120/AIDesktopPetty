using System;
using XLua;

public sealed class VendingLuaFlow : IDisposable
{
    public sealed class Command
    {
        public string Kind;
        public string PoiId;
        public string Purpose;
        public double Seconds;
        public string Status;
    }

    private readonly LuaEnv env;
    private readonly LuaTable module;

    internal VendingLuaFlow(LuaEnv env, LuaTable module)
    {
        this.env = env;
        this.module = module;

        if (module.Get<int>("apiVersion") != HotReleaseDescriptor.LuaApiVersion)
            throw new InvalidOperationException("饮料机 Lua API 版本不匹配");

        CheckFunction("Start");
        CheckFunction("OnResult");
        CheckFunction("Cancel");
    }

    public Command Start(
        string vendingId, string homeId, VendingContentConfig config, string fallbackId)
    {
        using (LuaTable input = env.NewTable())
        {
            input.Set("vendingId", vendingId);
            input.Set("fallbackId", fallbackId);
            input.Set("homeId", homeId);
            input.Set("interactSeconds", config.interactSeconds);
            input.Set("staySeconds", config.staySeconds);
            return CallForCommand("Start", input);
        }
    }

    public Command OnResult(WorldActionStatus status)
    {
        using (LuaTable input = env.NewTable())
        {
            input.Set("status", status.ToString());
            return CallForCommand("OnResult", input);
        }
    }

    internal void Cancel()
    {
        using (LuaFunction function = GetFunction("Cancel"))
            ReleaseValues(function.Call());
    }

    private Command CallForCommand(string name, LuaTable input)
    {
        using (LuaFunction function = GetFunction(name))
        using (LuaTable table = TakeTable(function.Call(input)))
        {
            var command = new Command { Kind = table.Get<string>("kind") };

            switch (command.Kind)
            {
                case "MoveToPOI":
                    command.PoiId = table.Get<string>("poiId");
                    break;
                case "Wait":
                    command.Purpose = table.Get<string>("purpose");
                    command.Seconds = table.Get<double>("seconds");
                    break;
                case "Feedback":
                    break;
                case "Complete":
                    command.Status = table.Get<string>("status");
                    break;
                default:
                    throw new InvalidOperationException(
                        "未知的 Lua 命令：" + command.Kind);
            }

            return command;
        }
    }

    private void CheckFunction(string name)
    {
        using (GetFunction(name)) { }
    }

    private LuaFunction GetFunction(string name)
    {
        return module.Get<LuaFunction>(name)
            ?? throw new InvalidOperationException("Lua 缺少函数 " + name);
    }

    internal static LuaTable TakeTable(object[] values)
    {
        if (values != null && values.Length == 1 && values[0] is LuaTable table)
            return table;

        ReleaseValues(values);
        throw new InvalidOperationException("Lua 必须返回一张 table");
    }

    private static void ReleaseValues(object[] values)
    {
        if (values == null)
            return;

        foreach (object value in values)
        {
            if (value is LuaBase reference)
                reference.Dispose();
        }
    }

    public void Dispose()
    {
        module.Dispose();
    }
}