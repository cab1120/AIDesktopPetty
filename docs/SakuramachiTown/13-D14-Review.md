# 13 · 亲自试走 D14　2026-12-30

> 这里保存原移动验收和键位说明。最新动画与试玩包见[第 14 篇](14-D14-Posture.md)。

**本轮可以交付试玩。** [Neon 评审原件](../../.ai/loops/d14-town-motion/dev20/neon20.json) 给街角、跟随让行收步和第三人称场景的结论均为 PASS。评审依据是本地自验数据和 9 张抽帧。Neon 未操作游戏，未覆盖的手感与低帧表现记为轻微待观察项。此前完整项目的审批记录保留。

[启动 Windows 试玩包](../../.ai/loops/d14-town-motion/dev20/D14-Windows/D14MotionReview.exe)　·　[打开同步慢放与 47 秒试走](../../.ai/loops/d14-town-motion/dev20/review20.html)　·　[打开 Unity 场景](../../Assets/Scenes/D14MotionReview.unity)　·　[系统调用链](10-D14-Architecture-and-Acceptance.md)　·　[逐文件方法与算法](11-D14-Script-Reference.md)

## 一分钟试走

在本机双击 D14MotionReview.exe，保留同目录的 Data、MonoBleedingEdge 和 DLL。也可以在 Unity 2021.3.21f1c1 中单独打开 D14MotionReview 场景，点 Play，再点一下 Game 窗口。正式小镇和启动场景不需要改。

| 想看什么 | 操作 | 看哪里 |
| --- | --- | --- |
| 看脚与地面 | 按住右键绕到侧面，滚轮向前 | 大格 1 m，小刻度 25 cm。镜头会随缩放降低到鞋边。站着绕看时角色应留在原处 |
| 走跑与收步 | 按 W 走，按住 Shift 跑，松 Shift 继续走，再松 W。再试从跑步直接松 W | 对着格线看最后一次换脚。鞋底压住地面时，身体是否能继续向前，另一只脚能否抬起 |
| 转弯与反向 | W 换 D，另试 W 直接换 S 并按住 | 方向相对镜头。反向会等上一段收脚再转身，能感觉到这段等待 |
| 固定点转角 | 站稳后左键点花坛另一头**可走的地面**，再用右键环绕观察 | 自动寻路时可以独立转镜头。键盘控制沿镜头方向试步，想看自动绕障用点地 |
| 回看小镇的原问题 | 在[对照页](../../.ai/loops/d14-town-motion/dev20/review20.html#brake)点“回到收步”，然后同步播放 | 两段都在 0.20 s 进入收步。观察右脚相对地面的运动。键盘试走没有玩家让行目标，原始让行在小镇复现 |

[场地实拍](../../.ai/loops/d14-town-motion/dev20/D14-3C.webm) 来自编辑器，按 60 Hz 推进，采图 10 fps。动作细腻度以试玩为准。[时间对应表](../../.ai/loops/d14-town-motion/dev20/video-times.csv) 可把视频位置换回原始帧。[同步对照页](../../.ai/loops/d14-town-motion/dev20/review20.html) 已离线测试跳转、半速、同步播放和窄屏布局。

## 两个问题分别改在哪

### 街角　能顺着边走的那部分也被一起截掉了

旧版在道口后还差 10.93 m 时停在街角。路径仍然存在。以失败时的第 7193 帧为例，动作要求向可走区外迈 2.17 cm，同时沿边前进 6.04 cm。旧算法在整步上找可走比例。角色已经贴边，任意正比例都可能出界，最终连沿边的 6 cm 也丢了。下一帧再次发起同样的动作，外观就是原地走。

在 [NpcNavigation.Constrain](../../Assets/Scripts/animition/Runtime/NpcNavigation.cs) 中，完整一步可走就照常提交。遇到可走面边界时，按法线分解位移，留 2 mm 边界余量，只扣掉会越界的部分。用 SafeStep 再检查实际直线段、贴地高度和实体阻挡。如果第二条边或实体仍然挡路，做 7 次二分寻找能走的前缀。没有硬编码街角位置、瞬移或积攒位移。暂停时 PauseAgent 将模拟位置同步回角色，避免代理在没有根运动回调的帧里自行向前。

- [修前](../../.ai/loops/d14-town-motion/dev20/cornerBase.log) 8 项中 3 项失败。[修后](../../.ai/loops/d14-town-motion/dev20/cornerClip.log) 8 项全过。从同一贴边起点复测，第 7193 帧向外 0 cm、沿边 6.04 cm。实体墙与被挡住的边仍不可通过。
- [小镇原路线](../../.ai/loops/d14-town-motion/dev20/natural20.log) 三次都发生等闸、过轨、到点，误差分别为 **0.9、8.2、4.5 mm**，各回调一次。迟到情形等到下一周期再成功通过。此轮之后只继续打磨脚部与试走表现。最终版本另复测了铁路异常，未重复整段长周期路线。

### 收步　开始混合时和混合结束时，承重脚可能已经不同

原异常在走路周期约 67.8% 时触发。当下右脚仍在承重，旧逻辑从短停片约 45.6% 处切入，混合结束时却已换脚。身体几乎没前进，右鞋追着姿势向前擦。改动沿用原短停动画和三处既有职责。

1. [NpcGaitPlanner.WalkStopEntry](../../Assets/Scripts/animition/Runtime/NpcGaitPlanner.cs) 预估交接步相。把混合时长乘当前播放倍率、除以走路周期，加到当前步相。只有两个时刻都处于右脚单独支撑才从中段切入，否则保留短停开头的换脚。精确站位继续按余程裁切。
2. [NpcMotionPlayback.Brake 和 Contact](../../Assets/Scripts/animition/Runtime/NpcMotionPlayback.cs) 从停片的接触表读出右脚落地、左脚蹬离与再落地的时间。走路自由收步需要完整迈过时，原步和停片同步放慢，混合时长按同一倍率换算。离轨限速仍走原规则。
3. [NpcRootMotion.OnAnimatorIK 和 PlaceFoot](../../Assets/Scripts/animition/Runtime/NpcRootMotion.cs) 记住支撑时的世界位置、鞋尖朝向和脚底高度。允许脚跟围绕前掌抬起。换脚后用平滑曲线交还动画。水平纠偏最多 20 cm，超过 35 cm 丢弃失效锚点。角色位移仍由 OnAnimatorMove 在导航和道口许可后提交。

| 同一输入重放，收步头 0.32 s | 修前 | 修后 |
| --- | ---: | ---: |
| 身体前进 | 3.24 cm | 37.79 cm |
| 右鞋同一低位点最大水平偏移 | 37.36 cm | **1.21 cm** |
| 右鞋最低点的离地高度峰值 | 0.12 cm | 8.56 cm |
| 9 个相邻停点中最差的右鞋偏移 | 48.38 cm | 1.85 cm |

[改前表](../../.ai/loops/d14-town-motion/dev20/phase/old.csv) 与 [改后表](../../.ai/loops/d14-town-motion/dev20/phase/five.csv) 的首行是历史参照。比较两表中名字带 1540 的行。停点从 15.30 到 15.54 m，共九个。原来的第 4953 帧单次现场值为 37.23 cm，这里采用成对重放值。前移增加是这一步能走完整的结果，不能把 37.79 cm 当作最终站位误差。

**还有多少残余？** 将所有鞋底采样点纳入，低于 10 mm 开始跟踪，同一点连续不高于 18 mm 才续算，中断就重置。[九个停点全段](../../.ai/loops/d14-town-motion/dev20/phase/five_soles.csv) 中让行最大 4.62 cm，随后取消最大 5.81 cm。[混合负载下的帧率复测](../../.ai/loops/d14-town-motion/dev20/phase/rates.csv) 有一次完整取消达到 **8.23 cm**，同批让行的前 0.32 s 最大 1.70 cm。[单跑 60 档](../../.ai/loops/d14-town-motion/dev20/phase/isolated.csv) 的三次完整取消最大 4.10 cm。低位还包括滚脚与换脚，无法仅凭高度区分承重与摆动。尚不能承诺零脚滑。

## 验收场怎么接到正式系统

```text
键盘方向 → D14MotionReview.Drive → StartReview / SteerReview ┐
鼠标点地 → D14MotionReview.WalkTo → TryStart(To)             ├→ NpcLocomotion
小镇请求 → TownNpcDriver → 固定点 / 跟随选点及道口检查       ┘
    规划路线 → NpcRoute → NpcNavigation 提供路径、边界和余程
    选择动作 → NpcGaitPlanner → NpcMotionPlayback → 原 Animator
    处理每帧 → NpcRootMotion.OnAnimatorMove → 路线许可、实际位移与导航同步
    处理双脚 → NpcRootMotion.OnAnimatorIK → 只约束脚部
    观察动作 → D14MotionReview.LateUpdate → 只写第三人称相机
```

运行时修复放在既有文件中。新增的 [D14MotionReview](../../Assets/Scripts/animition/Review/D14MotionReview.cs) 只管验收输入和镜头，[D14ReviewBuilder](../../Assets/Scripts/animition/Editor/D14ReviewBuilder.cs) 只用于生成场地。场景里直接引用原 D14 预制体，未添加第二套 Animator、动画片或位移控制器。键盘用前方可走目标表示方向，按 Shift 改前视距离，原规划器决定走跑。手操更新入口只在编辑器和开发包存在，要求同一个活动句柄且未接入铁路。正式 To 仍冻结终点。场景没有接入正式 Build Settings。

[输入试走记录](../../.ai/loops/d14-town-motion/dev20/review/run-20261230-180441-230/events.txt) 共 2,821 帧。同一任务走跑切换后向右转 90°，松手站稳，绕花坛 18.284 m，距点击点 6.1 mm。另测相机相对方向、反向后再起步、跑步松手。自动测试从 Drive 和 WalkTo 输入，不能代替真实鼠标键盘体验。

## T01–T16 证据索引

[第 19 版和原有失败记录](12-D14-Test-Results.md) 保留。下表区分本轮运行范围和沿用记录。S5 的 45 个目录按测试场景计，包含刻意触发失败的场景。[运行总日志](../../.ai/loops/d14-town-motion/dev20/baseline20.log) 结果为 0。

| 项目 | 本轮做了什么 | 证据 |
| --- | --- | --- |
| T01 | 走、跑基线 2 场 | [走路](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T01-walk/summary.json) |
| T02 | 换脚换速 6 场，含原始和对齐版本 | [对齐](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T02-aligned-2/summary.json) |
| T03 | 近点、两米与转向 3 场 | [近点](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T03-near/summary.json) |
| T04 | 指定点、侧向和调角 3 场 | [指定点](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T04-point/summary.json) |
| T05 | 左转、掉头、反向 3 场。反向仍先收稳 | [反向](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T05-reverse/frames.csv) |
| T06 | 跨轨三程和错过本周期，见上方街角。未重做全部动态追赶组合 | [小镇长跑](../../.ai/loops/d14-town-motion/dev20/natural20.log) |
| T07 | 轨内取消、渲染卡顿、堵出口、禁用、下游阻断、暂停和动画异常 7 项，含时钟倍率断言 | [最终复测](../../.ai/loops/d14-town-motion/dev20/faultsFinal.log) |
| T08 | 起步边界与静止 2 场 | [边界](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T08-boundary/summary.json) |
| T09 | 速度、间距和窄路 3 场 | [窄路](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T09-narrow/frames.csv) |
| T10 | 近处停步、镜头、正面、背后 4 场 | [停步](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T10-stop/frames.csv) |
| T11 | 看向玩家与隔墙 5 场。沿用已确认修订，旧隔轨 2 m 仍未验证 | [隔墙](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T11-wall/frames.csv) |
| T12 | 跟随、交接、旧实例 3 场 | [交接](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T12-handoff/frames.csv) |
| T13 | 到点取消、堵塞、失路、停更、停用等 10 场，预期异常未重复回调 | [停更](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T13-stalled/frames.csv) |
| T14 | 生命周期 1 场。方法级，未覆盖全部实体按键与异常重进 | [启停](../../.ai/loops/d14-town-motion/Repeat20/.ai/loops/d14-town-motion/S5-20261230-180526/T14-lifecycle/frames.csv) |
| T15 | 沿用上版站台、37 段商店路径和重复装配记录，本轮未重跑。旧帧数失败保留 | [历史数据](../../.ai/loops/d14-town-motion/town19.json) |
| T16 | 编辑器 18 场和独跑 60 档 6 场，另有收步与试走录像。未重跑本版小镇 Windows 全矩阵 | [逐场读数](../../.ai/loops/d14-town-motion/dev20/T16.csv) |

### T16　实际运行速度和统计口径

Unity 2021.3.21f1c1，RTX 4060 Laptop，编辑器 640 × 480。24 场共 14,976 帧，动画停更记录为 0，无场次异常或中断，每场一次回调。定点均成功，终点误差 1.3–12.9 mm，角差低于 0.001°。跟随测试主动取消，终态间隔 1.54–1.92 m，取消用时 1.78–1.92 s。这段时间包含动作收尾。

| 无截图计时组 | 定点实测 fps | 跟随实测 fps |
| --- | ---: | ---: |
| 30 | 30.00 | 29.99 |
| 60，与构建等任务并行 | 59.82 | 35.35 |
| 60，单独复测 | 59.86 | 59.98 |
| 120 | 119.96 | 119.88 |

[三档原记录](../../.ai/loops/d14-town-motion/dev20/rates20.log) 和 [单独复测](../../.ai/loops/d14-town-motion/dev20/isolated60.log) 均保留。截图时额外耗时，120 档截图组实测为 63.58–69.09 fps。以下是各场全程的峰值和 P95 各自取最大，脚部按窗口统计，窗口少时两个值会一样。

| 全程 | 速度峰值 / P95，m/s | 左脚窗口峰值 / P95，cm | 右脚窗口峰值 / P95，cm |
| --- | --- | --- | --- |
| 定点 | 1.93 / 1.34 | 46.55 / 46.55 | 99.40 / 99.40 |
| 跟随 | 5.20 / 4.10 | 23.90 / 23.90 | 25.91 / 25.91 |

全程窗口可跨过脚跟抬起和转向。例如[独跑 60 档的定点原帧](../../.ai/loops/d14-town-motion/editor-20261230-181058/T16-60/timed-stand/frames.csv) 中，右脚窗口 6 从第 451 帧持续到 675 帧，跨了行走、刹停、转向和待机。探针中间最高离地 7.61 cm。该窗口的 96.77 cm 不能直接解释为支撑脚在地上滑了这么远。判断这一次的收步问题，用上面的连续低位记录和同步视频。

### 版本、复核与回退

工作区基于 main 的 2682e7e，素材分支 npc-assets-preview 指向 83e6d6a。本轮没有提交。轻量评审标识 d5e6e0fd510f09bc 覆盖 15 个脚本、独立场景和 3 个配套资源。交付前核对了它们和打包副本的文件内容。实测与试玩包留在本机忽略目录 .ai，其他机器检出仓库后可用 Unity 场景试走。

[Windows 单场景开发包构建](../../.ai/loops/d14-town-motion/dev20/package20.log) 报告成功、0 错误、4 警告。构建结束写性能分析文件时 Unity 的 TinyProfiling 抛出空引用异常，未采用该性能文件。[Windows 启动日志](../../.ai/loops/d14-town-motion/dev20/windows20.log) 和 [十秒后台检查](../../.ai/loops/d14-town-motion/dev20/winobs20.json) 只验证启动、加载和进程存活。验收结束关闭试玩包或退出 Play 即可，回到小镇无需切换控制器。若移除试玩工具，范围见[脚本速查](11-D14-Script-Reference.md)的第三人称小节。
