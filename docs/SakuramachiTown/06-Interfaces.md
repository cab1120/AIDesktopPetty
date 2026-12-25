# 06 · 独立系统与后续接入

[返回汇报](README.md)

## 现在可以直接使用

|系统|由谁驱动|当前实际接口|直接 Play 是否要另接|
|---|---|---|---|
|步行与回位|[TownWalker](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownWalker.cs)|`ReturnHome()`、`Walk(Vector2, bool, float)`、`InFlight`|不需要|
|飞行与检查机位|TownFlyDebug|调用 Walker 的 `FreeCamera(bool)` 和 `Frame(Transform)`|不需要，可禁用|
|列车、杆、灯、声音|PlayableDirector 与 SakuramachiSceneLoop|读 `director.time`、`NormalizedSpeed`，绑定检查 `ValidateBindings(out string)`|不需要|
|门开度|[TownDoorPose](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownDoorPose.cs)|读 `Amount`，用静态 `Opening(double)` 预测开度|不需要|
|质量、店铺与 LOD|[TownPresentation](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownPresentation.cs)|`SetPerformance(bool)`、`ForceLevel(int)`、`Interior`、`Density`、`ForcedLevel`|不需要|
|天气|SakuraWeatherController|`SetTargetCamera(Camera)`、`SetProfile(SakuraWeatherProfile)`|新场景自己绑定|

现有方法是直接调用或读取的入口。没有额外实现跨场景事件总线、配置持久化、正式角色、商店交易、NPC 或乘车。

## 三个可直接复用的接法

```csharp
// 以下代码放在持有对应场景引用的组件中，在主线程执行。
presentation.SetPerformance(true);       // 设置界面选择性能档
presentation.ForceLevel(-1);             // 退出调试锁档
float amount = doors.Amount;             // UI 展示当前开度
string room = presentation.Interior;    // 户外为 null
```

- **设置界面**可以通过 SetPerformance 切档，由设置系统另外保存用户偏好，加载完成后再应用。当前每次独立播放按场景中的默认档开始。
- **广播或站台 UI**可以只读导演时间与门开度。如果检测从关闭到打开，应处理循环回零、暂停和跳播。显示开度不会提供可上车权限。
- **商店提示**可以读 Interior。该值是镜头所在区域，飞行时也会改变。不能用它授权购买或交互。正式玩法应另做角色距离、朝向、当前世界和交互状态校验。

## 后续设计建议，以下接口尚未实现

|方向|建议接口|接入前要解决的问题|
|---|---|---|
|角色和镜头|`ITownViewBinding.Bind(Camera)` 与 `Unbind()`|统一切换 TownPresentation.view、原天气控制器和监听器，停用独立 Walker 的输入及光标操作|
|正式铁路订阅|`IRailStatus.Read()` 返回轮次、秒数、速度、开度|只读现有时钟，站台广播、欢迎演出和 UI 不再独立控制车身|
|商店区域|`IShopPresence.Changed(previousId, nextId)`|以稳定店铺 ID 适配当前名称，分开玩家位置和镜头位置，退出场景解除订阅|
|统一设置|`ITownQuality.Apply(preset)`|定义谁拥有项目级管线、LOD 偏置和全局 Shader 参数，避免两个场景相互覆盖|
|资源分区|`ITownZoneLease.Release()`|先测峰值内存、切换卡顿和 CPU，再考虑场景分区、异步加载与释放|

## 如需回接桌宠

1. 保留当前 [M1 世界入口](../M1/M1_IMPLEMENTATION_AND_ACCEPTANCE_2026-10-05.md) 和 [M2 体验生命周期](../M2/M2_IMPLEMENTATION_AND_HANDOFF_2026-10-27.md)。通过 WorldCoordinator 和现有资源服务加载。需要正式确定 Build Settings、WorldDefinition、唯一 WorldRuntimeBindings 以及场景激活时机。
2. 先把独立启动逻辑改为显式激活。Validate 阶段只检查，提交当前 WorldScope 后才启动铁路、镜头、输入、天气与画质。新场景当前会自行 Start，不能直接和桌宠叠加。
3. 沿用 Navigator、LookController、AnimationController 各自的控制权。按正式角色尺寸重建并验证 NavMesh，给七店及站台登记稳定 POI。欢迎结束或跳过进入 Interactive 后才接动作队列，跳过欢迎不改铁路时间。
4. 退出时先停输入、镜头、监听器和特效，解除订阅，取消动作并清 POI。恢复管线、LOD、天空和桌面状态后释放当前 Scope。失败与重试沿用原世界规则。
5. 重测重复往返、取消、切换身份及释放失败场景。此次独立场景的通过结果不能替代原世界的回归测试。
