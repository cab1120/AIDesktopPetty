# 樱町人口 V2 · 新增内容与维护

打开 [SakuramachiTown.unity](../../Assets/Scenes/SakuramachiTown.unity) 进入 Play。出生点向车站走，左前方的同学在树边聊天。进站后看向候车雨棚，07 号朝轨道看手机，08 号坐在长椅上晃腿。往主街学区段走能遇见 29 号黑发水手服 Jun。

场景只增加一个 [TownPopulation 预制体](../../Assets/Art/Scenes/SakuramachiTown/Crowd/TownPopulation.prefab) 实例。V2 共 29 个新增位置、25 套造型、11 个身份。6 家店、2 个屋台、2 名等餐顾客、7 名行人、12 名其他原地角色。洗衣店仍为自助，余下五个屋台没有安排摊主。D14 单独保留，不计入这 29 人。

## 新增物与用途

|位置|作用|
|---|---|
|[TownPopulation.cs](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Runtime/TownPopulation.cs)|先推进全体位置，再按同一帧的位置算重叠。只读访客和额外角色的位置，场景中分别引用 Walker 与 D14。没有订阅、全局单例、导航或列车控制权。|
|[TownResident.cs](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Runtime/TownResident.cs)|负责单个点位的动作相位、一次招呼、路段计时和淡入淡出。通过角色自己的 Renderer 属性块调透明度。|
|[TownCrowdPlan.json](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Editor/TownCrowdPlan.json) 和 [TownCrowdLayout.cs](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Editor/TownCrowdLayout.cs)|数据文件保存点位、身份、装束、动作、朝向、落地高度、座高、节奏和起始相位。布局工具把平面坐标转成场景坐标，行人的朝向取路段方向。|
|[HumanoidFit.cs](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Editor/HumanoidFit.cs)|通过各自的 Humanoid Avatar 采样主动作。利用变形后的网格计算鞋底或坐姿接触面，根据支撑期脚掌后移速度推算位移，按手掌与头的位置摆手机。|
|[TownCrowdBuilder.cs](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Editor/TownCrowdBuilder.cs)|从配置生成嵌套预制体、右手手机和按点位划分的控制器。只在编辑器里执行，保留原模型隐藏部件、衣装和脸部形态。|
|[TownCrowdMaterials.cs](../../Assets/Scripts/Art/SakuramachiTown/Crowd/Editor/TownCrowdMaterials.cs) 和 [TownCrowd.shader](../../Assets/Art/Scenes/SakuramachiTown/Crowd/Shaders/TownCrowd.shader)|按来源分组转换并共享材质，保留贴图、透明和裁切。处理冷阴影、暖日照、室内补光、头发边光与肤色。颜色、深度、法线、投影共同使用可见度。|
|[Materials](../../Assets/Art/Scenes/SakuramachiTown/Crowd/Materials)|105 份角色材质和手机外壳、屏幕、镜头 3 份材质。控制器和材质均由预制体直接引用，运行时不按目录搜索。|
|[TownCrowd 控制器](../../Assets/Art/Animation/Controllers/TownCrowd)|Town_01 至 Town_29。Activity 为主动作，按需添加 Breathing、Greeting 和 Repeat。非循环的玩手机通过两个状态交叠，避免末帧定格。|
|[模型](../../Assets/Art/Models/NPC) 与 [动作](../../Assets/Art/Animation)|从本地 NPC 素材分支按引用关系导入 25 个角色预制体、18 个模型 FBX、107 份原材质、75 张贴图、19 个新增动作文件及两份随附说明。复用既有呼吸片和来源骨架。保留来源 GUID，不修改 D14 资源。|

## 行为与可调参数

- 迎客半径默认 3.1 米，要求位于店员正面、同一高度范围。招呼播放一次便回到常态。退到 3.55 米以外或离开该楼层重新解锁。角色转身或在柜台边小幅移动不会反复触发。没有对话、交易或任务依赖。
- 行人使用原地步行，Animator 不写根位移。外层锚点匀速走到路段终点，最后 1.15 秒渐隐，隐藏 3 秒，然后从起点边走边渐显。不同角色的起始相位和步速有差别。
- 行人不带 Collider。与 Walker、D14 或其他人接近到 0.94 米内逐渐虚化，0.28 米内趋于完全隐藏，分开后恢复。不同高度的角色不触发。路线淡出和重叠淡出取较小可见度，重叠不会改动行走时钟。
- 座高以椅面相对地面的高度填写。地坐填 0，站立填负值。坐姿网格随姿势更新包围盒，避免裁掉头发和脸。Uyoo 按 1.13 倍等比放大以适应柜台。各角色继续使用自己的 Humanoid Avatar，没有重写模型或原片。
- 本轮针对肤色和衣服偏灰，分别把皮肤暖色补光、服装饱和度和阴影补光做成材质参数 `_SkinWarmth`、`_ClothChroma`、`_ShadeFill`。默认值为 0.8、1.32 和 0.78。白色衣装另做亮部压缩，不调整场景后处理。
- 07 略向西移以避柱，10 移出花坛，21 和 23 让出柜台正面。Haruka 的不同套装归为一个身份，Jun 按发色识别。复用按远区布置，未加入全镇动态去重。

## 逐点清单

以下坐标按世界 X、Z 排列，完整高度、角度、动画资源路径见配置。箭头表示固定行走方向。

|编号|地点|模型|动作|位置|
|---|---|---|---|---|
|01|便利店|Uyoo_1.023|呼吸 · 挥手|32.45, 12.8|
|02|茶室|GimoZard|呼吸 · 摊手|-37.62, 30.65|
|03|药妆店|角色17|呼吸 · 应答|-54, 8.31|
|04|八百屋|Jun_ApronShorts_Blond|呼吸 · 应答|-42.1, 8.34|
|05|居酒屋|Jun_ApronJeans_Black|候客 / 呼吸 · 摊手|42.18, 10.1|
|06|自行车店|角色16|看手 / 呼吸 · 挥手|10.99, 56.98|
|07|站台候车区|Haruka_Uniform_C|手机|18.3, -12.3|
|08|站台长椅|Jun_Knit_Gaming|晃腿|10, -13.06|
|09|樱树下 · 讲述|角色02|健谈|3.12, 16.6|
|10|樱树下 · 倾听|角色09|交谈|2.15, 17.13|
|11|便利店外横街|Jun_Sailor_Blond|走|20.5, 17.1 → 33.5, 17.1|
|12|主街 · 花店侧|Jun_HoodUpShorts_Black|走|3.78, 45 → 3.78, 30|
|13|灯笼巷|Haruka_Tshirt_B|走|18.8, 46 → 18.8, 30|
|14|自行车店对街|Jun_TeeJeans_Gaming|走|-3.8, 58.5 → -3.8, 71.5|
|15|公园长椅|Jun_TeeJeans_Blond|坐聊|38, -39|
|16|公园树下|角色16|抱臂|37.32, -37.7|
|17|神社绘马架|角色04|思考 / 呼吸|83.13, -59|
|18|后山草坡|Jun_TeeShorts_Black|鸭坐|9.5, -102.6|
|19|山顶观景台|Haruka_Tshirt_A|发呆|-3, -104|
|20|桥头屋台 · 一号|Jun_ApronJeans_Gaming|讲解 · 挥手|-109.25, 68|
|21|屋台前 · 点单|角色04|交谈|-107.42, 68.92|
|22|桥头屋台 · 二号|Jun_ApronShorts_Black|交谈 · 摊手|-109.25, 88.29|
|23|屋台前 · 等餐|角色02|交叉腿 / 呼吸|-107.2, 87.54|
|24|屋台外步道|Haruka_Tshirt_C|走|-104.72, 43 → -104.72, 57|
|25|对岸散步道|Jun_HoodUpJeans_Blond|走|-75.28, 41.3 → -75.28, 57.1|
|26|铁路桥观景处|角色09|张望 / 呼吸|-76, 23|
|27|静园河畔长椅|Jun_HoodieShorts_Black|看脚|-106.62, -24|
|28|赏樱草地|Jun_TeeShorts_Gaming|侧坐|-115, 15|
|29|主街 · 学区段|Jun_Sailor_Black|走|-3.8, 108 → -3.8, 92|

## 修改与扩展

在分配文件中复制相近的行，使用新的唯一编号和独立模型路径。模型需有有效的 Humanoid Avatar 和受支持的原材质。保持预制体根节点的单位缩放，移动路线用不同的起点和终点，原地角色两点相同。从 Unity 菜单选择 `Tools/Sakuramachi/Crowd/Rebuild population prefab`。这会重建人群预制体并更新相应控制器，手工调整应先写入配置或生成器。普通 Play 无需执行该操作。

新增区域需要复测局部地面、椅面、柜台朝向与通行间距。新路线若跨台阶或斜坡，需要扩展当前等高直线采样。当前不采用寻路避障。布置和控制器没有依赖桌宠会话、POI、聊天、LLM 或联网模块。
