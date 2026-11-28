# 首周第 6 步：饮料机热更新异常验收

启动时，候选包的 Lua、JSON 和音效全部通过加载及校验才会进入 Ready。启动失败时先结束候选加载并清理候选。读取远端发布描述遇到连接失败或 HTTP 5xx 时，自动尝试内置 A 一次。候选下载、兼容性或校验失败进入 Error，仍可手动重试或使用内置 A。进入世界后，单次 Lua 异常会终止这次交互，复用站台提示框显示“饮料机交互失败，请重试”，仍可按小键盘 1 或 2 发起新交互。当前进程继续使用原活动版本。

取消时，Runner 先解绑动作结果，再取消自己持有的请求并释放 Lua 模块。会话变化后，旧世界上下文失效，需要退出再进入世界才能开始新交互。动作结果与反馈继续校验 RequestId、会话、世界和版本。退出世界时保留应用持有的活动包和音效，候选失败或关闭应用时释放对应的内容句柄。

## 准备

1. 用隔离的 Windows x64 工程和测试数据，执行 `Tools → Hot Update → Build Lua Vending Test` 构建一次。记录这个 exe，后续用同一份程序切换本机测试源。
2. 在 Unity 执行 `Tools → Hot Update → Build Day 6 Fault Fixtures`，选空目录。菜单复用 B001 的构建与暂存逻辑，产出 `C_bad/Server`、`C_runtime/Server`、`Bundle404/Server`、`Incompatible/Server`。保留第五步正常 B001 的 Server 用于对照。也可以在 Windows x64 的 Unity 批处理使用 `-executeMethod LuaVendingFaultBuild.BuildFromCommandLine -luaVendingFaultRoot <空目录>`。
3. 使用第四步同一个本机地址。每轮只在 `127.0.0.1:8765` 托管一个测试目录，并重新启动 Player。可用 `py -m http.server 8765 --bind 127.0.0.1 --directory <本轮 Server 目录>`。断网用停止这个本机源站来模拟。先测 Bundle404 或使用一份从未加载过 C_bad 的测试目录，避免本地缓存命中测试所缺的 Bundle。

## 验收矩阵

| 场景 | 操作 | 通过条件 |
| --- | --- | --- |
| 远端不可达 | 停本机源站，启动 Player，等待自动切换到内置 A | 日志先显示源站不可达和回退，再显示 Ready Builtin A001，之后才能进 3D。正常交互的反馈来自 A。若 A 自身加载失败，保持 Error 并记录内置加载错误 |
| Bundle 404 | 托管 Bundle404，本目录有合法清单但没有 Bundle | 服务端日志有 Bundle 404，候选未 Ready。候选包已销毁，然后可重试或使用内置 A |
| Lua API 不兼容 | 托管 Incompatible | 读发布描述时报不兼容，进入 Error。选择 A 后只显示 A 的内容 |
| 候选 Lua 语法错 | 托管 C_bad | 下载和摘要验证通过，Lua 校验失败。未出现 Ready Remote C_bad，选择 A 后可正常交互 |
| Lua 运行异常 | 托管 C_runtime，进入世界，按小键盘 1 | Ready Remote C_runtime。首个动作结果进入 Lua 后，OnResult 和清理时的 Cancel 故意抛错。提示“饮料机交互失败，请重试”，Lua 实例释放。再按 1/2 可完成一次正常交互 |
| 手动取消 | 正常 B，角色移动或等待时按 4 | 终态 Cancelled，旧动作停止，旧流程没有新增音效、提示或备用移动。再次按 1/2 可开始 |
| 会话失效 | 正常 B，角色移动中按 F8，然后退出并重新进入 | F8 仅在隔离测试版有用，触发真实 SessionVersion 失效事件，不改用户、角色或库。旧交互结束，旧回调没有反馈。新世界接收新请求 |
| 世界退出和资源寿命 | 正常 B，角色移动或等待时退出世界，重新进入并重复三轮 | 每个 `Flow opened` 对应一次 `Flow released`。退出后队列无旧动作，再次进入可响起 B 音效。退出应用时释放内容包 |

C_bad 和 C_runtime 是独立测试版本。测试构建短暂将收集器指向临时 Lua 文本，结束后恢复收集器并清除临时资源。B001 和内置 A001 可继续用于正常验收。

## 本轮执行记录

2026-11-28，Unity 自带的 Roslyn 静态编译通过，覆盖编辑器运行时、Development 测试配置和编辑器工具。使用项目自带 xLua 原生库验证了 C_bad 的语法错误、C_runtime 的一次性运行/清理异常及下一次正常流程。独立队列回归使用生产队列源码和受控执行器，覆盖指定请求取消、队列顺序、清理抛错、超时、上下文失效和后续正常请求。

内置 A001 的文件与 Git 基线一致，B001 的 Lua、配置、音效和收集器与第 5 步快照一致。隔离工程的 Unity 批处理在执行构建方法前退出，退出码 110，未输出构建日志。桌面自动化连接超时。故障包构建、Windows Player 内的故障矩阵及实际场景的资源释放需按上表实测。
