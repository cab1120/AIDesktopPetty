# 07 · 验收记录与复测

[返回汇报](README.md) · [测试脚本](../../Assets/Scripts/Art/SakuramachiTown/Editor/TownTest.cs) · [离线画面对照](Compare.html)

## 测试环境与结论

Unity 2021.3.21f1c1，Windows，Direct3D 11，NVIDIA GeForce RTX 4060 Laptop GPU。最后一轮用 TownBuild.Play 直接打开已保存的 SakuramachiTown.unity，进入 Editor Play Mode。`TOWN PLAY RESULT 0`。以下是该场景的结果，不推断桌宠世界或 Windows Player 也通过。

|项目|实际证据|
|---|---|
|资源|重建核对 2,070 个单体位置，生成 450 个材质变体。检查 267 个 LODGroup，每组 3 档，每档都有有效 Renderer|
|启动|主相机正确，唯一监听器启用，Director 自动播放，三层原 VFX 有效|
|步行|从 (0, 0.28, 27) 前进至 (0, 0.10, 24.15)，关闭飞行后恢复控制器|
|铁路|19 个时间采样，覆盖 0、3、5、10、15、20、20.5、21.25、22、23、25、32、33、34、35、40、45、179.99 和回零|
|门与边界|21.25 和 33 秒开度均 0.5，22–32 秒开度 1，仅四片站台门移动。24 秒向门步行，停止于约 (3.03, 1.01, -6.93)|
|音频|四段原片段起点为 0、20、7、27 秒，滑门为 20.5、32 秒。六个片段、轨道绑定、行驶声音源与录音均存在|
|店铺|下表 37 段通过。另将相机逐店移至中心，三层相机发射率归零、门外补景播放、店铺近档锁定。回到室外权重恢复 1|
|渲染|保存 21 个机位、三档强制 LOD 及两档画质截图。执行空白帧检查，另检查主街、便利店、站台、樱花道、农田等画面|
|画质|高档 → 性能 → 高档，检查实际运行的管线资源。高档三层发射率 100/50/5，性能档 70/35/4|

## 行走明细

由 [ShopPaths](../../Assets/Art/Scenes/SakuramachiTown/Editor/ShopPaths.json) 转换局部坐标。测试从各店路径入口开始，以实际 CharacterController 向每个点移动，单点步数上限 170，终点允许偏差 0.26 米。不是只检查静态点位。

|店|通过段数|店|通过段数|
|---|---:|---|---:|
|八百屋|6/6|居酒屋|4/4|
|茶室|5/5|洗衣店|5/5|
|药妆店|5/5|自行车店|6/6|
|便利店|6/6|合计|37/37|

## 性能怎样计算

同一个主街机位，暂停时间轴在 24 秒，使用 1920×1080 输出 RenderTexture。禁用相机的自动出帧，在编辑器逐帧手动调用 Camera.Render。每档预热 18 次，收集 97 个 Time.unscaledDeltaTime，排序取第 49 和第 93 个样本。高档先测，性能档随后，再切回高档。两档内部渲染比例存在设计差异。

|最终独立重开测试|中位数|P95|
|---|---:|---:|
|高画质|11.51 ms|13.16 ms|
|性能|7.51 ms|9.78 ms|

同一次测量的中位耗时低约 35%。前一轮重建后分别为 14.33 和 8.84 毫秒，存在运行波动。早期试验只改偏置、阴影、渲染比例等时，性能档曾反而较慢。随后给它独立的轻量 Renderer、关闭后处理并减少表面计算，最终两次采样均较低。这里比较整档，不能据此拆出单个特效的收益。该指标包含编辑器调度，不能当成 GPU 单通道计时或稳定成品帧率。

|全部 267 个参与物件|LOD 0|LOD 1|LOD 2|
|---|---:|---:|---:|
|按 Unity Mesh 子网格索引统计的三角数|4,307,703|368,848|87,932|

这些是各档几何合计。未包含其他建筑和道路，也没有计算每帧实际可见数量、阴影重复提交和显存驻留。

## 可重复检查

普通玩家只需打开场景后 Play。自动验收用该项目本机已有的 .ai/Invoke-UnityBatch.ps1，属于本地辅助脚本，其他机器可能没有。先保存并关闭占用同一工程的 Unity 实例。在项目根目录的 PowerShell 执行以下命令。测试会覆盖 .ai/town 的同名测试截图，报告目录中的图片不变。

```powershell
$root = (Get-Location).Path
$results = Join-Path $root '.ai/town'
New-Item -ItemType Directory -Force -Path $results | Out-Null
& ./.ai/Invoke-UnityBatch.ps1 -ProjectPath $root -LogFile (Join-Path $results 'review.log') -UnityArguments @('-force-d3d11','-executeMethod','TownBuild.Play')
Select-String -Path (Join-Path $results 'review.log') -Pattern '^TOWN |Shader error|error CS|Exception:'
```

这里需要图形设备。测试通过 EditorApplication.update 进入下一帧并自行退出，不加 -quit 或 -nographics。只重测用 TownBuild.Play。TownBuild.BuildPlay 会先覆盖重建场景，日常验收无需调用。

## 仍需独立确认的范围

- 时间轴做的是实际 Play 中的定点取样。未连续听完多轮混音，没有验证扬声器响度、空间方向或所有过渡帧。
- 漫游按脚本调用移动和切换接口。未做键鼠长时间手感测试，也未穷举全地图每个边界、反向路线和所有碰撞角落。
- 单场景验证没有覆盖打包、不同硬件、完整桌宠进出、角色导航、长期内存峰值及资源释放压力。未将这些写成已经通过。
