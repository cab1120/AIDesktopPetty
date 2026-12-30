# 10 · D14 从移动请求到落脚

[按脚本查方法与算法](11-D14-Script-Reference.md) · [验收记录和录像](12-D14-Test-Results.md) · [策划原文](08-D14-Animation-Design.md) · [旧版试调与回退](09-D14-Implementation.md) · [走跑与待机精修](14-D14-Posture.md)

**要看她为什么会这样走，先读下面三个场景。要改代码，按右边的脚本名找方法。要判断是否验过，打开验收记录。**

## 一眼看清到底加了什么

小镇只有一个可见的 D14。下达“去巴士站”的命令后，路线决定能走的路，动画给出这一帧迈多远，碰撞检测有权缩短这一步。只有 NpcRootMotion 能把这一步写到角色外根。最终由 NpcLocomotion 检查实际站位、朝向和站稳时间，再通知命令发起方。

| 始终要回答的问题 | 负责脚本 | 可以改变的内容 |
| --- | --- | --- |
| 谁要我去哪里，什么时候算结束 | [INpcLocomotion](../../Assets/Scripts/animition/Runtime/INpcLocomotion.cs)、[NpcLocomotion](../../Assets/Scripts/animition/Runtime/NpcLocomotion.cs) | 一份请求、它的阶段、取消原因和唯一终态 |
| 玩家在哪，铁路现在允许走吗 | [TownNpcDriver](../../Assets/Scripts/animition/Town/TownNpcDriver.cs) | 绑定场景、提供只读信息和站位，不改列车和道闸 |
| 是跟、等、让路，还是转过去看 | [NpcFollowPlanner](../../Assets/Scripts/animition/Runtime/NpcFollowPlanner.cs) | 玩家轨迹、期望站位和速度，只返回建议 |
| 这一段去哪，离轨后去哪 | [NpcRoute](../../Assets/Scripts/animition/Runtime/NpcRoute.cs) | 最终目的地、当前路段、等候和出口状态 |
| 从这里能到吗，能落这一脚吗 | [NpcNavigation](../../Assets/Scripts/animition/Runtime/NpcNavigation.cs) | NavMeshAgent 内部路径和模拟位置，裁剪步长 |
| 播哪条动作，从哪一帧开始 | [NpcGaitPlanner](../../Assets/Scripts/animition/Runtime/NpcGaitPlanner.cs)、[NpcMotionProfile](../../Assets/Scripts/animition/Runtime/NpcMotionProfile.cs)、[NpcMotionPlayback](../../Assets/Scripts/animition/Runtime/NpcMotionPlayback.cs) | 计算选择、读取标定数据、改变 Animator 状态与局部倍率 |
| 最后到底走了多少，鞋底如何落地 | [NpcRootMotion](../../Assets/Scripts/animition/Runtime/NpcRootMotion.cs) | 一次提交外根位置和 Y 轴朝向。另在脚部逆向运动学（IK）阶段抬摆动脚，为离轨和部分跟随让行的短收步保留双脚站姿 |

**小镇移动系统有 14 个文件。** 上表 10 个参与正常运行，另有三个只编入编辑器的 [标定装配](../../Assets/Scripts/animition/Editor/NpcMotionCalibrator.cs)、[姿态烘焙](../../Assets/Scripts/animition/Editor/NpcPoseAuthoring.cs) 与 [测试用例](../../Assets/Scripts/animition/Editor/NpcMotionTrials.cs)，一个只在编辑器和开发包编译的 [测量组件](../../Assets/Scripts/animition/Town/TownNpcAcceptance.cs)。

另有 **2 个独立验收文件**，合计 16 个。打开 [D14MotionReview](../../Assets/Scenes/D14MotionReview.unity) 可亲自试走。[D14MotionReview.cs](../../Assets/Scripts/animition/Review/D14MotionReview.cs) 读取键鼠、更新相机和提供移动意图。[D14ReviewBuilder.cs](../../Assets/Scripts/animition/Editor/D14ReviewBuilder.cs) 在编辑器中生成独立场地，平时不用运行。验收场景直接放置原来的 D14 预制体。正式小镇没有挂载这两个工具，也没有第二套动画控制器。

这次从原来的调度脚本移出跟随、路线和动画播放，从标定工具移出测试。多出的 4 个文件**没有增加任何常驻组件、Update 循环或新的任务队列**。拆分当时，调度器从 888 行减至 520 行，标定器从 2162 行减至 581 行。代码总量没有按同等比例减少。原来散在同一处的状态现在分别归属具体对象。

另改过三个既有文件。TownWalker 改为走 1.2、快走 3.2 m/s，并区分模拟输入。TownFlyDebug 在模拟时让出输入。TownTest 重算步行帧数，隔离旧测试跳时。详见 [三处改动与工程外测试文件](11-D14-Script-Reference.md)。没有追加一个在旁边强行纠正位置、监视并重新发命令的补丁组件。

## 在 Unity 里沿着对象找

直接打开 [SakuramachiTown.unity](../../Assets/Scenes/SakuramachiTown.unity)，进入 Play。选 TownNpcDemo，从 TownNpcDriver 组件菜单的 D14 分组选择 Go to near sign、Go to bus stop、Go home 或 Follow Walker。要替换一条尚未结束的预览，先用 Cancel preview，等这一单的结束日志。普通 Play 不自动派发任务，独立测试包的快捷键不适用于这里。

```text
TownNpcDemo
  TownNpcDriver ─── 读取 Walker、Station clock、铁路循环、七个站位
       │ actor
       ▼
D14TownCompanion                         ← 实际位置和朝向看这里
  NpcLocomotion                          ← 当前任务和调用方回调
  NpcNavigation + NavMeshAgent           ← 模拟坐标在 Agent 内部
  └─ D14 模型
       Animator + NpcRootMotion          ← 读取动画位移，向外根提交
```

**为什么出现“代理先到”**　同一个角色有两份坐标。NavMeshAgent.nextPosition 是 Unity 导航模拟下一步时用的内部数值。D14TownCompanion.transform.position 是画面上角色实际位置。Agent 自动写位置和旋转均已关闭。长帧里前者有时会先到终点并清掉路径，后者可能仍在播最后半步。这里既不能直接宣布到达，也不能把人的根瞬移到代理位置。下面场景一解释怎么处理。

## 场景一　去右侧两米的点，到点再右转 60°

这里用早期架构版的 [T03 实跑录像](../../.ai/loops/d14-town-motion/S5-20261230-124000/T03-two/capture.mp4) 和 [逐帧表](../../.ai/loops/d14-town-motion/S5-20261230-124000/T03-two/frames.csv) 说明同一条普通站位命令。她面向 0°，目标在右方 2 m，要求站定时面向 150°。所以要先右转 90° 对准路，再走过去，最后还差 60°。

| 帧 | 屏幕上能看到什么 | 在哪一步作决定 |
| --- | --- | --- |
| 10573–10665 | 原地转到 90°，余程仍为 2 m | Locomotion.Plan 先处理出发朝向 |
| 10666–10703 | 转身淡入走路，前进约 0.738 m | Playback.Forward 接管，RootMotion 开始提交位移 |
| 10704–10805 | 走路混入中停，最后约 1.253 m 由收步走完 | GaitPlanner.Stop 选 Walk01_StopMedium。Braking 期间依然在移动 |
| 10806–10822 | 回到待机，离目标还差 0.929 cm | 已在位置容差内，仍不能结束 |
| 10823–10915 | 再用右转 90° 片段把 90° 转到 150°，位置不变 | Playback.TurnIncrement 以剩下的 60° 缩放转角进度 |
| 10933 | 回到空闲 | 确认朝向和站稳后释放任务 |

```mermaid
sequenceDiagram
    participant U as 上层命令
    participant L as NpcLocomotion
    participant R as NpcRoute
    participant N as NpcNavigation
    participant P as NpcMotionPlayback
    participant M as Animator 与 NpcRootMotion
    U->>L: TryStart(To)
    L->>R: SetRoute(目标)
    R->>N: Route(当前路段)
    N-->>L: 可达性、余程、期望方向
    L-->>U: Accepted 与句柄
    loop 每次求值
        L->>P: 选步、设置速度或开始转身
        P->>M: 片段、目标时间、淡化和倍率
        M->>L: TryGetStep 复核当前帧
        M->>N: Constrain 裁剪本步
        M->>R: Permit 检查拟落点
        M->>M: 提交实际根
        M->>N: Sync 同步内部坐标
    end
    L->>L: 实际根、角差和站稳复核
    L-->>U: Finish 交付唯一终态
```

1. **先问能不能去。** 业务调用 `driver.Motion.TryStart(MoveRequest.To(目标, 150f), 回调)`。入口检查是否忙、模型和导航是否有效。路线请求导航探测同层完整路径，检查胶囊净空。接单前走不通返回 Unreachable，不产生结束回调。
2. **两米放不下完整起停。** 标定的整条走起约 1.90 m，整条走停约 1.91 m。两者相加就超过 2 m。Plan 预留停片距离，从走路循环选择合适的起步相位。更短的路可以直接裁切停片。不会把整套动作强行加速塞进两米。
3. **动画决定每帧的步长。** 假设这一帧 Animator.deltaPosition 向前 2 cm，帧长 1/60 s，那么最多修正 min(2 mm, 2.5 mm) = 2 mm。即使导航希望马上到终点，也不能把这一步拉到半米。墙挡住时可以缩短到零。这个算例用于解释限幅，实际帧数据看验收表。
4. **先站到点，再把身体转正。** 收步根据相位和余程挑短停或中停。这里需要右转 60°，播放右转 90°，取片段累计转角进度。如果进度从 0.40 走到 0.50，外根这一帧只右转 6°。实测第 10848 到 10849 帧偏航由 139.955° 变成 142.522°，只转了 2.567°。不再叠加整条根旋转。站稳后超出容差、但不足 18° 的独立微转目前会报 AlignmentFailed，这是素材限制。
5. **最后看人的实际位置。** 精确点必须在原始目标 3 cm、2° 内，普通点为 10 cm、5°。水平与楼层分开检查，还要进入静止姿态，并连续 0.15 s 实速低于 0.05 m/s。静止包括自然呼吸、待机和两者之间的混合。脚步结束后能接受新指令，无需等整个呼吸播完。只有这些都成立才成功。
6. **如果在一半改变目标。** 固定点任务不会被第二条命令抢走。对旧句柄 Cancel，在允许的支撑窗口退回站稳，结束回调里再发新目标。下一单按当时的世界偏航重新计算。跟随换点则沿用同一单，可在途中更新，不需要每帧重开 Follow。

## 场景二　去巴士站时遇到道闸

第一次跨侧时，`SetRoute` 先验证最终巴士站有静态路径，再把当前段交给本侧等候线。本节的 [S3Late 首趟过轨](../../.ai/loops/d14-town-motion/S3Late-20261230-155119/T06-0/frames.csv)、跨周期等待和下方 Dev17 取消样例都来自历史候选 `33e053d19c8410ad`。时间是铁路时钟，坐标取每帧执行完位移后的角色外根。帧号仅用于回看该版记录。

| 时刻 | 你能看到什么 | 为了做到这一步，谁调用谁 |
| --- | --- | --- |
| 第 706 帧，24.990 s | 根停在南侧 z = −9.20，前方通道空，但未获许可 | NpcLocomotion 站稳后让 NpcRoute.WaitAtLine 保留目的地。合法等待不累计普通卡死时间 |
| 第 707 帧，25.067 s | 开始向北走，当时 z = −9.155 | NpcRoute.TryCross 先向 Driver.Window 问时钟、车尾和两杆，再让本角色 Navigation.ClearCorridor 检查出口。两者都满足才安装出口段 |
| 第 834 帧，29.011 s | 根在轨中 z = −4.370 | Advance 每帧检查前路。OnAnimatorMove 在真正落脚前再问 Permit，防止两次回调间时钟变化 |
| 第 905 帧，31.284 s | 根到 z = −1.689，越过北侧清空线 | Driver.Cleared 返回真，NpcRoute.Resume 恢复最终巴士站，由 Navigation 重新计算剩余段。原句柄仍有效 |

**为什么不能只看绿灯**　两条等待线相距 8.4 m。按最低 0.85 m/s 算，未入轨时至少还需 8.4 ÷ 0.85 + 2.5 ≈ 12.38 s。180 秒周期中，约 167.62 秒后，即使道闸抬起也应先等下一轮。实测临近周期末发单，跨过时钟回绕后在下一周期 32.958 s 成功。铁路循环仍由原场景独占。

**取消发生在什么时候，结果不同。**

- 进轨前取消可以留在安全侧结束。跟随目标折返同侧则放弃旧过轨意图，回到跟随判断。
- 已进轨、出口可用时，先保存第一个有效结束原因。[Dev17 Windows 取消样例](../../.ai/loops/d14-town-motion/Dev17-fast-1798617355316/faults/data/T07-cancel/frames.csv)第 3829 帧已登记取消，第 4046 帧确认清轨，下一帧开始刹车。到第 4137 帧已回到 Idle，[回调记录](../../.ai/loops/d14-town-motion/Dev17-fast-1798617355316/faults/live.json)只有一次 Cancelled。不会在轨心停下来等回调。
- 出口本身堵住时立即禁止危险移动，报 CrossingBlocked 并进入 Faulted。这个锁并不会让火车停下，也没有自动脱困能力。场景上层要在确认安全并将角色置于安全区后再调用 RecoverAfterInspection。当前没有把这种异常伪装成到达。

### 为什么取消后还要走几步，走到哪里才停

1. 角色身体进入轨道后，NpcRoute 保留已经检查过的出口段。NpcLocomotion 只登记取消或目标丢失，仍由 NpcRootMotion 按每一帧的动画前进。出口本身若失效，走故障锁停分支。
2. 胶囊完全越过危险边界后，Advance 返回 Cleared。若要结束或转回跟随，下一步是安全收步。此时没有精确站位要求，不能继续为旧出口点补距离。普通固定点若仍有效，则恢复后续路径。
3. `NpcLocomotion.UpdateCrossing` 把清轨信号和实际速度经 `Brake` 交给 `NpcMotionPlayback`。从步行循环收步时，按支撑脚选择短停片的切入时间。Dev17 取消样例约 0.94 周期进入制动。`LimitStop` 给动画前向增量设逐渐下降的上限，抑制混合瞬间的前冲。拟落点还要通过导航、碰撞和通行许可复查。
4. `NpcMotionPlayback.Contact` 按短停片的接触曲线向 `NpcRootMotion.OnAnimatorIK` 提供每只脚的支撑和摆动信息。支撑脚在地面上保持位置，离地时先抬跟，再把脚交还动画。过轨许可仍只看真实根与通道。

这段逻辑没有新增挂载组件。过轨的安全判断与收步的表现分开。看见角色还在动时，先看 Current.Crossing 和 Current.CancelPending，再看 Phase，可以区分离轨、收步和等待站稳。

## 场景三　为什么同样相距 1.6 米，有时还走，有时不走

固定点只要记目标，跟随还要记两个人之前的运动。`FollowFrame → NpcFollowPlanner.Evaluate` 每帧先检查目标是否存在和是否在调试飞行，再读走过的轨迹和当前状态。

| 玩家行为 | 角色决策 | 下一个调用 |
| --- | --- | --- |
| 两人已站稳，相距 1.6 m | 保持 Holding。若持续可见且偏角达到 45°、持续 0.30 s，则建议整身转过去 | Observe → Face → Turn |
| 两人正在同向走，相距 1.6 m | 继续同行。站稳后的 2.5 m 起步圈不会反复触发刹车 | Track → Behind → Candidate → 按需更新路线 |
| 玩家走入窄路 | 检查侧方和前方走廊。空间不够收回正后，恢复空间持续 0.45 s 再逐步向右 | ClearCorridor → TrackChange |
| 玩家迎面折返，预计靠得太近 | 轨外先让行。走动中按当前支撑脚收步，站稳后保留原跟随任务 | Evaluate → FollowFrame → Yield → Brake → Settle → Hold |
| 玩家在圈外停下 | 从半径 1.6 m 的候选点选可达站位，偏向玩家前方要满足额外路程 ≤1.5 m | Meet → Candidate → SetRoute |
| 玩家在轨中消失 | 锁定出口，保留 TargetLost。离轨后才刹车并报告失败 | FollowFrame → UpdateCrossing → Brake → Finish |

Follow 进入 Holding 仍然占用任务。业务要让她从跟随改为去站牌，见 [完整的取消和回调续接示例](09-D14-Implementation.md#从持续跟随切换到固定点)。本设计没有增加横移、后退或绕圈动作。

### 为什么跟随急停时要单独照顾右脚

历史候选 `33e053d19c8410ad` 的 [Windows 第一人称跟随记录](../../.ai/loops/d14-town-motion/player-20261230-160312/T16-120/eye-follow/frames.csv) 中，第 14303 帧走到步行循环的 77% 左右，左脚支撑，右脚正在前摆。第 14316 到 14335 帧，身体水平前进约 30 cm，右鞋底同一个探针 763 在低位移动约 75 cm。回看这一段要关注右脚是否贴着地面向前扫。探针高度只能说明接近地面，无法测出鞋底承重。

1. **先分清停车原因。** 玩家靠近时，`NpcFollowPlanner.Evaluate` 建议让行，`NpcLocomotion.Yield` 负责放弃未进轨的过轨意图。若角色正在走，就调用 `Brake`。已经占轨时先保住原出口。普通点和精确点仍按剩余距离挑停片。
2. **以混合结束时的承重脚选片。** 在步相约 67.85% 的失败例中，切换瞬间右脚还在支撑，但这一步即将换左脚。若直接跳到短停片中段，右脚会擦着地面追到前面。现在 `NpcGaitPlanner.WalkStopEntry` 按淡化时长、循环长度和实际播放速率推算交接时刻。只有当前与交接时都为右脚单支撑，才采用中段。其余情况从短停开头衔接。
3. **两只脚分开处理。** `NpcMotionPlayback.Contact` 从标定表推导右脚落地、左脚离地和左脚落地时刻。支撑时 `NpcRootMotion.PlaceFoot` 保存着地位置和脚尖朝向，按鞋底高度放平脚掌。左脚离地前绕前掌抬跟，随后用同一淡化时长释放约束。回待机时双脚继续站住。脚部 IK 只改变姿势，不参与导航和外根写入。

这些数值是当前实现的试调值。比较前后效果时请核对同一只脚、同一个探针和连续帧。新版是否已通过见[实测与验收](12-D14-Test-Results.md)。

### 窄道里，旧路线可走为什么还会停

以 60 档跟拍的第 5158 帧为例。角色仍在移动，旧路线只剩 0.85 米，玩家还在往前走。跟随系统每隔约 0.11 秒检查是否需要换目标。这一帧后刚好要把目标往前挪。旧路线完整，只能说明角色能走到旧目标。

| 调用顺序 | 这一层负责的事 | 失败时的边界 |
| --- | --- | --- |
| `NpcFollowPlanner.Track → TrackChange` | 沿玩家已走过的轨迹选下一个目标。窄道没有侧向净空，就回到中央 | 不能替角色安装路线或移动身体 |
| `NpcLocomotion.FollowFrame → NpcRoute.SetRoute` | 收到改路建议后重查是否需要先去道口或楼梯中间点 | 过轨中沿原出口走，不在这里掉头 |
| `NpcNavigation.Route → TryPath` | 从实际根附近的导航面试算到目标，检查末点、净空与完整性 | 试算失败直接拒绝，不跳过任何限制 |
| `Sync → InstallPath` | 对齐代理内部位置，尝试把路径交给代理。在原始帧长重放中，首次 `SetPath` 就在这里返回 false | 只有首次提交被拒，且代理有效、位置吻合，才改用代理自己的起点重算一次 |
| `ReadCompletePath → SetPath` | 再查完整性和末点容差。通过后复制最新角点，让导航和动画使用同一条路线 | 如果仍失败就停下并上报。不会在原地无限重算，也不会把失败写成到达 |

这是同一角色在换路时的提交问题。前面的「代理先到」发生在原路线已经走到最后一段时，两处分别由 `InstallPath` 和 `CheckFinalSegment` 处理。两处都不直接改角色的坐标。逐帧记录见[第 18 版和修正后的对照](12-D14-Test-Results.md#先看会让跟随提前结束的故障)。

## 为修问题留下了哪些特殊处理

| 当时的现象 | 现在保留在哪里 | 适用范围和局限 |
| --- | --- | --- |
| 代理先走完，角色最后一步误报失路 | Navigation.CheckFinalSegment | 只有最后一段、Agent 确实在终点且实际根在 60 cm 内才可重建同一段。普通失路直接结束 |
| 玩家在窄道还向前走，角色突然终止跟随 | Navigation.InstallPath、ReadCompletePath | 换路时代理拒绝接收刚计算的路径。检查同步误差并从同一代理重算原目标一次。路径不完整或终点超差仍拒绝 |
| 刹车后为追回脚后几毫米突然回转 | Navigation.ReachedStopPlane | 仅收步且已到容差内。朝向仍由后续独立转身验收 |
| 从等待起步进轨时第一步前冲 | NpcRootMotion.OnAnimatorMove | 只在行向过轨出口、基础层正在混合且未制动时，把动画投影步长限制在标定步速乘帧时长以内。之后仍执行导航和门控 |
| 过街角时路径完整但寸步难行 | Navigation.Constrain、SafeStep | 若整步被导航边界挡住，保留沿边的分量，裁掉越界部分。新线段必须通过网格与胶囊检测，不能穿过实体或多走一步 |
| 让行和松手时右鞋低位前扫 | GaitPlanner.WalkStopEntry、Playback.Brake | 根据混合前后的支撑脚选择短停切点，固定目标继续按余程裁切 |
| 收步和回到待机时鞋底漂移 | Playback.Contact、RootMotion.OnAnimatorIK、PlaceFoot | 每只脚独立记录支撑点和抬脚进度，重新起步时渐退。需要结合连续画面判断滚脚与滑脚 |
| 墙挡住时角色原地踏步 | Locomotion.Update 的 blockedPose 分支 | 先保留路径退回待机。解除后重规划，超过无进展时限报 Blocked。道口另用更严格检查 |
| 门已开却被误判时钟异常 | Driver.ClockStep、StableWindow、Window | 进轨前先等帧间隔稳定。已入轨后既看同一帧的铁路时间和实际耗时差，也看连续帧净偏差，再验车尾、闸杆、原出口及余时。真实跳时、暂停、堵塞或来不及离轨时仍停步锁定 |
| 上坡或公交通道最短路贴墙 | Driver.Landing | 手工引导坐标只在小镇适配器里。地图改动要重测 |
| 故障、停用、回调重入导致旧任务再次写入 | Locomotion.Finish、CommitAllowed | 先清旧任务，再通知调用方。下一单须等自己的计划帧 |

### 读报告的依据

脚本分工采用 [arc42 的模块视图](https://docs.arc42.org/section-5/)，按实际文件与依赖查找。上面的三条调用链采用 [arc42 的运行视图](https://docs.arc42.org/section-6/)，把成功、取消和异常分开。按 [Diátaxis 对说明和参考资料的区分](https://www.diataxis.fr/reference-explanation/)，方法清单单列到 11，实测与限制单列到 12。算法、参数和帧号均取自本工程。
