# M2 之后的客户端与 AI 陪伴实施计划

2026-11-14｜代码基线 fca770f｜Unity 2021.3.21f1c1 / Windows x64

## 1. 结论与执行约束

当前优先级修订为：首周 Lua 与最小联合热更 → 移动/动画表现 → 有意义的交互 → 完整资源交付 → AI 高层意图 → 性能与作品集。行为树是出现真实决策复杂度后的可选升级，不作为下一阶段的默认前置。

Lua 和 YooAsset 可以共同使用。Lua/xLua 负责执行可更新的业务脚本，YooAsset 负责版本化交付脚本、配置、场景、动画等文件。集成顺序采用“先本地 Lua、再资源交付、最后联调”，方便分别定位脚本、绑定和下载问题。

用户最新要求：未来一周先实现基本热更框架与 Lua 实践，动画和行为树后置；素材仍优先已有或免费授权资源。首周按每天 5-6 个有效小时、约 38 小时加 4 小时余量设计；长期阶段仍按质量迭代。C# 与 Lua 都能写运行时逻辑，不按静态/运行时划分语言。

| 阶段 | 可交付成果 | 有效工时估算 |
| --- | --- | --- |
| R3 Lua 业务实践 | Lua 接管一条真实可取消交互，C# 保留执行底座 | 20-36 小时 |
| R4 联合热更新 | 同一客户端更新 Lua 和资源，失败可回退 | 48-80 小时 |
| R0 可靠性收口 | 旧请求、关系异常、身份与数据边界可复验 | 20-36 小时 |
| R1 移动表现 | 步速、起停与转向协调的同机前后对比 | 28-48 小时 |
| R2 有差异的交互 | 手动可用的问候、售卖机、观景和列车观察 | 32-52 小时 |
| R5 AI 意图与记忆 | 自然语言选受限技能，失败如实反馈 | 30-48 小时 |
| R6 行为树，条件启用 | 有抢占、复评和中断恢复的自主行为 | 另加 24-40 小时 |
| R7 测量与求职交付 | Player 性能证据、发布包、演示与面试材料 | 20-32 小时 |

以上编号保留为长期工作包标识，不代表当前执行顺序。首周实施以 [Lua 与热更七天计划](LUA_HOT_UPDATE_WEEK1_PLAN_2026-11-14.md)为准，逐脚本迁移、资源/包体和验收在该文档列明。

完整长期主线不含 R6 合计约 198-332 小时；另留约 30% 的重定向、兼容和返工余量，约 257-432 小时。不是报价或完成承诺，也不是要求全部做完才投递。各阶段工时已含本阶段常规素材处理。首周只是 R3/R4 的最小切片及必要接缝，不能再与完整长期预算重复相加。

本文是新规划，不修改 2026-09-21 原 PDF，不安装依赖、不实施功能。新接口、目标指标与未来演示均是拟议内容，不能记入“已实现”。

<!-- pagebreak -->

## 2. 当前事实与原计划的对应关系

本轮 Git HEAD 为 fca770f；最近功能提交依次包含导航、POI/欢迎/动作队列、左右转身、交互后停留。工作区已有上轮尚未提交的 README、架构、接口及 M2 文档改动，本计划以其为事实入口，保留这些修改。

M1 和 M2 已由用户确认 Player 验收通过。本轮只做静态核对，不把历史验收改写成新测试。M1 的 20 次往返计数回基线、资源高水位及清理后回落继续保留，不能用来证明未来 Lua/YooAsset 内容无泄漏。

“去红机、去白机、返回、待机”不是四种复杂决策。两个饮料机主要是同一技能的不同参数。Animator 状态、队列原语、业务技能和 AI 决策也不是同一层，不应靠增加 Animator State 数量证明 AI 复杂度。

| 当前证据 | 真实边界及计划处理 |
| --- | --- |
| WorldScope、IResourceService、本地 Additive 已有 | 复用所有权；资源接口当前只覆盖世界场景，不假装已有通用脚本/Prefab 加载服务 |
| WorldActionQueue / Executor 已有五类原语 | 本地执行基础已有；Speak 仅日志，Wave/Nod/Interact 尚缺 Animator 状态 |
| 饮料机 Runner 已有完整步骤 | hasInteractAnimation=0，交互仍用 Wait 占位；需要补表达和实际成功语义 |
| 角色已有导航、转身、动画参数 | 不能据此宣称移动自然；需要速度、步幅、比例与短距离工况验证 |
| manifest 无 Lua/YooAsset 包 | 均未接入；不从原计划推断兼容已经通过 |
| scriptingBackend 配置未显式锁定 | 不能从仓库推断此次 Player 是 Mono 还是 IL2CPP，兼容实验必须实际记录 |

原计划第 9 页 M4 是“受限 AI 动作与世界记忆”，没有要求立即实现行为树。新版把原 M3 资源交付放在 R4、原 M4 放在 R5、原 M5 测量与工具放在 R7；新增移动、内容和 Lua 阶段；最新顺序先做 R3/R4 最小切片，动画与内容丰富后置。

保留约束：不升级编辑器/URP；列车仍按 0/3/5/10/20/23/25/35/45/180 秒循环；列车/栏杆/灯只有 SakuramachiSceneLoop 一个写入者；欢迎跳过不改列车时间。

<!-- pagebreak -->

## 3. R0 可靠性收口

本节为完整收口清单，不整体挡在首周 Lua 前。本周只做该链需要的身份/取消/输入校验及隔离测试路径；E01 数据迁移等按后续依赖安排，不在本周修改原库或 schema。

价值：让新脚本、AI 和资源版本不会放大旧身份与异步问题。这是有边界的补洞，不重写已经验收的 M1/M2。

1. 给当前 Player、构建后端、图形 API、硬件、Git 与内容版本建立记录；补录正常进入、欢迎、交互、返回路径。
2. 优先闭合 E04：Assistant 已保存后关系更新异常不能令队列和 UI 终态丢失。明确回复成功/附属关系失败语义，注入异常并证明下一轮继续。
3. 为世界命令准备 SessionSnapshot + WorldScope + RequestId 上下文。当前世界 validator 尚未检查会话版本；角色切换、退出登录和世界退出均需使旧命令失效并取消实际执行。
4. 补齐 PlayEmote Duration 的 NaN/Infinity 等输入防线，校验参数长度、等待时间、POI 可用性与重复请求。取消先关闭推进，再广播终态。
5. 在 R5 持久化前闭合 E01：情绪调用使用稳定 ID；旧名称键只在归属可证明时迁移，歧义继续隔离。先备份，用脱敏副本测试，不拿原库试验。
6. 增加最低可用的世界返回、失败提示和欢迎跳过入口，复用 RequestExit/Skip；不能让 Release 版依赖调试键。

修改入口均在 Assets/Scripts：Character/Conversation/ConversationService.cs；AIChat、EmotionMemory、SQLiteEmotionStorage；WorldCoordinator、SakuramachiExperienceController；WorldActionContracts/Queue/Executor；现有导航与欢迎视图。

验收：回复保存后关系故障仍形成明确终态；动作执行中换角色/退出后不推进旧流程；非法参数不进入执行器；旧库副本迁移成功与失败回滚均可重复。新增按钮在 Windows Player 可用。

证据：三段故障短片、请求/会话/世界时序图、数据库副本迁移记录。E02 原文日志/事件边界、E03 默认管理员加固继续单列；公开发布前给出明确处理结论，不悄悄标为已解决。

停止扩展条件：身份或取消仍可串到新世界时，先修该问题；不带着已知缺口引入远端脚本。

<!-- pagebreak -->

## 4. R1 移动表现优化

源码支持三个待验证方向：AnimationController 把行走 Speed 最终写成 0/1；Navigator 会调整短路径速度，脚部节奏却未连续匹配；LookController 按固定角速度转根节点并在大角度暂停行走。Animator 的 Idle 分支 TimeScale=0.01 也应核查意图。这些是静态线索，不是本轮运行定位结论。

场景 Agent 当前 speed=0.5、acceleration=1、radius=0.9、height=5、baseOffset=3.6。先测角色世界比例、鞋底高度、路径长度和动画步幅，不直接套用“人高 1.8 米”的参数模板。

### R1-A 先改运动与动画的匹配

- 保持 Agent 负责根位移，LookController 负责 Y 轴旋转。把实际速度/局部速度连续传给动画，以动画参考步速校准，而不是只在 Idle/Walk 间切 0/1。
- 分别调加速、制动、StoppingDistance、转角与到达容差；不要只把动画播放速度调得很快掩盖位移不匹配。
- 核验已有 Female Start Walking、Walking、左右转身及 Idle 资源，确认 Avatar、脚朝向、循环和 Root Transform 导入设置。少量起步/停步片段仅在确有改善时补入。
- 转身动画时长/幅度和程序角速度协调；普通路径弯角尽量连续转向，大角度掉头才停步转身。最终对齐保留独立完成条件。
- 极短距离采用小步调整或直接朝向，不为几十厘米位移强行播放完整走路循环。

### R1-B Root Motion 只做有结论的对比实验

若第一版仍有明显滑步，再比较动画驱动位移。此时必须显式移交根位移所有权，处理 Agent.nextPosition 与动画根节点偏差、NavMesh 高度和取消恢复；不能同时让 Agent 和 Root Motion 写位移。Unity 官方也指出动画质量与导航约束之间需要权衡，开启 Root Motion 本身不是修复保证。[S1]

验收：同机录制极短/普通/较长路径、90°/180°转向、左右弯角、途中取消及最终对齐。记录 30/60 FPS 工况，解释为什么脚部节奏更匹配；观察脚落地后的滑移、速度曲线、角速度与到达误差，不宣称没有测过的精确改善百分比。

入口：CharacterNavigator.cs、CharacterAnimationController.cs、CharacterLookController.cs、IrohaAnimatorController、Walking/Turn 导入设置及场景 Agent。交付两版对照和一张控制权图；根运动实验若收益不明显，保留 Agent 驱动版本。


<!-- pagebreak -->

## 5. R2 有差异的交互与最小内容集

先用按钮完成，再接 Lua/LLM；不用复制不同坐标制造“状态数量”。红机/白机主要是同一种技能的参数差异。

| 业务技能 | 行为差异 | 美术依赖 |
| --- | --- | --- |
| 问候/回应 | 就地朝向、挥手/点头、显示回复 | Wave、Nod；复用 UI |
| 使用售卖机 | 站位、朝向、按键、反馈，再返回/停留 | 简单按键动作与已有音效 |
| 去观景点休息 | 到点、朝景物、待机；可被用户打断 | 复用 Idle/LookAt，不做坐姿 |
| 观察列车 | 按列车阶段决定观看、等待或解释 | 复用转向/Idle，只读阶段适配 |
| 返回 Home | 中止可取消背景活动，回稳定站位 | 复用导航与转向 |

实施步骤：
1. 增加可见 POI/技能菜单、状态与取消按钮，普通 Player 可用。
2. 新增拟议 SkillDefinition：skillId、允许 POI/阶段、参数、冷却、结果语义及资源依赖；继续复用五种 WorldActionKind 原语。
3. 补 Wave/Nod/Interact 实际绑定；将硬编码表情白名单整理为受控注册表。用固定动作槽或 AnimatorOverrideController 承接未来资源替换，不让 Lua 任意新增 C# 能力。
4. 从 VendingInteractionRunner 提炼最小步骤接缝，统一成功/失败/取消推进；不另建平行队列。
5. 列车阶段只读消费 Loop，明确跳时、回卷、超时；不新建时间写入者。

验收：五种业务意图可手动演示，同类设备参数化；缺资源、不可达、重复点击、途中取消与世界退出有明确结果。反馈只在实际交互成功后触发。

入口：WorldPOI/Registry、ActionQueue/Executor、VendingInteractionRunner、Experience、Loop、UI/Animator。交付业务技能图、交互演示与故障录像。SkillDefinition 是拟议类型。

<!-- pagebreak -->

## 6. 美术与动画资源账本

免费不等于零成本。搜索、授权核对、Humanoid 重定向、根节点处理、穿插与过渡调试都要计入。

| 资源 | 当前情况/计划 | 处理预算 | 优先级 |
| --- | --- | --- | --- |
| Idle/Walking/左右转身 | 已有，核验绑定、步幅、循环 | 合计 4-8 小时 | R1 必须 |
| 起步/停步 | 已有起步候选；停步不保证合适 | 合计 4-10 小时 | R1 质量分支 |
| Wave、Nod | 缺可用状态，找授权素材重定向 | 每条 2-4 小时 | R2 必须 |
| 简单按键 Interact | 通用上身动作，不做抓取 | 3-7 小时 | R2 必须 |
| 观景/观察列车 | 复用 Idle、转向和台词 | 1-3 小时 | R2 必须 |
| 额外待机/环顾 | 优先核验已有其他 Idle | 2-5 小时 | 可选 |
| 坐下/坐姿/起身 | 通常至少三片段，另需座椅定位、碰撞和腿部调试 | 另加 20-40 小时 | 后置 |
| 拿杯/喝水/放杯 | 道具、挂点、多阶段动作，可能需要 IK | 另加 25-60 小时 | 后置 |

主线处理预算已经计入 R1/R2 工时，不能重复相加。找不到合适动作时先保留通用按键、声音与 UI，不无限搜索，也不把 Wait 占位写成真实取物完成。

每份素材登记来源、作者、取得日期、许可版本/凭据、项目使用范围、源文件能否公开分发、Avatar 和导入参数。可用于游戏不自动等于可把原文件放进公开 Git。

Mixamo 官方 FAQ 允许个人/商业项目使用，同时有账号地区可用性限制；它只能是正常可用时的候选，不能成为中国地区开发者唯一必需来源，不建议绕过限制。[S5]

主线暂不新增房间、精细抓取、口型或多人动作同步。先证明少量资源能被一致地注册、重定向、取消和释放。

<!-- pagebreak -->

## 7. Lua、YooAsset 与 C# 的分工

| 层 | 推荐职责 | 第一版边界 |
| --- | --- | --- |
| C# 执行底座 | 身份、校验、导航/动画、队列、数据库、平台与句柄 | 保留已有可靠实现 |
| Lua 业务模块 | 步骤、结果分支、冷却、轻量自主规则和台词选择 | 不写 Win32/schema/每帧根位移 |
| YooAsset 交付 | 脚本、配置、场景、动画的版本/下载/加载/释放 | 不解释 Lua，不执行 C# 热补丁 |
| LLM 意图层 | 选择受限 skillId 与参数 | 不输出可执行 Lua/C# 或对象路径 |

组合链路：受控发布包 → YooAsset 获取文件 → Loader 提供字节 → Lua 产生步骤 → C# 校验并排队 → 实际结果恢复 Lua。xLua 支持自定义 Loader，其 FAQ 也明确库本身不提供下载功能，因此与 YooAsset 可以组合。[S2][S3]

推荐候选为 xLua + YooAsset。Lua 业务模块运行与 xlua.hotfix 注入 C# 方法是不同路线；第一版选前者，不把 IL 注入当 Lua 入门前置。原计划可选 HybridCLR 暂不叠加。

YooAsset 官方 3.0.x 文档列出 Unity 2021.3 支持，但仍要实测 2021.3.21f1c1、中国版、构建后端、现有 Native/SQLite、Shader/VFX/Timeline。[S3]

更新 Lua/配置/使用既有能力的美术可以不重装；新增未编译 C# API、原生 DLL、引擎能力或不兼容 schema 需要新客户端。窄接口不是恶意 Lua 的完整安全沙箱，只运行受控发布内容。

拟议新增 LuaRuntimeService、LuaWorldContext、LuaSkillScheduler、ContentReleaseDescriptor 和通用文件/资源加载接缝；当前 IResourceService 仅覆盖 World Scene，不能把这些拟议 API 当成已经存在。

<!-- pagebreak -->

## 8. R3 Lua 的真实实践阶段

首周具体实现以七天计划为准：先用 Lua table 状态机承接一条交互，不以通用协程调度器或丰富动画为前置；下述为完整业务实践的后续扩展。

目标是模块、table、闭包、错误处理、协程与 C# 回调寿命。只改等待秒数/文字时 JSON 足够；Lua 必须承担分支和异步结果推进。

1. 在独立验证场景接入候选 xLua，记录 tag/commit、Native 架构/校验、VM 版本、API Compatibility 与构建后端，先通过 Windows x64 Player。优先一致的 Lua 5.3 语法基线，实际 VM 仍需核验。
2. 暴露窄 DTO/动作桥接，配置绑定/回调；目标为 IL2CPP 时验证代码生成、裁剪及 AOT，不用 Editor 成功替代。[S2]
3. 将饮料机或问候步骤迁为 Lua 模块，停用同模式原 C# Runner 的步骤生产；保留 Queue/Executor，防止双重推进。
4. Lua coroutine yield 动作描述，C# scheduler 校验并执行，再把三态结果恢复给 Lua。yield 是协作调度，不是后台线程；取消由宿主停止推进并清实际动作。[S4]
5. 做真实分支，例如失败后说明原因并结束，或冷却中改选观景。注入语法和步骤错误，证明下一次进入仍能工作。

第一版建议一个应用级 LuaEnv，World 拥有上下文、模块引用、协程与订阅。退出先停调度/动作、解绑回调、释放 LuaTable/LuaFunction，再由 Runtime Tick/最终释放处理。Lua GC 不能替代 C# 事件解绑。[S2]

本地重载也只在没有活动 World 的安全点进行：清旧回调和引用、释放环境，再按目标版本重建；不只清 package.loaded 就宣称旧闭包失效。启动失败从已知可用版本重建，不永久保留两个活动环境。

验收：不改 C# 可改变一个受控业务分支；语法错、失败、取消和退出均释放；重复进入的 Lua 回调/上下文计数回基线。C# 超时不能自动抢占任意 Lua 死循环；第一版只接受受控、审核过的脚本。

交付：真实 Lua 交互、故障录像、C#/Lua 生命周期图。面试需解释 table 引用、闭包、pcall/xpcall、协程、绑定生成、双侧 GC；语言规则以 Lua 官方手册为准。[S4]


<!-- pagebreak -->

## 9. R4 YooAsset 与 Lua 联合热更新

首周只做受控源站的 Lua/JSON/短音效 A/B 更新、启动激活和内置 A 回退。本节的整世界资源、进程内安全点切换、签名及公开发布属于后续完整化，不能把首周完成等同全章完成。

目标是同一个客户端从内容 A 更新到 B：一处可见资源变化，加一处真实 Lua 业务分支变化，再演示回退。只在 Editor 改文本或手工覆盖磁盘文件不算远端交付验收。

1. 兼容实验先锁定一个经过 Player 验证的 YooAsset tag/commit 与 xLua 组合，不追随浮动 latest。先处理场景、Shader/VFX/Timeline、音频、Lua 和 Native/SQLite 的实际边界。
2. 桌面壳、登录/错误界面、平台/数据库、Lua Native 与 C# 桥接随客户端发布。首版一个世界内容 Package 即可，标签区分脚本、角色和环境；不预先做五个 Package。
3. 在资源适配层保存并释放对应 YooAsset 句柄，WorldScope 仍拥有世界租约。不能只调用 UnloadSceneAsync 却遗留 YooAsset 引用。扩展当前只含 Scene 的接口，补受控通用文件/资源加载。
4. Lua 首版采用 UTF-8 源码文件，如 .lua.bytes/TextAsset 或选定后端支持的原生文件。先异步下载并预加载脚本字节，再让同步 CustomLoader/require 从缓存取字节；不能在同步 Loader 中临时等待网络。
5. 发布描述至少包含 clientBuild 要求、contentVersion、luaApiVersion、skillSchemaVersion、入口模块及文件摘要。脚本、配置、动画统一为一个兼容发布单元。
6. 不在正在执行动作时替换脚本。当前 World 固定旧内容版本，新包可下载；回桌面并释放旧 World/回调后，再重建 Lua 环境、激活目标版本。初始化失败回到完整的已知可用版本。

发布流程：构建不可变版本目录 → 上传文件 → 校验完整性 → 最后切换版本指针。摘要用于检测损坏，不能代替来源认证；公网用 HTTPS，远端可执行脚本采用受控签名/公钥校验，私钥不进客户端或 Git。

源站先用本机静态服务验证流程，再选择实际可用的 HTTPS 托管；不假设旧服务器仍可用，不自动使用作品集站点作 CDN。资源采购目标为 0 元；托管、流量与模型 API 费用另按实际量记录，不承诺永久免费。

验收矩阵：新装、缓存命中、差异更新、断网/中断重试、404、损坏文件、不兼容版本、启动失败、回滚和离线旧版本。首次无完整缓存时只有随包内容可用；不得凭空宣称世界离线可加载。

保留当前与回退版本依赖，再清缓存；不删正在使用的文件，不用强制 GC 代替句柄释放。交付同一客户端 A/B/回退录像、发布描述、构建报告和故障记录。[S3]

<!-- pagebreak -->

## 10. R5 AI 高层意图与轻量世界记忆

目标是让“帮我买热饮”“去看列车”“在那里休息”进入已有技能，而不是让模型控制每一帧，也不是直接生成任意动作代码。此阶段可以做小型离线协议原型，但不要与 R4 两项高风险集成同时大改。

拟议链路：现有对话入口/ChatTurn → 捕获 SessionSnapshot、WorldScope 与内容/API 版本 → 模型回复和受限意图 → Schema/业务校验 → Lua 技能 → 现有 C# 队列 → 实际结果与反馈。

1. 保留 ConversationService 的单一普通聊天入口、输入去重与身份取消。不要从世界 UI 另开平行模型请求。模型协议须在实际供应商上验证，不能假设一定支持某种工具调用或严格 JSON 模式。
2. 每轮先只接受一个高层 skillId 和有限参数；例如 use_vending + red，不输出对象路径/任意脚本。候选预算为最多 8 步、60 秒，实际按交互调整；长时间等列车改为可取消后台规则，而非阻塞一条超长 Wait。
3. 校验登录身份/版本、World 实例、Interactive 阶段、内容版本、POI 能力、冷却和参数；拒绝重复 RequestId、过期结果及 NaN 等异常数值。
4. 对话轮次在回复解析/意图接收后结束，长动作使用独立 ExecutionId，不长期占普通聊天 FIFO。TurnId、RequestId、ExecutionId 的对应关系进入诊断记录。
5. 初始回复仅表示接受/计划，不断言已完成；动作真实成功/失败/取消后再形成结果反馈。结构化协议只把 reply 文本写入对话，不把原始命令 JSON 当聊天正文。
6. 最小持久化从低频 ActionHistory/访问摘要开始：稳定用户/角色/世界 ID、技能、实际结果、内容版本和耗时。只把成功选择等事实记为偏好；不高频存 Transform，不宣称已做向量长期记忆。

新表按当时实际 schema 分配迁移版本，先备份、副本回归；不要预先写死 v2 与 R0 的迁移冲突。资源回退不等于数据库回退，旧内容必须能读取兼容状态。

验收：正常指令、乱格式、未知 POI、模型超时、动作失败、用户取消、切角色/退世界、重复意图均有确定结果。离线模型样本可复放，API 失败时 R2 手动交互仍可用。

交付：成功与失败各一段实录、请求/意图/动作分离时序图、固定测试集的通过数与延迟/调用成本。简历写“受限意图与可取消执行链”，不能仅因接了模型就写“自主 Agent 全面落地”。

<!-- pagebreak -->

## 11. R6 行为树的启用门槛

不以动画数量或技术关键词作为理由。如果当前需求仍是用户点击后顺序执行一条技能，FSM + 技能流程已经足够；Lua 也能在没有行为树时完成业务实践和热更新。

只有出现以下真实需求，且现有 FSM/流程开始重复堆叠条件，才做 R6：
- 自主观景/观察列车需要周期性复评条件；
- 用户命令能抢占背景行为，完成后决定恢复或重新选择；
- 失败后有明确的替代策略，而不是立即重试同一条动作。

这不是“必须凑够多少状态”的硬门槛。先写场景再决定结构；少量但有抢占/恢复的技能，也可能比大量互不相关动作更需要行为树。

第一版只做 Selector、Sequence、Condition、Action、Cooldown 五类节点和 World 局部黑板；不先做通用可视化编辑器。推荐在既有 Lua 业务层增加决策树，叶节点继续调用同一技能调度器；不同时再写一套 C# 树和 Lua 树。

优先级：退出/身份失效先取消一切；欢迎保持独占并允许明确 Skip；Interactive 后用户命令优先于背景行为。决策树不能越过 ActionQueue 直接移动角色。

定义 Running/Success/Failure 与 Abort：中断必须取消叶节点的真实动作，Cancelled 不能当成功。黑板保存业务 ID、阶段、冷却和请求状态，按 World 清理，避免保留旧 Unity 对象。

验收用三段过程：背景观景被用户买饮料抢占；列车阶段变化触发重新选择；目标不可达时合理退回。记录节点轨迹和中断后的动作终态。如果树没有减少重复条件或没有可解释收益，保留 FSM 并跳过本阶段。

资源成本：可复用 R2 全部动作，无新增美术硬前置；额外成本主要是调度、Abort、调试轨迹和回归。行为树不是让动作自动变丰富的工具。

<!-- pagebreak -->

## 12. R7 性能、发布与求职交付

证据从 R0 持续采集，R7 形成完整交付，不等最后才第一次看 Profiler。

固定 Windows Player、构建后端、硬件、分辨率/质量、图形 API、Git、内容/Lua API 版本。分别测桌面空闲、隐藏、世界、加载和退出；1080p/60 FPS 只能作为待基线确认的候选目标。

至少记录：10 分钟桌面采样、20 次新版世界往返、进入/退出 P50/P95 与样本量、CPU/GPU 帧时间、GC、活跃音源、资源句柄、Lua 回调/模块/上下文及事件订阅。性能前后比较必须同条件；不要只给平均 FPS。

保留 M1 内存事实：重复加载有资源高水位，诊断清理后明显回落。加上 Lua/YooAsset 后重新区分缓存、活动引用和永久保留；不得沿用旧数值证明新版本无泄漏，也不机械要求进程内存归零。

只做一到两项定位清楚的优化，例如桌面无效刷新、脚本桥接分配、未释放句柄或过大资源。项目日志仍保留用户要求的可读 run_log.txt；公开交付另外检查不夹带真实配置、个人运行日志与凭据。

最小发布检查器先检查缺绑定、重复 POI/skillId、缺动作/脚本、版本兼容与资源依赖；复用已有工具，不为做 Editor 面板而先建框架。补充许可证/素材账本和 Native 来源/可重建性记录，无法重建的边界如实说明。

作品集交付：90-120 秒主演示展示桌面 → 站台 → 自然移动/交互 → 返回；另外各一段热更 A/B/回退、模型错误/取消、性能对照。附版本化 Player、复现步骤、架构图、关键决策与限制。

面试叙述围绕问题、取舍和证据：为何 Agent/动画分工；为何 Lua 只管业务；资源更新与逻辑运行怎样分离；如何取消旧请求；为何采用或未采用行为树。没有做过的优化和能力不写成完成。

<!-- pagebreak -->

## 13. 投入控制与下一步实施顺序

首周按一周目标控制范围，长期仍按质量迭代。每个兼容/美术难点先做 4-8 小时的小实验，记录继续、降级或改路线；超预算后重估，不无限搜索素材或同时大改多个基础系统。

| 风险 | 先验证什么 | 降级方式 |
| --- | --- | --- |
| 动画无法良好重定向 | 当前 Avatar、脚位、根节点与循环 | 保留通用动作，不加精细抓取 |
| Root Motion 增加漂移 | 路径、避障、取消与根位移唯一所有者 | 使用调校后的 Agent 驱动 |
| xLua/Native/后端不兼容 | 精确版本、x64、绑定与实际 Player | 暂保留 C# 技能，重选兼容版本；不擅自升级 Unity |
| 资源交付调试困难 | 一个 Package、一个版本、一个真实更新 | 先本地/离线，再静态源站，不并行重写 AI |
| 行为树收益不足 | 抢占、复评、恢复是否真实存在 | 跳过 R6，保留 FSM/流程 |

可投递的停止线：R1 后可展示移动问题定位；R3 后可展示真实 Lua 业务与生命周期；R4 后可展示逻辑/资源联合热更；R5 后形成完整 AI 陪伴闭环。每一条都能独立形成有证据的简历增量，不必等全部阶段才更新作品集。

下一次实施先按七天计划做 xLua Player 兼容、单个 Lua 模块与最小 YooAsset 包，补齐必要身份/取消接缝；本周不做移动优化、扩充动画或行为树。后续再推进 R1/R2。

本计划已解决方向与资源投入决策。保留的显式假设：求职主线仍是 Unity/C# 客户端并补 Lua；具体 JD 未提供，不保证某项技术覆盖特定岗位；桥接/资源库版本需兼容实验确定，服务器和付费投入未选定。

交给后续 AI：先读本计划和 README、架构、接口、M0/M1/M2 移交；复用现有 SessionSnapshot、WorldScope 与队列。每次只落一个可验收子任务，区分现有/拟议 API；记录资源、取消、回退与当前 Player 证据。该规划不自动授权安装、迁移原库、远端发布或实现所有后续功能。

<!-- pagebreak -->

## 14. 事实入口与官方参考

原计划是 [2026-09-21 PDF](../output/pdf/AI_Desktop_Companion_Updated_Plan_2026-09-21.pdf)，本轮核对了用户桌面副本与仓库副本一致。第 7 页是原 M2，第 8 页 M3，第 9 页 M4，第 10 页 M5；新计划保留其交付/取消/回退原则，调整顺序并增加 Lua 与移动成本。

仓库入口：
- [当前架构与 E01-E04](ARCHITECTURE.md)、[接口](API_EVENTS.md)、[脚本索引](SCRIPTS.md)。
- [M0 移交](M0/M0_ARCHITECTURE_AND_HANDOFF_2026-09-30.md)、[M1 验收](M1/M1_IMPLEMENTATION_AND_ACCEPTANCE_2026-10-05.md)、[M2 移交](M2/M2_IMPLEMENTATION_AND_HANDOFF_2026-10-27.md)。
- [动画控制](../Assets/Scripts/Character/World/CharacterAnimationController.cs)、[导航](../Assets/Scripts/Character/World/CharacterNavigator.cs)、[朝向](../Assets/Scripts/Character/World/CharacterLookController.cs)。
- [动作契约](../Assets/Scripts/Application/World/Actions/WorldActionContracts.cs)、[队列](../Assets/Scripts/Application/World/Actions/WorldActionQueue.cs)、[饮料机流程](../Assets/Scripts/Application/World/Actions/VendingInteractionRunner.cs)。
- [场景资源接口](../Assets/Scripts/Application/World/Resource/IResourceService.cs)、[Packages](../Packages/manifest.json)、[Animator](../Assets/Art/Animations/IrohaAnimatorController.controller)。

以下于 2026-11-14 核对。文档支持选型依据，不代表本工程已经通过对应版本实验。

- S1 [Unity 2021.3 动画与导航耦合](https://docs.unity3d.com/2021.3/Documentation/Manual/nav-CouplingAnimationAndNavigation.html)：Agent/动画驱动与漂移权衡。
- S2 [xLua 官方仓库](https://github.com/Tencent/xLua)、[API](https://github.com/Tencent/xLua/blob/master/Assets/XLua/Doc/XLua_API.md)、[FAQ](https://github.com/Tencent/xLua/blob/master/Assets/XLua/Doc/faq.md)：Loader、绑定、回调和环境释放；不要用浮动分支作可重现版本。
- S3 [YooAsset 快速开始](https://www.yooasset.com/docs/guide-editor/QuickStart)、[官方仓库](https://github.com/tuyoogame/YooAsset)：版本兼容起点、资源/原生文件交付与引用计数。
- S4 [Lua 5.3 官方手册](https://www.lua.org/manual/5.3/manual.html)：table、模块、错误处理、协程与 GC；实际 VM 版本以集成记录为准。
- S5 [Adobe Mixamo FAQ](https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html)：用途与服务可用性限制；具体素材仍保留取得凭据。

所有工时、架构新增项、验收目标与阶段建议均为本轮结合仓库和用户约束的工程估算，不是官方保证。完成某阶段后再将其事实同步进 README/简历。
