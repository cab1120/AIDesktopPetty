# D 版角色 · Unity 渲染与试装

角色目录为 `Assets/Art/Models/Daps15/`。当前目标环境是 Windows 编辑器 Unity 2021.3.21f1c1、URP 12.1.10、Gamma 色彩空间。以下路径以该角色目录为起点，标明 `Assets/` 或 `Library/` 的路径从工程根目录起算。

本轮只更新角色和独立预览。游戏仍沿用原角色、场景入口与构建设置。新角色尚未接入会话、导航、兴趣点或道具交互。

## 渲染 v03 · 樱町动态复核

v03 沿用 v02 的资源和开关。本次只在 Shaders/Atelier.hlsl 内收紧上部发束的碎光、调整背光棉布对环境色的响应，在 Shaders/D14.shader 内局部降低鼻梁和鼻尖的接触影补偿。头发原本的掠射角受光逻辑保留。原始材质参数不需要重新配置。

樱町已用真实 Play Mode 测过待机、步行、转头和马尾。测试使用临时取景、位移和头颈转向，未保存到游戏。录制使用 1080p、固定 30 fps。独立的编辑器测速关闭录制和垂直同步，包含场景、天气、动画与角色绘制成本。它不代表独立 Player 或单独 GPU 的性能。

## 沿用的发流和逆光设置

模型和 27 份材质均沿用 v01。头发在 Unity 导入阶段由 Editor/HairFlow.cs 为 D14Hair 增加第 4 组 UV 数据，着色器用它还原宽束受光方向与发流。UV0、面部坐标、既有骨链、形态键和原 FBX 未重写。重新导入需保留完整的 Editor 与 Shaders 文件夹。

**调发丝。** 先复制 M_Hair。Surface detail 控制细股亮片与纹理，Grazing light 控制掠射补光，Contour 控制细线。三者默认值都是 1。调整后恢复为 1 即可回到本轮默认值。发束受光与原有的蓝紫色底图共同工作。

**看樱町。** HIGH 使用 Town Spring、场景描边与接触阴影。角色自带的 D15Light 上有 Soften Town Contact 开关，默认打开。在启用后处理的 Town Spring 基础游戏相机中，角色会在不透明物体接触阴影之后，依据相等深度，把部分原始着色覆盖回额发、脸部、上胸与白 T 等区域，缓和双重压暗。关掉即可核对同一姿势的差别。场景的光源和渲染资产不变。该功能会增加目标部位的绘制开销，ECO 及常规试光不调度该补偿。若替换渲染管线、改名或调整后处理顺序，请重新验证。

**批处理回读。** 用 Daps15.ArtChecks.Release 复验现有 Prefab，保留手调材质并导出角色包，再回放原工程动作。执行时不带 -quit。TownHigh 系列和 TownEco 系列均从原场景取景，临时应用该场景绑定的两档管线和相机参数。TownHighRawFace 与 TownHighRaw 仅关闭上述补偿，供定位重叠阴影。TownHairNoInk 与 TownHairFlat 分别检查头发去描边、关闭细节和掠射光。均为静态取样。实际游戏运动与设备帧率需另测。

**回退。** 在单独的项目副本中导入上轮 v02 包可查看原版。回退本次画面时只需把 Shaders/Atelier.hlsl 和 Shaders/D14.shader 恢复为上轮版本，保留已有 .meta。切勿把两个同 GUID 的版本并列导入同一工程。

## 先看效果

1. **独立摄影棚**　退出 Play 模式，打开 `Tools → DAPS 15 → 角色试光 · 独立摄影棚`。切换斜前、正面和全身，拖动帧号或播放，旋转主光观察脸影和材质反光。点「归位」恢复当前机位的帧号和 41° 主光。棚景在编辑器临时场景中生成，导出当前帧到 `Library/Daps15QA/`。
2. **原动作与变形**　打开 [Follow.unity](Follow.unity) 后播放，或使用 `Tools → DAPS 15 → 2  Open motion demo`。演示读取 [P13 动作采样](Data/D14Sample.json)，覆盖第 481–944 帧，共 464 帧，主骨以 24 帧每秒采样，表情与辅助骨实时更新。
3. **樱町试装**　仅限 AIDesktopPetty。单独打开 `Assets/Scenes/SakuramachiTown.unity`，选择 `Tools → DAPS 15 → 樱町 · 放置角色预览`，再进入 Play。角色按 Home 和地面定位，使用项目原动作控制器。退出 Play 后撤销放置，或关闭场景并放弃本次预览改动。

| 摄影棚默认出图 | 帧号 | 核对重点 |
| --- | --- | --- |
| Hero.png · 1536 × 1920 | 550 | 斜前半身。此机位在第 550 帧附近渐入最多 3.4° 的抬头和 0.17 的 LookUp，供展示视线使用 |
| Portrait.png · 1440 × 1600 | 481 | 正面闭口、眼神、额前刘海和脸部受光 |
| StudioFull.png · 1344 × 2016 | 490 | 全身轮廓、鞋底和地面投影。摄影棚另有随脚移动的接触暗影 |

摄影棚对当前姿势做临时网格快照，未改写动画。动作精度请在 Follow 或实际控制器中复查。

## 资源与材质

- [D14.prefab](D14.prefab) 是实例化入口。[D14.fbx](D14.fbx) 保留原 74 骨、54 个人形槽和 193 个形态键。Unity 导入时为左右领片、右门襟及左肩带追加 4 个修正键，共 197 个。保留自身 Avatar，关闭 Apply Root Motion 和网格 Read/Write。
- [Materials](Materials/) 的 27 个材质使用 `Daps15/InkCotton`。[D14.shader](Shaders/D14.shader) 管理轮廓、正向受光、阴影投射、深度和深度法线。[Atelier.hlsl](Shaders/Atelier.hlsl) 区分肌肤、发束分区光影、针织与罗纹、棉布、裙褶、皮革、金银配件和耳尾毛簇。
- 比较材质时保持镜头和光向一致，先复制目标材质再调参。`Atelier shading` 可切换着色分支。`Local depth`、`Grazing light`、`Surface detail`、`Contour` 分别控制局部遮蔽、掠射光、表面细节和轮廓。切换至 Linear 或启用 SSAO、额外描边等后处理后，需要重新核对肤色、深色衣料和发缘。
- [Textures](Textures/) 中的 `D15FaceSDF.png` 依据本角色脸部 UV0 重烘，尺寸为 1024²。R/G 对应角色右侧和左侧的起影阈值，B 表示起伏，A 表示鼻影。`Fringe.png` 是由静置刘海投影生成的 512² 接触遮罩。两张图都关闭 sRGB、透明边缘处理和有损压缩。若修改脸型、UV 或法线，请重烘专属 SDF。改变刘海后重建 Fringe。
- [Editor](Editor/) 内的导入器将静置位置写入 UV 第三通道，并烘焙局部遮蔽到顶点色。请保留这些数据和目录结构。导入独立 URP 工程时完整导入 `D-Atelier-URP.unitypackage`，等脚本编译完成即可打开 Follow。原项目地图与控制器须另行提供。

## 动作与脚本顺序

1. 主骨由 Animator 或 `D14SamplePlayer` 单独驱动。使用现有 `Assets/Art/Animations/IrohaAnimatorController.controller` 时，设 `Speed` 为 0 待机或 1 步行，`ActionPlaybackSpeed` 为 1。世界移动由外部控制，座椅和手持饮料仍需对位。
2. [D15Ground](Runtime/D15Ground.cs) 识别 Iroha 及其覆盖控制器。自定义同类控制器可填入 Controller。仅在 Base Layer 的 Locomotion、Stretch、Sit、BuyDrink、BuyDrinkRed 中修正髋高、袖身和衣领。跳跃或自定义脚部 IK 时可关闭 `matchIroha`。精确抓取时可将 `clearanceDegrees` 设为 0 停用手臂让位。
3. [D14Expression](Runtime/D14Expression.cs) 在 LateUpdate 处理表情和关节补偿。令 `face.Blink = 1f` 闭眼，`face.AA = .6f` 混入口型，`face.ResetControls()` 恢复平静闭口。[D15Light](Runtime/D15Light.cs) 按头骨朝向更新双向脸影。
4. [D14Motion](Runtime/D14Motion.cs) 最后驱动 15 根辅助骨。手动调用 `Step(dt)` 前关闭 `autoSimulate`。传送或大幅切换姿势后调用 `ResetMotion()`。同一骨链只启用一个求解器。

## 重建与复测

先保存工程并备份手调材质。导入期键缺失时运行端会跳过相应写入，此时可能发生衣片穿插。恢复 Editor 目录并等待编译，再用 `Tools → DAPS 15 → Reimport D14 Humanoid` 重建人形映射和导入数据。`1  Build and verify` 会重新导入 FBX、生成 Fringe、重置材质参数、覆盖 Prefab 并校验。

Unity 批处理可用以下 `-executeMethod` 入口。输出位于 `Library/Daps15QA/`，同名结果会覆盖。

- `Daps15.LookStudio.Render` 生成摄影棚三张默认图。
- `Daps15.D14Delivery.Package` 在原项目重建角色、演示场景和 URP 包，临时打开樱町取景并生成棚拍图。
- `Daps15.D14Delivery.VerifyProject` 在原项目回放演示并测试项目控制器。使用 `Daps15.D14Delivery.All` 可先打包再验证。两项播放验证都等程序自行退出，勿带 `-quit`。

编辑器回放仅验证已测场景和动作。Windows Player 性能、完整游戏交互及其他渲染配置应分别验收。
