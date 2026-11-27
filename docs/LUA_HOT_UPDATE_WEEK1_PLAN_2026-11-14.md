# Lua 与最小热更新首周实施计划

2026-11-14｜M2 基线 fca770f｜Windows x64 Development Player｜规划，尚未实施

## 1. 概念纠正与一周目标

C# 和 Lua 都能写运行时逻辑。C# 足以覆盖绝大多数 GameJam 和普通 Unity 游戏；热更新是新增的交付需求，不是把代码划分为“C# 静态、Lua 动态”的语言规则。

本周只让一个适合迭代的业务模块采用 Lua：饮料机交互的步骤和结果分支。导航、动画、窗口、登录、数据库、普通聊天、队列与取消仍用 C#。修改 C# 依然可以通过正常客户端升级发布，不要求所有以后可能修改的逻辑都迁到 Lua。

首周闭环：同一客户端安装包，先运行内置内容 A；从受控静态源站取得 B，重启后执行新的 Lua 失败分支，并使用新提示/音效；B 无效时可回退完整 A。Lua/xLua 负责执行，YooAsset 负责交付，不做两套平行热更系统。

采用启动时检查、重启后生效的首版，不在正在执行的 World 中更换代码。本周只验证一个固定 Windows x64 后端及 Development Player，不承诺覆盖 Mono/IL2CPP 双后端、手机或公开生产环境。

工作假设：每天约 5-6 个有效小时，7 天目标约 38 小时，另留约 4 小时余量。每天只有 1-2 小时时，不能承诺同一周完成相同范围。以实际开始日为 Day 1；兼容实验失败必须重估，不以 Editor 打印成功代替 Player 验收。

一周内不新增动画、不重做行为树、不搬整个站台到 AssetBundle、不迁移桌宠主链、不修改数据库 schema。保留 M0 已知缺口；仅补本条脚本链必需的身份、取消和参数边界。

所有新类、Lua 文件、资源地址及接口签名均为拟议设计。当前工程仍未安装 Lua/YooAsset；本文不等于已经实施或通过验收。

<!-- pagebreak -->

## 2. 哪些现有脚本需要改，哪些不迁 Lua

以下路径前缀为 Assets/Scripts。保留现有目录与 .meta GUID。

| 现有脚本/组 | 本周处理 |
| --- | --- |
| Application/World/Actions/VendingInteractionRunner.cs | 唯一迁出业务流程的脚本：把步骤队列、阶段选择和失败分支交给 Lua；C# 类保留为宿主，继续提供 TryStart、Cancel、IsRunning，保留 Inspector 引用与 GUID |
| Application/World/Actions/VendingFeedback.cs | 继续用 C#；增加受控反馈绑定入口，使用活动版本的音效和提示。下载资源后必须实际赋给播放/显示组件 |
| Application/World/Actions/WorldActionQueue.cs | 继续用 C#；只补 Lua 输入所需的有限数值等检查，不重写 FIFO、终态与取消 |
| Application/World/WorldCoordinator.cs、Application/World/Presentation/WorldEntryButton.cs | 更新未就绪时阻止进入世界；UI 和协调器都守门，桌面登录/聊天不因更新失败被无条件封锁 |
| Application/World/Presentation 下的 IWorldExperienceStarter.cs、WorldRuntimeBindings.cs | 在现有体验启动接缝传入拟议 WorldExperienceContext，而非让内容脚本全场景 Find |
| Art/Scenes/SakuramachiWorldBindings.cs、SakuramachiExperienceController.cs | 转发/接收上下文，给 Runner 绑定运行时、内容版本及身份校验；保持 Intro/Interactive 门槛与退出清理 |
| DataBase/DatabaseManager.cs、AppInitializer.cs | 仅加/转发 Development-only 隔离测试库路径，明确显示实际路径；保留默认初始化/迁移和生产路径，不迁 Lua |
| Test/World/WorldActionDebugInput.cs | 保持 TryStart/Cancel 调用；开发测试可加一次失败注入，明确标为故障测试，不能录成真实导航错误 |

原 Runner 的步骤生产不能和 Lua 同时工作。对照旧 C# 实现使用 Git 基线/旧 Player；回退 A 也运行 Lua A，不能偷偷切回 C# 然后宣称 Lua 版本回退成功。

继续随客户端提供：CharacterNavigator、CharacterLookController、CharacterAnimationController、WorldActionExecutor/Contracts、WorldScope、WorldPresentationController、LocalSceneResourceService；本周不做移动优化。

桌宠部分全部保留 C#：ConversationService、AIChat、SessionSnapshot/GlobalSession、前台感知与主动气泡、UI/登录/管理、Repository/数据库迁移、IWindowService/Native、AppLogService。它们同样是运行时代码；本周没有充分理由整体重写。

<!-- pagebreak -->

## 3. 最小新增接缝和 Lua 契约

拟议 C# 文件放在 Assets/Scripts/Application/HotUpdate。先做窄接口，不引入完整通用脚本框架或全仓 asmdef 重构。

| 拟议新增文件 | 单一职责 |
| --- | --- |
| HotUpdateBootstrap.cs | 桌面壳寿命的初始化与更新状态机，组合服务；不成为 World/数据库所有者 |
| HotContentService.cs | 唯一 YooAsset 适配：包版本、下载、资源句柄、活动发布描述与脚本字节缓存；不另写完整下载器 |
| LuaRuntimeService.cs | 应用级 LuaEnv、受控 Loader、模块创建、调用和释放、Tick；不读取即时 GlobalSession 决定旧任务目标 |
| HotUpdateContracts.cs | ReleaseDescriptor、WorldExperienceContext、Lua 命令/结果 DTO；仅稳定 ID、标量与受控引用 |
| HotUpdateStatusView.cs | 显示检查/下载/失败/活动版本，提供重试与继续内置 A；不持有资源释放权 |

Lua 第一版仅一个业务模块：拟议 Assets/HotContent/Lua/vending.lua.txt。模块提供 Start(context)、OnResult(result)、Cancel()，用 table/局部函数保存阶段；本周不用通用行为树或跨语言协程调度器。

Lua 返回受控命令描述：MoveToPOI、Wait、Feedback、Complete。前两类映射到已有队列；Feedback/Complete 是宿主控制消息，不是现有 WorldActionKind 新枚举。宿主检查 POI、有限时长、当前阶段和总步骤预算，构造 RequestId；Lua 不接收任意 Unity 对象路径。

动作三态由 C# 实际结果产生：Failure 可按脚本规则尝试一次备用点；Cancelled 立即结束；会话/世界失效由宿主强制取消，不让 Lua 把退出当失败重试。每次启动、反馈和推进都检查捕获的 SessionSnapshot、WorldScope、活动内容版本与请求归属。

WorldCoordinator 创建拟议 WorldExperienceContext，沿现有 RuntimeBindings → ContentBindings → Experience 传到 Runner。当前接口只有 Func<bool>，新增 DTO/参数必须明确实施，不能把它写成现存 API。

Ready 状态改变时通过拟议 ReadinessChanged 通知入口按钮刷新；协调器仍需独立检查，不能只有 UI 禁用。

Runner 在退出时先令 running=false，再取消自己拥有的队列流程、解绑事件、调用受保护的 Lua Cancel 并释放模块引用。Lua 异常不能跳过 C# finally 清理；不靠 Lua GC 释放 C# 订阅。普通聊天仍使用原 ConversationService。

<!-- pagebreak -->

## 4. 资源热更与随包边界

本周一个名为 HotContent 的候选 Package，只收小型脚本/配置/音效。具体 SDK API 以 Day 3 锁定的 tag 为准，不复制不同主版本教程代码。

| 内容 | 首发包 A | 服务器 B | 本周边界 |
| --- | --- | --- | --- |
| vending.lua.txt | 内置 Lua A | 更新 Lua B | B 必须有真实分支变化，不只改常量 |
| vending.json | 内置 A 配置 | B 提示/参数配置 | 包含 POI ID、停留、提示及资源地址，先校验再使用 |
| 一个短反馈音效 | 内置测试音 A | 更新音 B | 使用自制或授权清楚的小音效；不新增抓取动画 |
| 资源版本/清单/发布描述 | 内置完整 A | 完整可用 B，保留 A | 含 clientBuild 要求、luaApiVersion、入口和摘要；活动与候选版本分开 |
| C# 程序、xLua/YooAsset 运行库、Lua Native/生成绑定 | 随客户端 | 不更新 | 新增未编译能力需发新客户端 |
| SampleScene、3DScene、模型/Avatar、既有动画、列车/Timeline/VFX/材质、原生窗口与 SQLite 插件 | 按当前方式随包 | 本周不迁 | LocalSceneResourceService 保持本地 Additive 加载 |
| DefaultCharacterPrompt.json、config.example.json | 随客户端 | 本周不热更 | 保留默认 Prompt 初始化校验；不直接覆盖已入库角色 |
| 数据库、用户设置、run_log.txt、真实 config.json | 继续本机管理 | 不作为热更包 | 不上传、不覆盖，不把数据保存误称热更新 |

第一版 Lua/JSON/音效源文件可放 Assets/HotContent/Lua、Config、Audio，逻辑地址统一为 hot/vending、hot/vending_config、hot/feedback。地址是拟议标识，不等于当前仓库已有资源。

构建 A 的内置基础内容，随客户端分发，B 为同一 Package 的后续版本。由 YooAsset 的内置/缓存机制管理，不再用另一套 Resources/StreamingAssets 手抄脚本更新器。检查构建报告，防止同一资源既被场景直接引用又重复入热更包；既有场景声音可保留为独立兜底，不把整组旧音频重复搬进包。


构建前排除真实 config.json、用户数据库和个人日志，保留示例配置与默认 Prompt；不改真实密钥文件。首周不依赖联网 LLM，缺模型配置不能被当作热更成功或失败的证据。

桌宠 Prompt/搜索策略、站台场景、动画资源、Prefab 和复杂 UI 可以以后按需求扩展，本周不迁移。替换 DefaultCharacterPrompt 文件也不会自动覆盖已入库的角色 Prompt，不能把那当现成热更通路。


<!-- pagebreak -->

## 5. 七天实施与每日交付

每天先保留可运行构建；Day 1-7 是实施顺序，不是已完成记录。按约 38 小时安排，另留约 4 小时余量。

| 天 | 任务与工时 | 当天必须拿到的证据 |
| --- | --- | --- |
| Day 1 | 5 小时：锁 xLua 候选与实际后端，验证 Native/绑定；建立最小 Lua 模块与 Player 冒烟 | Player 调 Lua 并返回值；记录精确版本/后端。失败先重估，不继续叠加插件 |
| Day 2 | 6 小时：Runner 改宿主，Lua A 实现原步骤；接 WorldExperienceContext、取消及隔离测试路径 | Lua A 完成一次交互、取消后不继续；原 C# 步骤生产已经停止 |
| Day 3 | 6 小时：接 YooAsset，一个 HotContent 包；构建并内置 A，Loader 从字节缓存读取 | 断网使用内置 Lua/配置/音效 A；不是只在 Editor 模拟加载 |
| Day 4 | 5 小时：受控静态源站、检查版本、下载候选、加载与 Ready 守门 | 同一测试客户端取得远端包；状态/活动版本显示正确；获取失败可选内置 A |
| Day 5 | 5 小时：发布 B 的真实 Lua 分支、配置和音效；保留 A 的不可变产物 | A/B 行为与声音不同；资源和脚本都来自活动版本 |
| Day 6 | 6 小时：失败注入、取消/身份失效、回退 A、错误候选与资源释放 | 完成故障矩阵；旧结果不会进入新模块；已释放资源不再使用 |
| Day 7 | 5 小时：冻结最终测试包，重走 A→B→A，记录包体摘要、演示及文档 | 无重装的完整录像、验收表、版本说明和未完成项 |

需要真实 Player 测试时使用独立数据目录或脱敏库副本、独立测试输出目录。当前 DatabaseManager.DbPath 写死 persistentDataPath/iroha_ai.db，没有现成覆盖入口；因此 Day 2 需加 Development-only 测试路径注入并明确显示实际路径，默认生产路径不变，不修改 schema。不拿原库或原 run_log 做试验。

Day 1 的兼容场景不挂 AppInitializer，先验证 Lua，避免无意打开实际库。最终 SampleScene 集成测试必须使用隔离路径；调试路径不能由远端 Lua 控制。该测试接缝是额外的小改，不代表要把数据库迁为 Lua。

若超预算，按顺序砍掉花哨更新 UI、自动重试策略、缓存 B 的离线恢复等附加项；不能砍掉同包 A/B 更新、内置 A 兜底、明确失败、取消和真实 Player 验收后还称完成本周目标。

<!-- pagebreak -->

## 6. A/B 演示与版本激活规则

Lua A：移动到用户选择的设备 → Wait 占位交互 → 成功反馈 → 停留 → 返回 Home。沿用当前能力，不以新增动画作为前置。

Lua B：第一次移动返回 Failure 时，检查备用设备条件并最多尝试一次备用 POI；成功后执行反馈和返回；Cancelled 立即结束。主目标和备用目标可在 A/B 配置中保持相同，仅 B 模块新增失败处理分支，证明不是只改 JSON 开关。

使用 Development-only 的一次失败注入触发分支，并在 UI/录像中标注“故障注入”。另做一次真实成功移动，不能用模拟事件替代全部实际导航验收。备用行为只能使用已允许的红/白设备和现有 C# 原语，不增加任意对象路径或脚本执行入口。

启动状态建议：BuiltinAvailable → Checking → Downloading → Validating → Preloading → Ready；失败进入 Error，可重试或使用 Builtin A。候选包就绪不等于活动包已经切换。

先异步取得全部候选脚本/配置/音效，再建立受控字节缓存；同步 AddLoader/require 不临时等待 HTTP。创建模块、检查 Start/OnResult/Cancel 契约与版本，成功后才提交 ActiveRelease 并允许进入世界。

首周只在应用启动、没有 World 时激活内容；本次进程进入 Ready 后固定版本到退出。发布 B 后重启可生效，这仍是无需重装的内容热更新。以后再扩展桌面安全点更新，不承诺当前进程执行到一半换代码。

首周回退保证是完整的内置 A：候选下载/校验/初始化失败可继续 A，服务端回到 A 后重启也恢复 A。任意历史版本回退、缓存 B 离线继续和复杂最近可用版本选择后置；离线验收必须至少证明 A 可用。

运行中 Lua 异常先终止本次交互，释放并提示；不在活跃 World 中立刻混换 A/B。返回并重启后选择 A。错误候选用独立版本 C_bad 发布，不能覆写已经发布的 B 目录。

发布记录至少包含 packageVersion/contentVersion、clientBuild 要求、luaApiVersion、模块/配置摘要。API 不兼容时拒绝候选；本周只验证受控本机/局域静态源站及完整性，公网 HTTPS、签名和生产发布另行完成。摘要不是来源认证，不宣称得到完整安全沙箱。

<!-- pagebreak -->

## 7. 必须验证的取消、隔离和失败

| 场景 | 预期结果 |
| --- | --- |
| 首次无网但有内置 A | 桌面与 A 交互可用，显示 Active A，不伪造下载成功 |
| B 下载中断/404 | 有错误与重试/继续 A，不进入半更新 World |
| C_bad 脚本语法错、缺接口、API 版本不匹配或资源缺失 | 不激活，使用完整 A；不能出现 Lua A + 配置 B + 音效 C |
| 用户在移动/等待时取消 | C# 先关闭推进再取消动作，Lua 不提交下一步或备用点 |
| 切角色、注销或退出世界 | 捕获的身份/World 失效，旧回调被拒绝，反馈不落到新上下文 |
| World 反复进入/退出 | 模块、回调和句柄释放，订阅不逐轮增加；测试数据独立 |
| 更新后回退 A | 使用相同客户端恢复 A 的脚本、配置与音效，不只把版本标签改成 A |

每个请求由 C# 生成并记录 RequestId，宿主只接收属于当前阶段的完成事件。总步骤与超时有限，反馈前再次检查身份/World/版本。不得让 Lua 直接操作 GlobalSession、真实数据库、窗口服务或根 Transform。

Lua 模块只在开始、动作结果和取消时调用，不要求每帧跨语言更新。应用级 LuaEnv 按官方 API Tick；模块 LuaTable/LuaFunction 和 C# 事件订阅要显式释放。Lua Cancel 抛异常也必须执行宿主清理。[S1]

保持现有退出顺序：Experience 先取消 Runner/Queue，再停欢迎与角色、清 POI，然后沿 M1 释放场景并恢复桌面。声音/配置资源由活动内容版本持有；World 释放其租约后再清引用，应用退出再释放底层内容句柄和 LuaEnv。

不要用强制 GC、每次重建所有 Manager 或全仓改 DontDestroyOnLoad 掩盖问题。本周不改变列车时间、材质/VFX、桌面聊天与原日志格式。

<!-- pagebreak -->

## 8. 完成标准、后续排序与事实入口

本周完成须同时满足：
- 固定 Windows x64 测试 Player 使用 Lua 驱动饮料机流程，宿主/队列仍为 C#。
- 同一个最终客户端从 A 更新到 B，Lua 真实分支及一个反馈资源发生变化；不是改本地工程后重新构建。
- 不修改 C#、不重新安装，通过重启执行内容更新；记录更新前后可执行文件、所选后端的程序集或 GameAssembly/metadata、原生插件摘要均未变化。
- C_bad 被拒绝、无网可用内置 A、B 可回退 A；身份失效/取消不会推进旧流程。
- 数据库与日志使用隔离测试目录；没有把真实密钥和运行数据放入内容包。
- 保存版本、构建后端、测试矩阵与限制；不能只有一张“Hello Lua”截图或 Editor 模拟加载。

后续顺序修订为：首周 Lua + 最小联合热更 → 移动/动画质量 → 交互内容丰富 → 完整资源交付与发布加固 → AI 高层意图 → 有必要时行为树。首周是旧 R3/R4 的最小切片，不等于旧 R4 全部生产功能完成；原长期工时不能直接当作本周工时相加。

本周学习重点：Lua table、局部作用域、闭包、模块、错误处理，及 C#/Lua 引用和事件寿命。后续有真实需要再加 Lua 协程、通用技能系统、行为树或更多桌宠策略，不为覆盖关键词扩大首周范围。

已有事实入口：[总路线](ROADMAP_AFTER_M2_2026-11-14.md)、[接口](API_EVENTS.md)、[M2 移交](M2/M2_IMPLEMENTATION_AND_HANDOFF_2026-10-27.md)、[Runner](../Assets/Scripts/Application/World/Actions/VendingInteractionRunner.cs)、[反馈](../Assets/Scripts/Application/World/Actions/VendingFeedback.cs)、[世界启动](../Assets/Scripts/Application/World/WorldCoordinator.cs)、[体验接口](../Assets/Scripts/Application/World/Presentation/IWorldExperienceStarter.cs)、[数据库路径](../Assets/Scripts/DataBase/DatabaseManager.cs)。

官方参考于 2026-11-14 核对：
- S1 [xLua API](https://github.com/Tencent/xLua/blob/master/Assets/XLua/Doc/XLua_API.md)、[FAQ](https://github.com/Tencent/xLua/blob/master/Assets/XLua/Doc/faq.md)：Loader、绑定/裁剪和环境释放。Lua 文件加载与运行不等于已有 C# 方法的 hotfix 注入。
- S2 [YooAsset 资源更新](https://www.yooasset.com/docs/guide-runtime/ResourceUpdate)、[文件系统](https://www.yooasset.com/docs/guide-runtime/FileSystem)：由所选版本 SDK 完成下载/内置/缓存；回退策略仍需应用实现。

本文只更新实施计划与范围，没有安装插件、重写 C# 或创建真实 Lua/资源包。实施时保留序列化 GUID，逐个接入并记录 Player 证据；计划中的新类型和资源地址不能写成现有能力。
