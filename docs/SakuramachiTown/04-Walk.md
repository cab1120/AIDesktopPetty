# 04 · 步行、调试飞行与花瓣

[返回汇报](README.md) · [场景装配](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownEnvironment.cs)

## 哪个脚本负责什么

[步行控制器](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownWalker.cs) 用 CharacterController.Move，半径 0.28 米，高 1.76 米，视点高 1.60 米，台阶上限 0.28 米，速度 3.8 米/秒。左 Shift 加速。垂直速度由重力与贴地状态更新，跌出模型时有回出生点保护。WASD 移动、鼠标转向、Esc 释放、左键重新锁定、R 回原点。单独测试无需 NavMesh。

[飞行组件](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownFlyDebug.cs) 只在 Editor 或 Development Build 接受调试输入。F 切换，Q/E 下降和上升，左 Shift 快飞，F4 进入飞行并切换机位。飞行期间禁用步行碰撞，退出时回出生点，避免从墙里或高空直接恢复碰撞。

**正式游玩关闭飞行**：在 Walker 上禁用或移除 TownFlyDebug。保留 TownWalker、CharacterController 和子相机。非开发构建没有飞行键。当前生成器重建场景时会重新挂上调试组件，若以后不再需要机位，可同时移除构建器的 Review points 部分。不要把整台相机随调试组件一起删除。

## 碰撞设计与实际限制

只给近景需要步行接触的网格生成碰撞。树干使用胶囊，花片、门帘、部分装饰小件和线缆跳过。代理不再生成第二套碰撞。房屋不是整栋填实，店内主要接触面按实际网格处理。

一个合并网格可能包含几排分开的货架。第一轮给大型室内组合件套了整体 BoxCollider，结果八百屋 InMarket 和居酒屋 InKitchen 连过道也封了。按实际网格处理后，[ShopPaths](../../Assets/Art/Scenes/SakuramachiTown/Editor/ShopPaths.json) 的 37 段指定路线通过。这个结果只覆盖当前控制器尺寸和指定路线。替换成正式角色后仍要验证肩宽、门槛、转身及柜后区域。

## 室内外特效

原 [SakuraWeatherController](../../Assets/Dev/SakuraWeather/Runtime/Scripts/Controllers/SakuraWeatherController.cs) 继续更新相机参数。用 `SetTargetCamera` 绑定 Town Camera，用 `SetProfile` 设置高或中配置，保留 Background、Midground、Foreground 顺序。[TownPresentation](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownPresentation.cs) 在 LateUpdate 调整店铺附近的可见效果。

1. 计算相机到七个室内包围盒的最近距离。进入 1.4 米范围后降低三层的 SpawnRate、PetalSizeMin 和 PetalSizeMax。权重每秒最多变化 3，归零时清空旧粒子并停止，出店恢复播放。
2. 店外另设 Outdoor drift 小范围粒子带。接近 2 米时启动，离开 2.5 米停止并清理。窗外可见的是独立局部补景。窗框、玻璃没有逐粒子碰撞，贴着外墙走也可能有局部衰减。
3. 店铺 LOD 用同一房间边界。靠近 4 米锁近景，离开 6 米才释放。这与室内花瓣权重的阈值独立。
4. F1 看当前室内名称、相机花瓣权重、画质和强制档。权重只代表配置比例，存活粒子数还和寿命、上一次切档时间有关。

V6 店铺沿世界轴排布，已按朝向交换自行车店包围盒的宽深。若手动移店，须同步房间 Bounds 和粒子带。将来若允许任意旋转，建议在本地坐标求最近距离。

![灯笼巷实拍](images/31_Roji.png)
