# M2 角色导航、欢迎演出与世界交互移交

核对日期：2026-10-28，文件名保留首次整理日期。本阶段按用户指定范围 fbe7f08a62e1e887c96a8e33c821806172af89ee 之后的提交划分，当前代码基线 fca770f。开始本次文档更新时工作区干净。本次核对源码、场景、动画与配置，没有运行 Unity、构建 Player 或读取实际运行数据库和日志。

## 阶段状态与提交范围

M2 已接入欢迎演出、NavMesh 角色移动与转向、POI 注册、本地白名单动作队列，以及饮料机交互和返回流程。源码和 3DScene 绑定可确认这些实现；**用户已确认 M2 在 Windows Player 验收通过**。结论来自本轮用户反馈；本次未独立重跑，也未另收到逐项矩阵、硬件信息或 M2 压力采样，不能把 M1 历史数据改写为 M2 新测试结果。

| 提交 | 内容与边界 |
| --- | --- |
| c102266 | 包含上一轮 M1 文档更新与日志变化；属于用户划定的阶段区间，不全部算作新增 M2 功能 |
| c4c377c | 站台逻辑及 M2-02 前的准备 |
| 943fd77 | 世界角色导航/动画入口、场景及 NavMesh 设置 |
| 2bb8347 | 世界体验接缝、POI、动作队列、欢迎 Timeline 与饮料机流程 |
| 28b76c0 | 转身动画、Animator 参数和朝向控制调整 |
| fca770f | 饮料机交互成功后停留时间及步骤调试日志 |

M0 的身份/数据规则与 E01–E04 继续见 [架构](../ARCHITECTURE.md)。M1 的 20 次往返基线及可回收内存高水位记录保留在 [M1 报告](../M1/M1_IMPLEMENTATION_AND_ACCEPTANCE_2026-10-05.md)。原计划 PDF 本轮不改。

## 世界寿命与体验阶段

WorldCoordinator 的四态仍是 Desktop / Entering / Explore / Exiting。M2 在 Explore 提交、表现控制权交接完成后，经 WorldRuntimeBindings.TryBeginExperience → IWorldExperienceStarter → SakuramachiWorldBindings → SakuramachiExperienceController 启动体验。StateChanged 监听可能同步请求退出，因此启动体验前会再次检查原 Scope；启动失败会 RequestExit。

SakuramachiExperienceController 另有 Inactive / Intro / Interactive / Stopping。**Explore 不等于可以立即接收角色命令**：Intro 完成或跳过并恢复镜头后，才激活 ActionQueue。欢迎被外部中断时不开放动作入口，当前仅记录错误，尚无完整错误恢复 UI。

```mermaid
flowchart TD
    A[WorldCoordinator 提交 Explore] --> B[捕获本次 Scope 的有效性检查]
    B --> C[Experience 初始化角色和 POI]
    C --> D[Intro 欢迎 Timeline]
    D -->|完成或跳过并恢复镜头| E[Interactive 激活动作队列]
    E --> F[MoveToPOI / LookAt / Wait / Speak / PlayEmote]
    F --> G[Executor + CharacterFacade]
    G --> H[导航 转向 动画 交互反馈]
    E -->|世界退出| I[Stopping 取消流程和队列]
    I --> J[终止欢迎 停用角色 清空 POI]
```

当前传入的 validator 检查捕获的 WorldScope、Explore 和 ExitRequested，**不包含 SessionSnapshot 或 SessionVersion 检查**。这是世界有效性边界；未来接入带用户身份的 AI Action 时必须增加会话检查，不能把现有世界 validator 描述成完整身份校验。

退出经内容绑定 StopExperience：先标 Stopping，取消 VendingRunner，再停用队列、解绑欢迎 Finished、Abort 欢迎、停用角色、清空 Registry。随后沿 M1 的内容停用、Active Scene 恢复、场景释放和桌面恢复路径清理。

## 欢迎、导航与朝向

WelcomeSequenceController 保存世界 Camera 的位置、旋转和 FOV；Timeline 驱动独立 WelcomeCameraPose，LateUpdate 再同步真实相机。自然结束、主动跳过、外部中断分别返回 Completed / Skipped / Interrupted；世界退出 Abort 直接恢复，不发送成功事件。回镜头默认 0.6 秒，跳过回镜头 0.25 秒。列车仍由 SakuramachiSceneLoop 独占，欢迎不改列车时间，也没有新增业务级 OnTrainStop。

CharacterNavigator 基于 Unity NavMeshAgent，负责匹配 Agent Type 的位置采样、初始高度修正、完整路径检查、到达/超时/不可达/取消，以及短距离移动降速。它使用 Unity 的路径计算能力，不是自研寻路算法。场景已保存 Assets/Scenes/3DScene/NavMesh.asset。

CharacterLookController 独占角色 Y 轴旋转，激活时关闭 Agent 自动旋转、停用时恢复。行走优先朝路径下一拐角，大角度先暂停位移转身，以 50°/15° 两阈值避免暂停/恢复抖动；到达后再对齐最终角度。LookTarget 当前读取的是其 eulerAngles.y，不能只把它当作“看向目标位置”的空间点。MoveToPOI 只有位置与最终朝向都完成才成功。

CharacterAnimationController 将实际移动和转向状态映射为 Speed、IsTurning、TurnDirection；启动/停止行走用不同阈值，转向动画与位移控制分离。IrohaAnimatorController 当前已有 Locomotion、TurnInPlace 与左右转身资源；Wave / Nod / Interact 尚无对应状态。

## POI、动作与饮料机流程

WorldPOI 声明稳定 POIId、StandPoint、LookTarget 与可交互状态。Registry 只扫描自身子树，按 ID 忽略大小写注册，空/重复/无效配置会失败，不用全场景 Find。3DScene 当前三个 POI 为 sakuramachi.vending.red、sakuramachi.vending.white、sakuramachi.home。

WorldActionRequest 固定 RequestId、Kind、POIId、Parameter、DurationSeconds、TimeoutSeconds；结果为 Success / Failure / Cancelled。队列同一时刻只执行一条，默认最多 4 条等待；拒绝重复 RequestId、重复目标移动与非法参数，超时/执行异常形成失败，取消形成 Cancelled，事件监听异常逐个隔离。RequestId 去重集合在本次激活期间保留，到 Deactivate 才清空，不是跨运行持久化幂等记录。

动作枚举 MoveToPOI、LookAt、PlayEmote、Speak、Wait 已存在。Speak 当前只 Debug.Log；PlayEmote 只允许 Wave/Nod/Interact，还会检查 Animator 状态是否存在。当前资源缺少这些表情状态，不能将其写成已完成的表情演出。该队列是本地执行基础，**尚无 LLM 输出解析、AI 动作规划或生产命令 UI**。

VendingInteractionRunner 需空闲且已激活的队列，依次提交：移动并对齐饮料机 → 交互动作 → 成功时播放该饮料机音效/提示 → 原地停留 → 回 Home。仅匹配当前 RequestId 的成功事件可推进；失败/取消终止，取消先关闭流程再清队列，避免终态回调重新提交下一步。当前 3DScene 的 hasInteractAnimation=0，交互用 Wait 0.7 秒占位；新增 afterInteractionStaySeconds 默认 2.8 秒，场景尚无显式覆盖值。VendingFeedback 播放音效并调用 WorldToastPresenter 淡入/停留/淡出。

## 逐文件定位

以下路径前缀为 Assets/Scripts；完整可点击索引见 [SCRIPTS](../SCRIPTS.md)。本阶段新增 19 份脚本。

| 文件 | 职责及修改原因 |
| --- | --- |
| Application/World/Presentation/IWorldExperienceStarter.cs | 在世界表现已激活后启动可选体验，避免协调器硬编码樱町逻辑 |
| Art/Scenes/SakuramachiExperienceController.cs | 管理 Intro/Interactive 门槛和停用顺序，将体验寿命挂到 WorldScope |
| Presentation/World/WelcomeSequenceController.cs | 欢迎 Timeline、相机快照/恢复、跳过与中断结果；列车时间独立 |
| Character/World/CharacterFacade.cs | 角色激活、移动、取消与停用入口，串联导航、朝向与动画 |
| Character/World/CharacterNavigator.cs | NavMesh 采样、完整路径、超时/到达/取消与短距离速度调整 |
| Character/World/CharacterMoveStatus.cs | 导航的 Success/Unreachable/Timeout/Cancelled 结果 |
| Character/World/CharacterLookController.cs | 行走朝向、原地转向暂停、最终角度对齐与 Agent 旋转恢复 |
| Character/World/CharacterAnimationController.cs | 移动/转身状态到 Animator 参数，停用复位 |
| Character/World/Interaction/WorldPOI.cs | 稳定 POI ID、站位、朝向和可用性契约 |
| Character/World/Interaction/WorldPOIRegistry.cs | 世界局部 POI 建索引、唯一性检查、查询与清空 |
| Application/World/Actions/WorldActionContracts.cs | 不可变请求与三态结果，动作白名单枚举 |
| Application/World/Actions/WorldActionQueue.cs | 有界 FIFO、去重、参数检查、超时、取消与终态分发 |
| Application/World/Actions/WorldActionExecutor.cs | 执行五类本地动作；旧移动回调版本隔离，移动完成还等待最终朝向 |
| Application/World/Actions/VendingInteractionRunner.cs | 将饮料机操作分解为逐步动作，按 RequestId 推进、成功反馈、停留和返回 |
| Application/World/Actions/VendingFeedback.cs | 每台饮料机的音效与成功提示，不持有动作队列 |
| Application/World/Actions/WorldToastPresenter.cs | 世界临时提示淡入/淡出和停用清理 |
| Test/World/WelcomeSequenceDebugInput.cs | Editor/Development 欢迎调试键；当前 3DScene 组件禁用 |
| Test/World/WorldPOIDebugInput.cs | POI 导航调试入口；当前 3DScene 未挂载 |
| Test/World/WorldActionDebugInput.cs | Editor/Development 动作与饮料机键盘入口；正式世界 standaloneTestMode=0 |

已有三份世界脚本变化：WorldCoordinator 在 Explore 后启动体验；WorldRuntimeBindings 转发 TryBeginExperience；SakuramachiWorldBindings 实现 IWorldExperienceStarter 并在 Deactivate 停止体验。其他变化含 3DScene/Test 场景、烘焙 NavMesh、模型导入设置、Idle/Walk/Turn 动画、Animator、欢迎 Timeline、音效及 TMP fallback。Test 场景内容不等于当前构建入口；构建仍从 SampleScene 开始。

## 复验入口和待确认项

> 下表记录 M2 当时的按键。后续版本移除了旧欢迎与 POI 调试组件，保留 WorldActionDebugInput。请按 [当前动作接口](../API_EVENTS.md) 复验，取消键为 0。

正式链从 SampleScene 登录并进入世界，体验自动开始。3DScene 的 WorldActionDebugInput 已启用，standaloneTestMode=0；只在 Editor 或 Development Build 处理键盘，欢迎活跃期间不接受普通动作。

| 输入 | 行为 |
| --- | --- |
| 主键盘 1 / 2 | 分别移动到红/白饮料机 |
| 小键盘 1 / 2 | 红/白饮料机完整交互并返回 |
| 3 / 4 | 回 Home / 取消当前基础动作或整个饮料机流程 |
| 5 / 6 | 对齐红饮料机 / Home 朝向 |
| 7 / 8 / 9 | Wait / 调试 Speak / 请求 Wave（缺动画状态时失败） |

独立打开 3DScene 的手动测试需明确使用调试组件的 standaloneTestMode；不可在正式 World 激活前另开一条独立生命周期。Release 普通构建不会执行这些调试键逻辑；跳过 API 已实现，但当前欢迎调试组件禁用，不能宣称已有可用跳过按钮。

后续应记录：欢迎自然完成/跳过/中断/退出中回镜头、不可达 POI、失效目标、队列容量与重复请求、转向暂停/恢复、饮料机各步骤取消与失败、场景卸载时订阅/协程/音频清理、M2 内容加入后的 20 次往返与内存。M1 旧采样不覆盖新增角色、欢迎和动作对象。

已知边界还包括：World validator 尚未检查会话版本；PlayEmote 的 Duration 校验尚未显式排除 NaN（外部命令接入前需补输入防线）；异常中断欢迎和退出失败缺少完整产品恢复视图。这里只记录源码事实与后续验收建议，不在文档任务中修改功能。

## 后续开发准则与面试表述

- 先说明两层状态：Explore 表示世界已加载并持有表现，Interactive 才允许普通动作，避免入口抢在欢迎结束前运行。
- 角色位移、Y 轴旋转、动画参数各有所有者；新动作经队列和 Facade，不让 Timeline、Agent、业务同时写同一 Transform。
- POI 按稳定 ID 白名单解析，不能让模型提供场景对象路径或脚本。外部输入还需会话身份、参数 Schema、数量限制与完整有限数值检查。
- 增加异步步骤时绑定原世界和请求身份；过期回调不能推进新流程。取消先关闭接受/推进，再发终态和清理，防止同步事件重入。
- 保留 M1 句柄与桌面恢复规则，停世界体验后再卸载；新订阅和全局状态必须有解绑/恢复责任。
- 简历可写“NavMesh 角色导航、本地白名单动作队列、可取消交互、Timeline 欢迎与镜头恢复”；不能写成自研寻路、LLM 已自动规划动作、全部表情资源齐备或 M2 已完成压力验收。
