# 首周第 2 步：饮料机 Lua A

2026-11-19。饮料机的下一步动作由 [Lua A](../Assets/HotContent/Lua/vending.lua.txt) 根据实际结果决定。C# 按允许的 POI、阶段和时长校验命令，继续执行导航、等待、反馈和取消。Scene 仍通过现有本地资源后端加载。Day 3 的 YooAsset 与远端版本交付另行验证。

- [SampleScene](../Assets/Scenes/SampleScene.unity) 的 WorldCoordinator 对象持有 LuaRuntimeService，并绑定 Lua A TextAsset。
- 协调器捕获进入时的会话和 WorldScope。加载完成后检查原会话，再沿 IWorldExperienceStarter 把上下文传到体验和 Runner。欢迎完成并恢复镜头后才开放动作。退出先解除 Runner 绑定，再停用队列。
- [Lua 验收构建菜单](../Assets/Scripts/Test/HotUpdate/Editor/LuaVendingTestBuild.cs) 生成 Windows x64 Development Player，编译时注入 AIDP_LUA_TEST_PROFILE。测试数据库在 exe 旁的 LuaTestData/iroha_ai.db，项目日志写入同目录的 run_log.txt。

## 验证记录

使用 Unity 随附的 Roslyn 和工程的编译参数验证了编辑器运行时代码、编辑器构建工具和 Windows Development 测试配置。使用项目的 Windows x64 xLua DLL（Lua 5.4）执行 Lua A，验证成功路径、Failure、Cancelled 和新实例状态隔离。Unity 命令行进程未生成构建日志，因此完整 Windows Player 的导航、音效、提示和世界退出待手动验收。

## 手动验收

> 本文记录第 2 步的本地 Lua A 和旧按键。当前版本从 YooAsset 活动内容包读取 Lua，动作中按 0 取消，按 4 坐长椅。接线和测试流程见 [动作接口](API_EVENTS.md) 与 [热更新异常验收](LUA_VENDING_DAY6.md)。

1. 使用不含真实 config.json、运行库或日志的项目副本。用 Unity 2021.3.21f1c1 打开，在 Build Settings 确认 Windows x86_64，并沿用第 1 步验证通过的构建后端。
2. 运行 Tools → Hot Update → Build Lua Vending Test，选择空目录。启动 LuaVendingTest.exe，确认 run_log.txt 中的 Database initialized 路径在 exe 旁的 LuaTestData，再登录测试账号。
3. 进入樱町，等待欢迎镜头结束和 Interactive。小键盘 1、2 分别完成红机、白机交互，各只播放一次音效和提示，并回到 Home。日志应依次出现 MoveToPOI、Wait、Feedback、Wait、MoveToPOI、Complete 和 End: Success。
4. 在去饮料机途中按 4，再测到机后 0.7 秒交互 Wait 中按 4。预期动作停止，记录 End: Cancelled，后续无新反馈或命令。停留期间取消时，已播出的反馈保留，取消后不再回 Home。
5. 交互中点返回，等待桌面恢复，再进入并重新完成一次交互。记录旧流程只结束一次、新流程从 #1 开始。可触发切角色或注销时，核对原会话的动作停止，旧结果不触发反馈或继续推进。
