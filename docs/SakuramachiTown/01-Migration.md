# 01 · 迁移清单与重建

[返回汇报](README.md)

## 目录与所有权

|来源|具体操作|运行时归属|
|---|---|---|
|`E:\unity\素材\场景模型\Sakuramachi_V6_Shops`|复制近景 15 个分区 FBX，中远景各 7 个分区 FBX，266 张 PNG，另保存装配用清单|[场景专用资源](../../Assets/Art/Scenes/SakuramachiTown)|
|原 [3DScene](../../Assets/Scenes/3DScene.unity)|复制独立时间轴、沿用音轨设置及原有循环组件，重绑 V6 车体、道闸和灯罩|新场景 Station clock，原时间轴保持原状|
|原相机跟随特效|从原场景复制樱花层级，引用原有三层 VFX Graph 和高、中配置，改绑新相机|SakuraWeatherRoot 与 Town Presentation|
|原 URP 和天空素材|沿用 URP/VFX Graph 12.1.10。基于项目设置生成两套独立 URP 资源和 Renderer，共用原有云层立方贴图|新场景 Profiles、Lighting 及 Shaders|
|新增|漫游、可移除飞行、七店判定、门外补景、LOD 装配、车门、机械声、材质与轮廓|[独立代码目录](../../Assets/Scripts/Art/SakuramachiTown)|

运行不需要同时打开 3DScene。若另建项目迁出，须连带原有脚本、音频、天气图、配置、天空贴图和管线依赖。只复制一个 .unity 文件会丢引用。

## 新场景是怎样做出来的

1. [TownBuild.Build](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownBuild.cs) 在编辑时单独创建空场景。从 [Placement](../../Assets/Art/Scenes/SakuramachiTown/Editor/Placement.json) 读取分区列表，从 [Look](../../Assets/Art/Scenes/SakuramachiTown/Editor/Look.json) 读取材质、机位、物件原点。米制 Blender 坐标映射到 Unity 为 `(-x,z,-y)`。分区根保留 FBX 导入后的姿态，避免二次偏移。
2. 分区原点容差 2 毫米，单体与代理位置容差 3 毫米。生成时对照 2,070 个单体位置。保留源 Mesh 引用，按材质和物件用途重映射 450 个材质变体。场景内对象独立可改。替换 FBX 层级后新增对象不会自动出现在快照里。
3. 只给近景构建碰撞。按 [LOD1](../../Assets/Art/Scenes/SakuramachiTown/Editor/LOD1.json) 与 [LOD2](../../Assets/Art/Scenes/SakuramachiTown/Editor/LOD2.json) 清单组装 267 组代理。店铺边界、门外补景和室内光单独登记。
4. [TownEnvironment](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownEnvironment.cs) 配置主光、天空、雾、全局 Volume、两套画质、Walker 与检查机位。场景仅有一台主相机和一个 AudioListener。
5. [TownRail](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownRail.cs) 只在构建期临时追加打开原场景读取绑定，复制所需内容后关闭，保存新场景。正式运行时只用序列化引用。

## 日常维护和回退

- 日常查看直接 Play。需要更新时先另存手工修改的场景，再执行 `Tools → Sakuramachi Town → Rebuild scene...`。这会覆盖固定路径的新场景、自动生成的材质和管线配置。已有 Timeline 副本会复用，原时间轴发生变化时须显式比对。已存在的调色 Profile 会复用并更新部分参数。
- 只恢复表面贴图设置可用 `Tools → Sakuramachi Town → Restore surface texture settings`。范围限定在樱町 Textures 目录。若只改单个材质，优先直接改其参数并记录差异。永久改动应同步生成器。
- 更换模型包时统一更新三档模型和 Editor 清单，保留同路径资源的 .meta。不要把 .blend、预览图和临时脚本塞进 Assets。导出根、旋转、灯罩名、门片名改变时先核对生成器。
- 停止 Play 即可重新打开原场景。没有改动桌宠入口、Packages、项目默认 URP、原材质、Build Settings 或原 3DScene。本版还没有与其他场景共享输入、天空、监听器或管线覆盖的仲裁机制，避免在桌宠运行中直接叠加测试。
