# 11 · D14 脚本与算法速查

先看 [10 · 运行过程和验收结果](10-D14-Architecture-and-Acceptance.md) 中的站牌、过轨和跟随示例。这里适合在看代码时查方法。路径以 [Assets/Scripts/animition](../../Assets/Scripts/animition/) 为起点。保留项目已有拼写。

| 你要改什么 | 从哪个方法开始读 | 不要顺手动什么 |
| --- | --- | --- |
| 跟随站在左边还是右边 | [NpcFollowPlanner.Track](../../Assets/Scripts/animition/Runtime/NpcFollowPlanner.cs) | 导航避障与转身片 |
| 哪儿算道口、何时能过 | [TownNpcDriver.Split / Window](../../Assets/Scripts/animition/Town/TownNpcDriver.cs) | 铁路时钟和灯杆动画 |
| 等待时保留目的地、过轨后续走 | [NpcRoute.SetRoute / Resume](../../Assets/Scripts/animition/Runtime/NpcRoute.cs) | 上层任务句柄 |
| 收步接错脚、转身不对 | [NpcGaitPlanner.Stop](../../Assets/Scripts/animition/Runtime/NpcGaitPlanner.cs) 和 [NpcMotionPlayback.Brake / Turn](../../Assets/Scripts/animition/Runtime/NpcMotionPlayback.cs) | 目标位置、全局 Animator.speed |
| 跟随急停时右脚扫地，或切回待机后还在滑 | [NpcMotionPlayback.Contact](../../Assets/Scripts/animition/Runtime/NpcMotionPlayback.cs) → [NpcRootMotion.OnAnimatorIK / PlaceFoot](../../Assets/Scripts/animition/Runtime/NpcRootMotion.cs) | 离轨许可、固定点距离容差和外根坐标 |
| 脚在动但角色停住 | [NpcRootMotion.OnAnimatorMove](../../Assets/Scripts/animition/Runtime/NpcRootMotion.cs) 对照 [NpcNavigation.Constrain](../../Assets/Scripts/animition/Runtime/NpcNavigation.cs) | 不要在 Update 补写 Transform |
| 角色已经停了却收不到结果 | [NpcLocomotion.Update / Finish](../../Assets/Scripts/animition/Runtime/NpcLocomotion.cs) | Follow 在 Holding 本来就保留请求 |
| 换片、换模型、重做站位 | [NpcMotionCalibrator](../../Assets/Scripts/animition/Editor/NpcMotionCalibrator.cs) | 原 FBX、原 D14 和站台控制器 |

## 1. 请求、拒绝和结束

### [INpcLocomotion.cs](../../Assets/Scripts/animition/Runtime/INpcLocomotion.cs) 定义双方说的是什么

- `MoveRequest.To` 存世界坐标、可空的最终世界偏航和普通或精确要求。`Follow` 存玩家 Transform。静态工厂都调用私有构造函数，调用方不能随意拼接两种模式。
- `TryStart` 返回 `StartReply`。Accepted 才有 `MoveHandle`。句柄按引用比较，RequestId 只适合看日志。两名角色都可以有编号 1，不能互相取消。
- `Cancel` 用该句柄登记取消。第一次返回 Cancelling，重复为 AlreadyCancelling，旧句柄为 NotCurrent，已有待报原因时为 Ending。收尾过程仍占用角色。
- `Current` 给出本帧的 `MoveSnapshot`，含模式、阶段、速度、当前段余程、角差、过轨和待取消标志。最终通知用 `MoveResult`，包括原句柄、结果、原因、真实位置和角差。
- `INpcFollowSource` 提供玩家根、飞行、轨迹代次、视线。`INpcCrossing` 只提供地理与通行信息。`INpcPathQuery` 只有 Candidate、ClearCorridor 两个查询，跟随选点拿不到 SetPath。

### [NpcLocomotion.cs](../../Assets/Scripts/animition/Runtime/NpcLocomotion.cs) 负责一条任务从何时开始、何时结束

| 方法 | 它为什么被调用，如何处理 |
| --- | --- |
| Awake、OnEnable、OnDisable | 取同根导航与子模型 Animator，创建一份路线、跟随和播放状态。启用才接单。停用先关入口，若仍占轨先锁故障，再把活跃单以 Disabled 结束，回调期间无法抢单。 |
| TryStart、Finite | 先查 Busy，再查启用、故障、导航、角色和标定绑定。排除 NaN、无穷、非法目标和模式。To 先证实路径再分配句柄，Follow 先建轨迹进入 Holding。拒单不回调。 |
| Enter、Current、AngleError、Accuracy、AngleLimit | 进入阶段时清年龄、无进展计时和静止累计，记起点与当前段余程。最终角差用绝对最短偏航差。普通点 10 cm 和 5°，精确点 3 cm 和 2°。 |
| Update | 按照“检查锁区安全 → 路径和动画健康 → 跟随决策 → 站稳 → 进度 → 当前阶段”推进。零时间普通区域暂停。动画停更累计超过 0.4 s 失败。普通移动超过 3 s 无进展报 Blocked。跟随看实际根移动 8 cm，固定路线看余程减少 4 cm。 |
| FollowFrame、Hold、Yield | 把 FollowAction 翻译为等待、刹车、转身、重规划、改目标或失效。Hold 停掉当前路段，保留任务。Yield 先让出路线，行进中自然刹车，转身中登记打断。 |
| Plan、Turn、UpdateTurn | 已达位置就对齐，有路先取朝向。起步差角 ≥18° 才用踏步。结束要求转角进度至少 0.999 且动作超过 93%。取消或打断须目标片已接管且双脚接触，随后收稳。超出片长 0.45 s 报停更。 |
| Forward、Pace、UpdateTravel | 长路超过 11 m 且首弯远或浅才考虑跑起步。能放下起步、收步和余量才播 Start，少于 0.9 m 直接选停片。行进中剩余不足 3.6 m 改走，超过 10 m 且下一弯远于 7 m 可再跑。引导点余程不足 0.68 m 换段。Pace 同步动画建议速度和导航模拟速度。 |
| Brake、Settle | Brake 只发一次收步指令。取消、跟随让行、清轨后要停止时向播放层传 freeStop。仅清轨收步传入前帧实速，其余传 −1。UpdateTravel 等停片达到 97% 再查实际站位，必要时仅补一次规划。Settle 清过时路径或把速度置零，转入自然呼吸。连续 0.15 s 实速低于 0.05 m/s 且 Resting 才复查位置和姿态。等不到静止超过 1.5 s 失败。 |
| UpdateCrossing、Interlock、RecoverAfterInspection | 把 RouteAction 翻译成走、等、恢复目标、延后失败或锁定。获准过轨后用走路第 0.50 周期切入，清轨时需要停止则以实际速度启动自由收步。故障先锁再回调。检查恢复要求无活跃请求、组件有效、导航就绪且根已在危险区外，方法本身不搬人。 |
| CommitAllowed、TryGetStep | 只给当前帧、当前请求、有效运动阶段且未被挡住的 Animator 返回一次求值所需的 MotionStep。旧单回调中即使接了新单，也不能沿用旧帧许可。 |
| Cancel、Fail、Finish | Cancel 只置位。Fail 复用 Finish。Finish 保存结果和回调，先清句柄、计划、旧路径和跟随引用，再交付一次。允许正常完成回调提交下一单。 |
| testPace、UseTestProfile | 前者限 Editor 和 Development，后者仅 Editor。用于恒速和相位对照，会绕过普通起停。验收起停看 T03、T04、T06 和 T16。 |

## 2. 跟随怎样决定去哪里

### [NpcFollowPlanner.cs](../../Assets/Scripts/animition/Runtime/NpcFollowPlanner.cs) 只选意图和候选站位

**输入**是玩家的位置与视线、实际速度、当前阶段、道口状态及两个只读查询。**输出**是 FollowAction、FollowAim、PlannedPace 和诊断量。这个类没有 Animator、回调和移动根的写权限。

| 方法 | 计算与原因 |
| --- | --- |
| Begin、End、ResetTrail | Begin 绑定本单目标，ResetTrail 以当前玩家根为第一点、水平前向为初始切线。End 清掉引用和诊断量。回家、调试飞行或传送改变轨迹代次时不能沿旧路线追。 |
| SamplePlayer | 由相邻帧水平位移除 dt 得速度，用权重 1−exp(−dt/0.08) 平滑。每移动 4 cm 存一个点，循环保留 128 点。点积低于 0.65 的大方向变化需持续约 0.35 s 再接受，减少摇摆。 |
| Behind | 从最新点沿历史折线向后扣减米数，在落入的线段内插值。历史不够才按稳定前向外推。玩家转弯后，目标沿原路退回，减少隔墙直切。 |
| Sees、Hazard、Opposite | 从角色约 1.39 m 高度向玩家约 1.22 m 高度做射线，忽略双方层级与触发器，32 项缓冲满则保守视为遮挡。危险带和是否隔轨交给场景适配器判断。 |
| Meet、局部 Eligible | 玩家周围半径 1.6 m，先试朝向角色的直线及每隔 30° 的 12 个方向，求最短可达基准。再试玩家视线左右 25°，多走不超过 1.5 m 才偏向前方。排除危险区、错误侧、遮挡、穿人路径。 |
| Track、TrackChange | 按沿路速度把纵距从 1.4 m 调至 2.18 m。预查右侧 0.75 m 通道和前方 1.55–3.8 m，连续空闲 0.45 s 才渐移。无空间退回正后并多留 0.3 m。直路用玩家沿路速度加纵向误差 × 0.7。相距 4 m 内上限 3.2，超过后 3.93 m/s。前瞻点用于掌舵，不等于最终停位。变化少于 9 cm 或仍在对岸且正在靠近等待线，沿用上一段。 |
| Observe | 太近、目标速度高于 1.8 m/s 或不可见则清计时。偏角达到 45° 并持续 0.30 s 才建议转身，方向反复改变会重置。 |
| Evaluate、Hold、Yield | 玩家失效优先，锁轨时交上层延后处理。根据相对速度预测未来至多 1.1 s 的最近距离，迎面小于 1.5 m 先让行。站稳时 2.5 m 内不启动追赶，已同行时保留同行。玩家慢于 0.15 m/s 持续超过 0.16 s 时考虑会合。重算间隔约 0.11 s。Hold 与 Yield 仅更新意图。 |

## 3. 选路、过轨、碰撞怎样分工

### [NpcRoute.cs](../../Assets/Scripts/animition/Runtime/NpcRoute.cs) 保留整趟目的地

它有三种不同的“点”。Destination 是当前任务要去的地方，Goal 是当前段需要到达的位置，导航折线的下个角点只决定下一步朝哪。过轨时三者往往都不同。

| 方法 | 谁提供事实，谁决定下一步 |
| --- | --- |
| SetRoute、Hazard、NextSegment | 记录 Destination。场景先排除危险终点，跨侧时静态探测完整路径，把 Goal 换成本侧等待线。若场景给出坡道或路缘引导点，依次为其安装短段。 |
| AtGoal、ExitAngle | 实际根到 Goal 的水平距离必须在本单容差内，垂直差小于 22 cm。ExitAngle 用水平投影后的出口方向求带符号转角。 |
| WaitAtLine、TryCross | 角色站稳再进入 Wait。按铁路许可和当前角色胶囊复查整个走廊，复查远端仍可达，最后才安装出口路径。缺窗口保持等待，路已断则回 NoPath。 |
| Advance | 先检查是否已完全离轨，再验窗口、净空、后段可达性。进轨前许可撤回可停在线外。已入轨时后段坏了返回 DeferNoPath，出口本身有险返回 Unsafe。每减少 3.5 cm 重置无进展计时，超过 1 s 无进展也判 Unsafe。 |
| Permit、NotifyCommit、Locked | Update 许可后，提交根运动前还要检查这一脚的候选位置。进入危险区必须处于出口段、在出口中心左右 1.75 m 内、初次进入时无待结束原因。每步都用导航剩余路程和身体到出口直距中较大的值验余时，复扫原出口。跨出危险区的最后一步也检查。落脚后才记进入。Locked 取实际角色根是否在危险区。 |
| Resume、Stop、AbandonCrossing | Resume 恢复 Destination 并从实际根重新分段。Stop 清路线与过轨标志。AbandonCrossing 在线外只撤过轨意图，允许当前步收完。 |

### [NpcNavigation.cs](../../Assets/Scripts/animition/Runtime/NpcNavigation.cs) 回答“有路吗、朝哪、这一脚最多能迈多远”

| 方法或属性 | 算法和失败处理 |
| --- | --- |
| Awake、Ready、OnDisable | 关 Agent 的位置、旋转、上方向写入和自动跨链接、自动重算、自动减速。Agent 必须在有效网格上且未处于 OffMeshLink。停用时停止。 |
| Finite、Flat、Distance、Filter、Project | 排除非有限值。距离看 XZ，另查 Y。SamplePosition 使用当前角色类型和区域掩码。楼层高差限 22 cm，另按场景给定水平误差，避免跳层。 |
| TryPath、CanReach、ReadCompletePath | TryPath 将实际根与目标投影到导航面并检查净空。已经落在容差内且直连可达时只保留一个点。其余路径交给 ReadCompletePath，必须 PathComplete、至少两个角点且末点高度和水平误差均合格。优先复用 32 项数组，塞满时取完整数组。 |
| Candidate | 对每段算玩家到线段最近点，投影参数限制在 0 到 1。相近楼层时小于 0.64 m 剔除。返回落地候选和全路径水平长度。多次探测不会替换在走的路。 |
| Route、InstallPath | Route 先验证新路线，将代理同步到实际根。InstallPath 先提交已验证路径，若 SetPath 拒绝，只在代理有效、同层、水平偏差不超过 2 mm 时，调用代理自己的 CalculatePath 重算到同一投影终点。仍须通过 ReadCompletePath。只再提交一次，成功后把本次角点交给转向和剩余距离计算。两次失败则停止并把错误交还上层。 |
| PauseAgent、SetSpeed、Stop | 速度为零可暂停模拟并保留路线。Stop 会清路，避免对链接中角色 ResetPath。速度上限随余程缩小，减少模拟提前到达。 |
| NextCorner、CornerDistance、CornerAngle、Remaining、Steering | 对齐实时 steeringTarget 与本地角点，路径被简化时至多每帧重读一次。余程为实际根到首角加后续折线。与有效实时余程差超过 0.35 m 时用实时值并以下限直线距离保护。起步首帧取角点方向，此后取 desiredVelocity，为零则停。 |
| LimitAhead | 最多预看 5 m，合并 0.7 m 内的碎拐点，从入弯和出弯方向算夹角，逐弯取较低速度。 |
| Capsule、Clear、ClearSweep | 用 Agent 高度和半径构造身体胶囊，底部让出 12 cm。落点做重叠查询，途中做胶囊扫掠。忽略自身和触发器，16 项缓冲满保守拒绝。 |
| ClearCorridor | 起终点先投影并做 NavMesh 射线，再每不超过 35 cm 取当地地面高度，逐段测重叠和扫掠。这样能检查有坡度的桥面。 |
| SafeStep、Constrain | 先检查投影、网格直线、终点胶囊与沿途扫掠。网格边挡步时，将位移分解为法向和切向，保留切向，只裁掉超出可走距离的法向分量。对实际新线段重复全部检查，不允许增加步长或反向。仍不通时在原方向二分 7 次，取安全前缀，不积攒位移 |
| InvalidPath、CheckFinalSegment | 正常失路立即交上层。唯一的末段恢复针对正在推进的最后一段，代理已清路且距离终点 ≤1.5 cm，实际根还差超过容差但不超过 60 cm，路径未过时、同层、直达且无障碍。以实际根重建同一终点。中途 ResetPath 不满足这些条件。 |
| ReachedStopPlane、Sync | 收步已经贴近终点 2 mm，或在容差内且目标已到脚后或代理无路，停止反向索取步长。每次成功提交后令 nextPosition 追上实际根，并按剩余距离和最大帧时长再限代理速度。 |

### [TownNpcDriver.cs](../../Assets/Scripts/animition/Town/TownNpcDriver.cs) 仅这里认识小镇铁路和玩家

- `OnEnable` 检查 Inspector 绑定，测列车，注入两个只读接口，挂载本场景的导航数据，开启 Agent 与角色。`OnDisable` 先停任务和 Agent，再移除此实例的网格。`Motion` 向业务暴露请求接口。`Player / InFlight / HistoryVersion / ViewForward` 把 Walker 的状态翻译给跟随模块。
- `IsHazard / Split / Cleared` 依南北进入线的世界 Z 判断危险带、出发侧和出口。场景坐标轴是这里的前提。`Landing` 对公交路缘使用 (−15.05, 0.08, 18.23)，站台斜坡用 (−24.82, 0.08, −9.1) 和 (−24.82, 0.08, −12.05)。这是专门给当前地图的引导，地图改形后要复核。
- `MeasureTrain` 把各车体 MeshRenderer 包围盒的 8 个角投到铁路坐标，合并出整列范围。`Seconds` 对 180 s 取模。
- `Update / ClockStep` 检查同一帧的两段时间。导演在 Update 后评估，所以此处比较上次与本次导演采样的差值和**上一帧**的未缩放时长。正常跨零补 180 s，必须正向且间隔小于一个周期。单帧误差上限取 10 ms 和帧时长的 12.5% 中较小者。连续匹配期间按正负相加，累计净偏差最多 20 ms，失配时重置并重建准入等待时间。
- 以 60 Hz 为例，一帧约 16.67 ms。2 倍速每帧多走约 16.67 ms，超过 2.08 ms 的单帧容差。1.03 倍每帧只多约 0.50 ms，累计约 0.67 s 后才会被拦住。正负交替且始终不越界的微小误差仍可能被接受。若 650 ms 的卡顿使两个时钟一起前进 650 ms，差值为零，仍需重验道路和闸杆。
- `Window` 可在同一帧被规划和落脚两次调用。若导演已更新，用当前帧时长和累计值副本预检，下一次 Update 才记账，避免一帧累计两次。单次采样的 `ClockStep` 重载用于隔离试验，正式运行使用保存累计误差的重载。
- `StableWindow` 只管能否开始过轨。前一帧时钟不连续、暂停或单帧超过 0.10 s 时清零，连续稳定满 0.50 s 且当前帧也稳定才准入。这两项是试调值，用来挡住进轨前已经低到每秒数帧的情况。已入轨后以原出口为准，不为凑稳定时长在轨内等。
- `EnoughTime` 第 25 秒起检查余时，至少要有行程除以 0.85 m/s 再加余量，进轨前 2.5 s、进轨后 0.8 s。`Window` 在导演尚未评估本帧时，先把本帧实际耗时扣出，不预测抬杆。另验正常倍速、未缩放时钟、播放状态、同帧新时间、列车隐藏前车尾已越过中心 2.05 m、各杆与抬起角差 ≤0.5°。净空由 NpcRoute 调用本角色的导航检查，已移除 Driver 经 actor 回查导航的 Safe 方法。
- 仅 Editor 的 `Near / Far / Home / Follow` 将站位或玩家交给 `Preview`。它只保存自己成功接单的句柄，`CancelPreview` 只取消这个句柄。普通包不会自动驱动下一单。

## 4. 动画怎么带动人

### [NpcMotionProfile.cs](../../Assets/Scripts/animition/Runtime/NpcMotionProfile.cs) 保存标定数据

`Sole` 是鞋底探针相对脚骨、趾骨的局部坐标与权重。`Take` 保存单片、长度、位移、累计转角、接触位和曲线。`Speed` 是净前移除以时长。`Take.Sample` 把秒数夹在片段范围内，线性插值相邻样本。`Find` 按动作名取片。`NaturalSpeed` 对 11 档混合实测速率插值。`Matches` 检查人形 Avatar、控制器、缩放、基本走跑片和采样表。完整资源哈希另由 Editor 的 Verify 检查。这个资产可共享，不保存谁正在转身。

### [NpcGaitPlanner.cs](../../Assets/Scripts/animition/Runtime/NpcGaitPlanner.cs) 计算步态，不调用 Unity 动画状态机

| 方法 | 具体算法 |
| --- | --- |
| Flat、Distance、Heading、Weight | 取水平分量、水平距离、atan2 求偏航。期望速度从 1.25 到 3.15 m/s 映射到走跑权重 0 到 1。Heading 是备用辅助。 |
| Passed、Support | Passed 比较未取模周期跨过的整数边界，检测是否越过给定相位，用于切换对照。Support 按循环相位查标定接触位。0 表示无脚接触，1 表示左脚，2 表示右脚，3 表示双脚。清轨时检查是否恰为 2，跟随让行时检查是否含左脚位，即 1 或 3。 |
| CornerLimit | 小于 10° 不限速。其余以半角正切估算弯速，再用 v² = 弯速² + 2 × 2.5 × 可减速距离反推当前速度上限，弯前预留 0.55 m。 |
| Stop | 有固定终点时按余程和相位选中停或短停，再从曲线末尾往前累加正向距离选择裁切时间。自由走停固定选短停，不用过时目标决定制动距离。跑停保留原有选片 |
| WalkStopEntry | 交接步相等于当前步相加上淡化秒数乘 GaitRate 再除以走路周期。现在和交接时都只有右脚支撑才裁切。起点为当前步相减 0.15，夹在停片第一次单右脚支撑与 43% 之间，再换成秒 |
| StopBlend | 将当前步相与停片偏移换算为最短周期差，差从 0.08 到 0.24 周期时基础淡化时长从 0.115 增至 0.32 s，受剩余播放时间一半约束并保留 0.115 s 下限。让行摆脚分支会再按播放倍率换算这段时长。 |
| Stride、AdvanceTurn | 将落点误差按本步在剩余行程中的占比分摊，限幅取本步 10% 和 0.15 m/s × dt 的较小值。转身用目标角乘以单调累计进度之差，已消费进度不重复计算。 |

### [NpcMotionPlayback.cs](../../Assets/Scripts/animition/Runtime/NpcMotionPlayback.cs) 把决策翻译成 Animator 指令

- `TargetState / Is / Phase` 混合时读下一状态，按短名称哈希识别片段和相位。`RestPose` 识别 Breathing 和 Idle。`Resting` 在静止状态间切换时仍为真，从移动淡入静止时沿用原 blendSeconds 的等待时间。`Clear` 清动作引用与临时标记。`Idle` 让收步用 0.42 s 混入自然呼吸，呼吸播放到 0.80 s 开始用 1.45 s 混入待机。已在静止时不会重新触发。
- `Turn / UpdateLead / TurnIncrement / TurnDone` 依符号选侧，超过 134° 选 180° 片，其余选 90° 片。TurnRate 为 1.1。头颈层短暂引导 0.22 s，目标权重 0.24。按动作的实际进度消费角度，普通完成和打断分开检查。
- `StartStep / StepDone / LoopEntry / Forward` 跑起步倍率 0.86，走起步 1.08。两者从站姿接起步片均混合 0.26 s。约提前 0.10 s 接循环，补偿跑步相位。目标偏移由相位乘实际周期换成秒。直接短起步用 0.21 s 淡化。步进状态超时由 StartTimeout、StepTimeout、TurnTimeout 分别判断。
- `Pace` 在约 0.3 s 内调整 Gait。GaitRate 取计划速度除实测自然速度，限制 0.55–1.35。返回给导航的模拟速度保留减速过渡，跟随时不超期望速度。
- `Brake` 在 Gait > 0.55 且满足“已取消或余程 > 0.78 m”时选跑停，其他情况按走停处理。用当前 Forward 步相、余程与自由收步标志调用 Stop。走停默认倍率 1.06，跑停 0.88。一般淡化 0.115 s，跑步自由停止用 0.22 s，从规划阶段直接收步用 0.20 s。步行循环转短收步时再按下表处理。

| 收步原因 | 切入方式 | 谁约束位移 |
| --- | --- | --- |
| 普通点、精确点 | 按目标余程裁切，走路接短停时用 StopBlend 算淡化 | `CorrectStride` 从标定曲线估算片段剩余前移，调用 Stride 分摊落点误差。导航检查最终位置 |
| 清轨后停止或转回跟随 | 在 Forward 走路状态按 WalkStopEntry 选切点，淡化 0.16 秒 | 按前帧实速和步速中的较小值限制前冲 |
| 走路时让行、松手或取消 | 同一条自由收步逻辑。若从片头进入且无清轨限速，循环与停片速率同乘 0.72，淡化时长除以 0.72 | 保留动画的前向步长，跳过目标距离补偿。移动仍受网格、胶囊和道口限制 |
| 跑步取消 | 跑停按原短停或中停片，从头进入 | 保留跑停曲线。没有额外的手操跑停片 |

**跟随与手操怎样共用停步。** 跟随进入 `Yield → Brake`，松开方向键进入 `Cancel → UpdateTravel → Brake`。两者都不应该再去追旧目标。进入自由走停后从 `Walk01_StopShort.contact` 找出第一次双支撑、随后右脚单支撑以及最后双支撑的时间。这份素材约为 27.9%、30%、77.9%。若标记顺序不成立则不应用该步的支撑曲线。

**只在离轨收步使用的限速。** `LimitStop` 取制动前实速和标定步速的较小值，乘以 1 − SmoothStep(0, 1, t)。t 是从切入位置到片长 87% 的归一化进度。步长取动画前进量与上限乘帧时长的较小值。上限单调下降，原动画内的小幅波动仍可保留。未设置离轨速度时直接返回原步长。

**脚下动作。** `Contact` 用停片时钟返回左右支撑标记和摆动脚增高量。右脚用弧形曲线越过地面，附加高度上限 6.8 cm，左脚随后摆动时上限 3.5 cm。首个混合帧目标片时钟仍为零时用已过时间补齐起点。实际鞋底高度还包括动画本身。直接短起步仍使用原有 0.25 秒的 6.2 cm 曲线。

### [NpcRootMotion.cs](../../Assets/Scripts/animition/Runtime/NpcRootMotion.cs) 是外根唯一写入者

`Awake` 取同节点 Animator。每次 `OnAnimatorMove` 先记 RawDelta，清上次 AppliedDelta、AppliedSpeed 和 Correction。拿不到当帧 MotionStep 就不提交。原地转身只取转角增量。走跑将世界根增量投到当前前方，舍弃负值，按每秒最多 160° 转向。清轨收步时先调 LimitStop。尚未制动、路线处于 Transit.Exit 且 Animator 基础层在混合时，另以 `min(投影步长, Profile.walk × dt)` 防止起步前冲。两个分支互斥。再用受限纠偏对准导航，交 Constrain 裁剪。提交前复查请求、导航与本脚通行许可。一次 SetPositionAndRotation 后记实速、Sync、NotifyCommit。没有再乘 dt，也没有给转身叠加 deltaRotation。

`MotionStep` 由 Owner.TryGetStep 在本帧许可有效时组装，携带播放、导航、路线引用和转身、收步、待结束标志及阶段已过时间。外根提交与骨骼解算分开。

| 脚部 IK 执行阶段 | OnAnimatorIK 和 PlaceFoot 做什么 |
| --- | --- |
| 支撑 | 每只脚一份 FootPlant，保存首次触地的水平位置和脚尖朝向。高度用地面根加上 Animator 的左右脚底高度。单次位置修正上限 20 cm，偏离超过 35 cm 时丢弃旧锚点 |
| 从支撑转入摆动 | 左脚先围绕前掌转动。以鞋底高度的 1.33 倍估计该模型的前掌力臂，根据原片的抬跟角旋转踝部，抵消因绕踝旋转产生的趾部后拖。该比例是 D14 的试调量。用 blendSeconds 淡出上次姿势，摆脚时才使用增高量 |
| 等候与停用 | 呼吸与待机共享脚部锚点。每脚用 engagement 与 SmoothStep 在 0.095 s 内渐进接管，按 blendSeconds 交还，避免第一帧直接拉满约束。OnDisable 清两只脚的数据 |

**安全检查始终在根位移提交路径上。** `CommitAllowed` 要求本帧仍是同一请求、有效运动阶段且动画可用。`NpcRoute.Permit` 拒绝时丢弃这一步。占轨时如果时钟失效或路线判定出口不安全，`Interlock → Fail → Finish` 先锁定、清请求和通路，再报告 CrossingBlocked。紧急停用走 OnDisable，若已占轨也先锁定，结束原因为 Disabled。脚部 IK 只能调整姿态，无法提交外根、绕过锁定或恢复寻路。

## 5. 工具链哪些会随游戏运行

### 第三人称试走的两个文件

- [D14MotionReview.cs](../../Assets/Scripts/animition/Review/D14MotionReview.cs) 只编入编辑器和开发包。OnEnable 加载自己的网格，OnDisable 移除网格并停用本场角色。Update 读轴，Drive 将镜头相对方向转换成前方可走目标。按 Shift 时前视 14 m，普通起步 5 m，持续走 3.2 m，利用正式规划器的距离阈值走跑切换。每 0.1 秒或方向、速度意图变化时重查。WalkTo 直接发普通固定点请求，Ended 只清自己的句柄。失焦 OnApplicationFocus 发取消。LateUpdate 用球扫缩短受遮挡的镜头，只写相机。
- [D14ReviewBuilder.cs](../../Assets/Scripts/animition/Editor/D14ReviewBuilder.cs) 只在编辑器生成资产。Create 新建单独场景并引用 D14 预制体。Daylight 配置光照，Layout 和 Box 摆放跑道、花坛，CourtSurface 生成 1 m 地格与 25 cm 刻度，Bake 建立单独的可走面并检查直道与障碍。可见地面及点击碰撞面与烘焙后的高度对齐。

`NpcLocomotion.StartReview` 只在没有道口接入时创建手操请求。`SteerReview` 要求同一个活动手操句柄、可达、尚未进入收尾，才准更新路线。动态目标按根的实际前进量检测卡住。普通 To 仍冻结终点，正式场景的 Follow 继续走原选点逻辑。

### [NpcPoseAuthoring.cs](../../Assets/Scripts/animition/Editor/NpcPoseAuthoring.cs) 把精修结果写入动画资源

| 方法 | 目的及做法 |
| --- | --- |
| Bake、Apply、Bind | 从原标定 Profile 和原包呼吸读入。仅更新原控制器的 Forward 两个子动作、起步、停步、待机与 Breathing，连接 Breathing 到 Idle。手工菜单和重新标定走同一入口 |
| Edit、Grade | 复制 Humanoid 剪辑，修改镜像解剖轴上的髋外展、大腿与小腿外旋、肩臂和手腕通道。移动片保留原始根运动、片长和循环。已有派生资源原位更新以保留 GUID |
| AlignSwing | 仅编辑器运行。对每个走跑片的左右小腿扭转关键帧，在 D14 上采样原姿势和一次小幅试转后的姿势。用鞋头、鞋跟中心连线估计朝向，测出这帧扭转对横向偏移有多大作用。按测得的灵敏度修正，限制单次幅度，三点平滑后补入切线。循环片首尾相接，起停片边界单独处理。详细实测见[走跑与待机对照](14-D14-Posture.md) |
| AlignFootGoals | 另行校正左右脚的 Humanoid IK 目标。按左右不同符号给旋转四元数施加偏航，并修正踝目标横向位置，防止站稳时切回原内扣足向 |
| IdleClock、EaseIdle | 在原 278 帧的四个换姿区间增加时间，积分后反查原片时刻。全身、根和 IK 共用这张映射。以权重 1、4、6、4、1 对称平滑，跨首尾采样并计算循环切线 |

### [NpcMotionCalibrator.cs](../../Assets/Scripts/animition/Editor/NpcMotionCalibrator.cs) 只在编辑器生成资产

**标定流程**　`Calibrate → Source / Load<T> / Clip → Variant → Soles / Sample → Configure → MeasureBlend`。

| 方法 | 读取什么，产生什么 |
| --- | --- |
| Source、Load、Clip、Variant | 待机用单独 FBX，其他按 @KA_ 定位，剔除预览片。首次复制到专用目录，再改副本循环、根旋转和帧区间。走短停取 40–75 帧、中停 20–75 帧，跑短停 22–49 帧、中停 11–49 帧。已有副本不会自动跟着源 FBX 重拷。 |
| Soles、Sample | 读 D15Ground 的脚趾探针。D14 上约 120 Hz 逐片测三轴累计位移、解卷偏航和鞋底。低于 3.5 cm 且水平速度低于 0.55 m/s 记接触，左 1、右 2、双脚 3。整身转片用累计角除总角，夹到 0–1 后取历史最大。 |
| State、Controller、Configure、MeasureBlend | 创建或更新状态及 1D Forward 树，跑片偏移 0.164 周期。GaitRate 为 1 时按权重 0、0.1 直到 1 测整周期净位移与时间，生成速度表。Calibrate 保存 Profile、曲线、版本、比例、依赖哈希并清临时资源。 |

**装配流程**　`Assemble → Verify → ConfigureLead → Wrap → BakeTown → Point → 保存小镇`。会写场景和专用资源。只想试走请直接打开场景。

- `Verify` 比较 Unity 版本、模型与已用片段的依赖哈希。Avatar 哈希有记录，未单独逐项复查。`ConfigureLead` 建头部遮罩，实际看向与标签相反，所以 LookLeft 取 Run_Right，LookRight 取 Run_Left2。基础层另开 IK Pass。
- `Wrap` 保留嵌套 D14，给外根加导航与入口，模型挂 Animator 和根运动组件，设 AlwaysAnimate，关闭包装实例 D15Ground 的 matchIroha，保存专用 Prefab。
- `BakeTown` 仅用范围内静态碰撞，排除角色、列车、闸杆、动态刚体和触发器。坡度 35°、抬脚高 20 cm、体素为角色半径的六分之一。局部函数 CutRail 封危险区侧面，Stand 从路牌推算能站的点，Trace 检查路径是否经过坡道和道口，Profile 每约 5 cm 比对导航高度与碰撞地面。跨轨不完整有只记警告的情形，必须再实跑。
- `Assemble.Point` 复用或建立七个站位，按角色半径再加 5 cm 外扩道口。Assemble 绑定角色、Walker、时钟、铁路和网格，检查唯一性，写 Walker 速度、保存场景。旧 Test 开头的九个命令仍保留，全部转到下面的测试类。

### [NpcMotionTrials.cs](../../Assets/Scripts/animition/Editor/NpcMotionTrials.cs) 发起测试

| 入口和内部方法 | 它实际干什么 |
| --- | --- |
| TestS1、TestGaits、TestAsBuilt、BeginWithBaseline | 前两者先装配，后者沿用已保存的小镇。三者均会在 Assets 中临时复制控制器，检查 Blend Tree 确属副本后把跑偏移改成 0。 |
| StartTest、Install、Tick、Observe、EndTest | 登记批次，打开小镇，重载后恢复 Tick，从第 5 帧后推进一次测试，超时 480 s。临时挂记录组件，用全身、脚部和离屏机位。正常结束移除对照控制器并返回退出码。 |
| GaitRegression、Straight | 综合套件依次跑 18 个跟随、8 个直线及相位对照、19 个固定点和异常用例。Straight 用测试速度，比较同脚、不同切换点和离屏动作。 |
| TestS2、FixedTrials、Redirect、Abnormal | 先装配。测固定点、原地转、精确短侧向。Redirect 在左转中取消，结束后提交 65° 新朝向。Abnormal 内 Probe 创建临时角色，Check 断言，Next 回调重入，Reject 试拒单，另测断路、停更、停用。 |
| TestS3、CrossTrials、RailFaults、VerifyClock、TestRailFaults、TestLate、LateWindow | VerifyClock 以 30、60、120 Hz 合成正常回绕、长帧、0.1、2、10 倍速、正负 3% 漂移和交替抖动，调用正式判定。TestS3 先装配，TestLate 跳过装配。TestRailFaults 只跑轨内故障组，含已取消时让测试线程实际停 650 ms，再查是否走完原出口。跨轨往返后由 Probe 注入取消、挡出口、停用、失目标路径、暂停和停更，Check 核对故障与回调。LateWindow 等自然时间约 170.5 s 发单，检查跨周期等待。 |
| TestS4、TestNarrow、FollowTrials | TestS4 先装配，TestNarrow 单测窄路。Layout、Lane 找同侧直路，Trial 注入模拟输入，Wall 放临时墙，FollowCamera 设机位，Flat、N、Check 算距离、格式化和断言。某些覆盖不足仅告警，须看日志。 |
| TestRailFollow、RailFollowTrials | 跳过装配。Spawn 投影安全站位，使用可销毁的 Walker 副本。Record 记轨中位置和时钟，Busy 试抢单，Check、Deadline 做断言及限时。先在线外召回，另测占轨后目标丢失。 |

### [TownNpcAcceptance.cs](../../Assets/Scripts/animition/Town/TownNpcAcceptance.cs) 只在 Editor 和 Development 记录

`Begin` 检查骨架、探针、相机，建 frames.csv。`LateUpdate → Record` 记录任务、根位置、Agent 偏差和混合状态。`AnimationState` 取当前与下一状态中权重最大片段。`Bone.Sample` 扣掉全身朝向后算髋、双肩、头和颈的逐帧角差。`Capture` 按游戏时间取 JPG，恢复原相机与渲染目标。过期帧不补截图。

`Foot.Sample` 由脚骨、趾骨和局部权重重建鞋底点，最低点离根平面 ≤1 cm 进入窗口，超过 1.8 cm 才退出，始终跟踪进入时选定的同一个点。`Foot.Finish` 结算该窗峰值。`Metric.Add / Finish` 排除非有限值，排序取第 ceil(0.95 × n) 个和最大值。标定用接触位、验收用低脚窗口，两者判法不同。低脚窗口会包含滚脚甚至部分摆动，不能直接把它等同于滑步距离。

`Planar / Point / Number / Integer / Text` 计算水平分量、重建点、格式化浮点和整数并转义文本。`End / OnDisable` 关闭录制并写 summary.json。它不发移动指令，也没有权力签收结果。

## 6. 改过的三个原有小镇脚本

| 位置 | 方法、算法与影响范围 |
| --- | --- |
| [TownWalker.cs](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownWalker.cs) | Awake、Start、OnEnable、OnDisable、Lock 管出生、碰撞体和光标。Update 处理鼠标、R 回家、俯仰 ±87°。Walk 将局部方向限长 1 后转世界坐标，走 1.2、快走 3.2 m/s，落地竖速 −2，空中重力 22、下限 −30，交 CharacterController.Move。BeginSimulation、EndSimulation、BlockLiveInput 防止同帧双输入。ReturnHome、FreeCamera、Frame 处理回家和机位。HistoryVersion 变化令 NPC 清轨迹。模拟接口保留在普通包，必须显式接管。 |
| [TownFlyDebug.cs](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownFlyDebug.cs) | 仅编辑器与开发环境有操作。Awake 取 Walker。Update 在接管或 R 时让出输入，F 切飞行、F4 循环 21 个机位，E/Q 升降，7 和 29 m/s 沿用原值。OnDisable 飞行中回家。 |
| [TownTest.cs](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownTest.cs) | 旧 TownBuild 的编辑器部分。Play → InstallTest → Tick → Review → FinishTest，最长 260 s。Capture 核对非空白输出。Review 检查唯一性后临时停用 D14，隔离旧测试跳时。Steps 按 ceil(米数 ÷ 步速 × 60) 计帧，Travel 算水平距离。RecordStep 在专用批处理里记录每步实际位移、剩余距离和侧碰。同时记原第 82 帧、首次真实侧碰帧、每段是否超过旧 170 帧。查行走、碰撞后多推 0.5 m、商店各段 1.25 倍距离加 0.75 m 预算、列车、门、天气与渲染档。BuildPlay 会重建场景，不用于本次回归。 |

## 7. 工程外的测试副本

本机 `.ai/loops/d14-town-motion/` 被 Git 忽略。让行摆脚修订使用 18 号工具。10 中的 S3Late 和 Dev17 记录来自历史候选 `33e053d19c8410ad`。该版使用 17 号构建、离线回放和测试脚本，复用 CabPad14 和 LabEntry14。LabCases17 另测 1.05 倍持续漂移，TrialFrames17 在暂停后独立取图并匹配同帧 Faulted 记录。

时钟修订使用 Prepare16、BuildUnity16、LabBuild16、CheckTownPackage16、Dev16，复用 CabPad14 和 LabEntry14。LabCases16 只在隔离包里向判定函数送入异常时间对，TrialFrames16 从这次实跑的截图中选取关键画面。

下面保留最初架构拆分时的工具名。主工程运行时不依赖它们。Prepare13、BuildUnity13 和 LabBuild13 按清单复制输入、建立隔离小镇并构建专用 Windows 包。CheckTownPackage13 复核源与输出指纹。CabPad12 接受白名单输入，LabEntry12 把测试按键映射为请求、切机位、显示读数及临时障碍。PlayerTrials06 和 PlayerRun13 用于独立帧率试验。Editor13 内的 EditorCheck、DistanceCheck11 和 TrialRunner 启动隔墙、过轨、提前清路与帧率试验。Dev13、Dev13Motion 是开发者自测操作，不给独立 QA 指定按键序列。

summarize、continuity、s5_compare08 和 index_runs 汇总测量，encode 将原始画面按记录时间编码。d14samples13 读取 frames.csv，给出每次运行的最大步长时间、单帧偏航、髋肩变化、同一鞋底探针连续低位移动量及帧号。compare13 对比拆分前后每一帧指定字段，verify13 查脚本名、调用位置和文档链接。seal13 与 inventory13 分别核验测试包、生成候选文件清单。matrix13 按冻结编号、当前版本和独立运行编号对齐结果，复算证据文件的 SHA-256。

另外三个开发复核入口只读运行证据或操作隔离副本。

| 入口 | 为什么需要 | 核验方式 |
| --- | --- | --- |
| [EndCheck13](../../.ai/loops/d14-town-motion/EndCheck13.mjs) | 判断到点时的 Busy 持续了多久 | 核对候选与包体，开新副本，分段等待、请求往返，把每次操作后的截图、帧号和模拟时间放在同一目录，结束后清理运行实例 |
| [RepeatTown13.Run](../../.ai/loops/d14-town-motion/RepeatTown13.cs.txt) | 判断装配两次是否会多出一个人 | Run 在独立项目上调用两次 Assemble。Read 每次重新打开已保存场景，按组件唯一性、七个站位姿态、缺失脚本、资源 GUID 和组件数作对照 |
| [RepeatAfterCalibration13](../../.ai/loops/d14-town-motion/RepeatAfterCalibration13.cs.txt) | 跨工程导入后先核对动作的依赖指纹 | 记录每个不一致的片段，先走 Calibrate，随后执行上面两次装配。另一次重开测试复用副本标定，检查是否仍能装配 |

WorkstationV1 负责工作室与 Neon 调用。上述工具不进入桌面启动场景。独立测试包内的障碍物、键位、模拟控制和检查入口也不能当作普通小镇已有的玩法。
