# 05 · 从第一棵树开始学 Unity LOD

[返回汇报](README.md) · 适用 Unity 2021.3 · 可独立阅读

LOD 是 Level of Detail，即细节层级。一棵树近看时能占半个屏幕，花瓣和细枝看得清。远看时只剩几十个像素，画出每朵花的成本还在，观众却看不出差异。LOD 让同一位置在不同观察条件下使用复杂度不同的模型。

## 第一步，亲眼看三个版本

1. 在 Unity Project 搜索框输入 `t:Scene SakuramachiTown`，打开 [独立场景](../../Assets/Scenes/SakuramachiTown.unity)，按 Play，再点一下 Game 视图。
2. 按 F1 打开信息面板。初始显示 High、Auto。反复按 F4 到第十个机位，即山坡樱花道。F4 会进入调试飞行。
3. 保持不动。按 F3 一次强制 0，再按一次是 1，再一次是 2，第四次回到 Auto。看树冠边缘、枝条、叶片的变化。全地图强制最高档开销大，短时间对照即可。
4. 恢复 Auto，WASD 逐渐远离一棵树，Q/E 降升。再按 F2 试性能档。按 R 回到地面。若走入店里，强制远档也可能保留货架，这是近店保护。
5. 关闭 Play。F1、F3、F4 和飞行调试只在 Editor 或开发构建里启用。

|LOD 0 近景|LOD 1 中景|LOD 2 远景|
|---|---|---|
|![近](images/Comparison0.png)|![中](images/Comparison1.png)|![远](images/Comparison2.png)|

三张图故意在近距离强制换档，让差异容易观察。正常玩家走到树下时应看到近景。

## 第二步，分清三个概念

- Mesh 提供形状。美术或减面工具提前制作三份复杂度不同的几何体，三者尺寸、根节点和方向必须一致。
- Renderer 负责把模型画出来。一棵树可能分成树干、树冠和花片等多个 MeshRenderer，它们要成组切换。
- LOD Group 负责选择当前绘制哪一组。它以物体在屏幕上占的相对高度为重要依据，同样远的大楼和花盆可以处于不同档。视场角、包围范围和全局 LOD Bias 也会影响切换。可对照 [Unity 2021.3 的 LOD Group 手册](https://docs.unity3d.com/2021.3/Documentation/Manual/class-LODGroup.html)。

LOD Group 不会自动减面，也不会卸载贴图、停用逻辑或降低碰撞复杂度。把同一份高精度网格复制三遍即使能切换，也省不下多少几何绘制成本。

## 第三步，空场景里手动搭一棵练习树

1. 在临时场景中创建空对象 TrialTree，Transform 菜单选择 Reset。下面再建 Near、Middle、Far 三个空子节点，都 Reset。不要直接改交付场景里的批量配置。
2. 可以用同样高度的圆柱当树干，分别放 5 个、2 个、1 个球组成三种树冠。取消练习物体自带的多余碰撞。三棵树重叠在同一位置，暂时看起来穿插是正常的。
3. 选 TrialTree，Inspector → Add Component → LOD Group。保留 LOD 0、1、2 三档。每个分支处于激活状态。
4. 逐档点击彩条，将对应分支下**所有实际绘制的物体**拖到 Renderers 区域。一档只放一份树干和相应的树冠。不要把同一个 Renderer 放进多档。
5. 先拖近景的右侧分界到 28%，再设中景下限为 9%，远景下限 0%。最后一段 Culled 表示低于阈值后整棵树不画。本项目保留远景轮廓。
6. 点 Recalculate Bounds，拖 Inspector 中的相机小图标，或在 Scene 视图中缓慢拉远。树根不应跳动，同一时间只看到一档。先使用 Fade Mode = None。Cross Fade 需要额外的 Shader 过渡逻辑，过渡期间可能同时画两档。
7. 给树根添加一份独立的树干胶囊碰撞。人物离开后，即使近景不再绘制，碰撞也应稳定存在。

## 第四步，读懂樱町实际数值

|类别|个数|近景下限|中景下限|远景下限|
|---|---:|---:|---:|---:|
|树木|252|28%|9%|0%|
|稻田|8|32%|10%|0%|
|店铺|7|20%|6.5%|0%|

按偏置 1 理解，一棵树占屏高约 15% 时落在中档。高画质使用 1.18，倾向于更久保留细节。性能档为 0.74，倾向更早简化。相机在距店铺包围盒 4 米内时强制近景，离开到 6 米才恢复。这段差值可防止站在门口左右晃动时反复切换。

Unity 读取 267 组网格子网格索引，分别得到 **4,307,703、368,848、87,932** 个三角形。这是把这批物件分别全部切到同一档的几何合计。全镇还有不参与切换的车、站台、桥、道路和其他建筑。实际帧内还会有视锥剔除和多种档位，不能据此直接计算 FPS。

## 第五步，用 C# 自动配置

在练习项目创建 TrialTreeLOD.cs，粘贴以下代码，挂在 TrialTree 上。在 Inspector 里把三个分支拖给对应字段，在组件菜单点 Build trial LOD。当前樱町已完成批量配置，无需重复添加该脚本。

```csharp
using UnityEngine;

[RequireComponent(typeof(LODGroup))]
public class TrialTreeLOD : MonoBehaviour
{
    public Transform nearView, middleView, farView;

    [ContextMenu("Build trial LOD")]
    void Build()
    {
        if (!nearView || !middleView || !farView) return;
        var group = GetComponent<LODGroup>();
        var levels = new[] {
            new LOD(.28f, nearView.GetComponentsInChildren<Renderer>(true)),
            new LOD(.09f, middleView.GetComponentsInChildren<Renderer>(true)),
            new LOD(0f, farView.GetComponentsInChildren<Renderer>(true))
        };
        group.SetLODs(levels);
        group.RecalculateBounds();
        group.ForceLOD(-1);
    }
}
```

`GetComponentsInChildren` 收集各分支的绘制组件，`SetLODs` 一次写入所有层级。换过模型或尺寸后重新计算 Bounds。`ForceLOD(1)` 可以强制中档，0 或 2 分别为近、远。传 -1 恢复自动选择。不要每帧重建列表。

### 如何从一棵扩展到 267 组

[实际构建代码](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownBuild.cs) 中搜索 `AssembleLOD`。

1. 打开 [中档清单](../../Assets/Art/Scenes/SakuramachiTown/Editor/LOD1.json) 与 [远档清单](../../Assets/Art/Scenes/SakuramachiTown/Editor/LOD2.json)，按分区、单体名配对。15 个近景分区中，7 个包含本批可替代物件。
2. 先取原物件下的 Renderer，再把两份代理保留世界姿态挂到原父节点，改名 View_1、View_2。如果反过来收集，近景列表会把两档代理也包含进去。位置不匹配超过约 3 毫米会中断构建。
3. 按类别填阈值，调用 RecalculateBounds。移动父节点后，三档跟着一起走。[运行时控制](../../Assets/Scripts/Art/SakuramachiTown/Runtime/TownPresentation.cs) 处理强制档、室内保护和偏置。
4. 增加新类别时准备真正简化的网格、补全两档清单，再同步数量断言、类别阈值和验收脚本。不要把整座镇作为单一 LOD Group，否则玩家进入任意一条街时都可能让整座镇保持近景。

## 第六步，何时装插件、怎么装

本项目已有中远档 FBX，Unity 内置 LOD Group 就够用。本次没有装任何减面插件。只有手上只剩高模而且手工做代理成本高时，才考虑自动简化工具。选择前确认兼容 2021.3、许可适合项目、能保留 UV、材质槽、硬边、透明叶片和枢轴。

1. 建同版本空项目试装，保存安装前的 Packages/manifest.json 和 packages-lock.json。
2. 作者提供 UPM Git 地址时，先安装 Git 并重启 Unity。Window → Package Manager → 左上角加号 → Add package from git URL，粘贴作者给出的包地址和兼容版本，点击 Add。普通产品网页不能直接作为包地址。见 [Unity 2021.3 安装说明](https://docs.unity3d.com/2021.3/Documentation/Manual/upm-ui-giturl.html)。
3. 若是 Asset Store 工具，登录后到 Package Manager 的 My Assets 选择已拥有的资源，Download、Import，检查导入清单。只有 .unitypackage 时用 Assets → Import Package → Custom Package。不要顺手覆盖项目设置或导入无关的示例场景。
4. 在原网格的副本上试两轮简化。工具按钮会因产品不同而变化。可先试保留四分之一和十分之一面数，再按外观调整。检查门洞、窗框、树叶、材质和根位置。输出两份新 Mesh 后按第三步或第五步装配。
5. UPM 包通过 Package Manager 的 Remove 卸载。导入到 Assets 的工具按安装清单和版本控制回退。若工具只在导出时需要，确认移除后网格仍能独立显示。

## 第七步，如何知道优化有用

固定机位、分辨率、时间段。先只动 F3 看单项，再按 F2 看整档。Game 的 Stats 看 Tris、Batches 和 SetPass。Window → Analysis → Frame Debugger 检查是否同一物件同时画了三档，留意阴影 Pass 也会提交。Profiler 分开看 CPU Timeline、Rendering 和 GPU。等 Shader 预热后记录中位耗时和较慢的第 95 百分位。

|现象|优先检查|
|---|---|
|近处太简陋|F3 是否锁档、Bounds 是否过小、FOV 和偏置|
|换档时跳位置|三个根节点的缩放、方向、世界位置是否一致|
|树叶远处消失|透明裁剪、Mip 覆盖率、最后的剔除阈值|
|面数降了仍卡|CPU 提交、材质槽、阴影、透明叠加和全屏效果|
|显存没明显下降|LOD 仍持有三档资源，另评估分区加载和卸载|

最后对照 [验收记录](07-Checks.md)。本次只测了 Editor 离屏路径，Windows Player 还要按实际硬件与分辨率复测。
