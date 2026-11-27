# 从当前代码与原计划拆出实现任务

2026-11-14 当前先执行 [Lua 与热更首周计划](LUA_HOT_UPDATE_WEEK1_PLAN_2026-11-14.md)，完整后续范围参考 [M2 后续计划](ROADMAP_AFTER_M2_2026-11-14.md)；本指南继续提供现有代码入口，原 PDF 保留。

核对日期：2026-10-28，代码基线 Git fca770f。本文是实施定位指南；[原计划 PDF](../output/pdf/AI_Desktop_Companion_Updated_Plan_2026-09-21.pdf)本轮不改。原 docs/PROJECT_PLAN.md 已被移除，不再作为当前实施入口。先读 [README](../README.md)、[架构](ARCHITECTURE.md)、[M0 移交](M0/M0_ARCHITECTURE_AND_HANDOFF_2026-09-30.md)、[M1 实现与验收](M1/M1_IMPLEMENTATION_AND_ACCEPTANCE_2026-10-05.md)、[M2 移交](M2/M2_IMPLEMENTATION_AND_HANDOFF_2026-10-27.md)和 [现有接口](API_EVENTS.md)。

## 校准阶段状态

| 范围 | 当前事实 | 下一阶段怎样处理 |
| --- | --- | --- |
| M0 身份与普通聊天 | SessionSnapshot/ChatTurn/FIFO、输入去重、旧请求取消与提交校验存在 | 复用入口；独立处理 E01–E04 与未完运行验收，不因 M1 通过宣称全部缺口关闭 |
| M0 数据 | 稳定 ID、schema v1、事务删除、旧孤儿隔离；用户确认原库迁移/登录成功 | 新迁移先备份和副本回归；禁止猜测孤儿归属 |
| M1 世界闭环 | WorldCoordinator/Scope、IResourceService 本地 Additive 后端、表现快照、入口/导航、内容绑定已实现；用户最终验收通过 | 不重复创建世界状态机；在现有边界上扩展 |
| M1 内存记录 | 20 次往返结构计数回基线；native/asset 高水位诊断清理后明显回落 | 保留已知 retention；性能任务另测趋势和清理耗时，不能直接每次退出强制 GC |
| M2 欢迎/角色/本地动作 | Experience、欢迎 Timeline、NavMesh/转身、POI、WorldActionQueue/Executor 和饮料机流程已有；用户确认 Windows Player 验收通过 | 复用现有实现；补产品输入/跳过、表情资源、外部命令身份/解析与新内容回归 |
| 资源框架/程序集 | 未接 YooAsset/UniTask/Cinemachine/HybridCLR，无自有 asmdef | 资源替换接 IResourceService；拆程序集先分析引用/GUID，不按计划文字推断已安装 |

## 按功能定位

所有下列脚本前缀为 Assets/Scripts；具体逐文件含义见 [SCRIPTS](SCRIPTS.md)。

| 工作 | 现有入口 | 必须考虑 |
| --- | --- | --- |
| 普通输入、网络和重试 | Character/UI/UIManager.cs、Character/Conversation/ConversationService.cs、Character/AI/AIChat/*、DataBase/Data/ChatMessage/* | TurnId、输入去重、结构化结果、终态一次、关系更新异常 |
| 情绪 E01 | AIChat、Character/AI/Prompt/Emotion/EmotionMemory.cs、DataBase/Data/Emotion/SQLiteEmotionStorage.cs、Test/EmotionBuildDebugTest.cs | 名称/ID 混用、历史归属歧义、登录前初始化、改名与级联副本回归 |
| 数据账户 | DataBase/AuthService.cs、DatabaseSchemaMigrator.cs、Data/UserData/UserRepository.cs、Data/Character/CharacterRepository.cs | 初始化门槛、稳定 ID、事务与隔离、兼容旧库 |
| 前台气泡与日志 | Presentation/DesktopContextManager.cs、Character/AI/AutoTalk/AIContextReactionManager.cs、BubbleUIManager.cs、InteractionEventService.cs、DataBase/AppLogService.cs | 普通队列与气泡不同；世界暂停后的锁释放；原文日志/事件/网络策略分别定义 |
| 世界状态/加载/退出 | Application/World/WorldCoordinator.cs、WorldScope.cs、Resource/*、Definition/* | 预检、Scope 校验、逻辑取消、原句柄、释放失败与恢复失败重试 |
| 世界表现/输入/窗口 | Application/World/Presentation/*、Platform/Windows/IWindowService.cs、Character/UI/Layout/* | 快照先捕获；唯一相机/监听器/输入所有者；窗口服务失败；Player/DPI验收 |
| 樱町内容/欢迎 | Art/Scenes/SakuramachiExperienceController.cs、SakuramachiWorldBindings.cs、Presentation/World/WelcomeSequenceController.cs、Character/World/*、Application/World/Actions/* | Explore 后启动 Intro，恢复镜头后开放动作；本地动作取消/超时、导航和转向分工、交互反馈及世界退出清理 |
| 樱花/天空/配置 | Art/Skybox/SkyboxRotator.cs、Assets/Dev/SakuraWeather、Assets/Config/ScenesVFX、Assets/Config/Worlds | 全局环境恢复、运行材质释放、配置 GUID、资源引用与清理边界 |
| 故障与压力回归 | Test/World/FaultInjectingResourceService.cs、WorldCoordinatorDebugHarness.cs、ResourceServiceDebugHarness.cs、WorldM1StressRunner.cs | 加载中退出、失败释放重试、恢复失败、反复往返、订阅与结构基线、内存口径 |

## M2 之后怎样拆任务（实施需单独授权）

1. 首周先按 Lua/最小热更计划：单条饮料机流程、一个内容包、Lua/JSON/短音效，启动检查及 A/B/内置 A 回退；不把动画或行为树作为前置。
2. 保留 M0 缺口与 M1/M2 验收事实；本周仅补触及的身份/取消/参数边界和隔离测试路径，旧情绪数据迁移不混入本周。
3. 首周后再做移动/转身、动作资源和产品交互；角色位移、旋转、动画继续由 C# 各自所有者管理。
4. 现有桌宠聊天、登录、数据库、平台与 UI 不迁 Lua；业务是否用 Lua 取决于无重装更新需求，不以运行时/静态划分。
5. 完整资源交付再扩展世界场景、签名/HTTPS 和发布工具；当前资源接口只有 Scene，首周通用内容接缝为新增项。
6. AI 高层意图复用对话入口与受控技能，验证身份、世界及版本；不执行 LLM 输出脚本。
7. 需要抢占、条件复评和恢复时才评估行为树；不为关键词增加状态或平行执行器。
8. 每次新增模块独立回归实际 Player、资源/事件寿命和失败恢复，不把首周原型称为生产完整框架。

## 每项任务的交付模板

- 触发、成功/失败/取消后的可见行为。
- 当前文件/方法/场景与配置证据；待新增接口明确标注。
- 逐文件修改、依赖方向、GUID/序列化影响。
- App/Session/World/View 状态归属；跨 yield 捕获、有效性校验与释放责任。
- 数据归属、迁移、备份、旧数据兼容。
- 每个中间步骤的失败补偿和重试语义。
- 可重复验收输入、故障注入、基线与测量口径；注明 Editor/Player、硬件与网络条件。
- 仅列代码无法确定且影响产品语义的用户决策。

## 可直接交给其他 LLM 的请求

> 请结合 README、原计划和 M0/M1/M2 移交制定下一阶段步骤。复用 M1 世界生命周期与 M2 欢迎、角色、POI、本地动作队列和饮料机流程；保留已有验收边界、M0 E01–E04 和 M1 内存记录。区分本地执行能力与尚未接入的 LLM 命令、产品 UI、表情资源。每项给出文件/方法、现有与新增接口、身份/寿命归属、取消/失败重试、数据兼容与运行验收。不改列车时序，不虚构验证。实施另行授权。

仅有文档时，方法和绑定是定位线索，仍需源码核对；不虚构签名或运行证据。可访问仓库时遵循 [AGENTS.md](../AGENTS.md)。
