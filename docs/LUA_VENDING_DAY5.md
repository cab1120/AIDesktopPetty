# 首周第 5 步：饮料机 B001

小键盘 1 选红机，小键盘 2 选白机。C# 校验进入时的身份、世界和内容版本，并核对当前动作 RequestId。首段移动失败后，宿主只允许一次指定的备用移动，Lua B 决定是否发起。最终反馈从实际到达的机器播放，音效和提示来自活动版本。内置 Lua A 遇到失败即结束。

- Runner 记录主机、备用机和实际执行目标，复用原有队列、导航和取消路径。
- Lua 桥增加可选输入 fallbackId，原随包 A001 可以忽略。B001 要求客户端能力编号 3，Lua API 仍为 1。工作区在支持备用路线前已经使用编号 2，编号 3 用于拒绝可能已经构建的旧客户端。
- 隔离 Development Player 中，Shift 加小键盘 1 或 2 在首段注入一次 Failure。执行器通过原队列回报终态，录屏标签为 TEST: injected first vending move failure。
- B 音效是本项目生成的 0.42 秒双音，地址仍为 hot/feedback。原 A 的 MP3 源件和 StreamingAssets 中 A001 的清单、Catalog、Bundle 保留。

## 构建与验收

1. 使用不带真实配置、运行库或日志的验收工程副本，沿用 Windows x86_64 构建后端。用 Tools → Hot Update → Build Lua Vending Test 构建一次 Player。记录 exe 与代码程序集摘要。
2. 停止本机源站，启动 Player 并等待自动加载内置 A。确认正常红、白机交互原样工作。同样在 A 按 Shift 加小键盘 1，看到注入 Failure 与流程结束，且没有白机反馈。
3. 在 Unity 使用 Tools → Hot Update → Build and Stage B001，选择空的输出目录。Build 留作构建证据，Server 是可直接托管的静态目录。构建只生成 B001，内置拷贝模式固定为 None。
4. 使用第四步的 127.0.0.1:8765 源站。先放齐 Server/B001 的清单和 Bundle，再更新根目录 release.json。或先停止旧源站，使用新生成的 Server 作为同一端口的根目录。
5. 重启同一个 exe，确认 Ready Remote B001。普通小键盘 1 应去红机。Shift 加小键盘 1 后，红机注入失败，角色实际走到白机，播放 B 的双音并显示白机提示，最后返回 Home。可用小键盘 2 反向重测。
6. B 交互途中按 4，确认没有后续备用移动或新增反馈。停源站重启后从内置 A 再核对提示与音效。确认 Player 摘要不变。

Export Release 菜单也可为手动构建产物导出独立 release.json。它读取选定版本目录下的 HotContent.version，并对当前导入的 Lua/JSON 计算摘要，因此手动构建与导出之间应保留同一份源资产。

## 本轮验证记录

2026-11-28 在项目自带的 xLua 原生 DLL 中对比了 A 和 B，覆盖红转白、白转红、两次移动失败、取消、交互等待失败以及下一次交互的状态重置。编辑器运行时代码、构建菜单和带故障注入的 Development 配置均通过静态 C# 编译。内置 A001 与原基线逐文件一致。

隔离工程的 Unity 批处理启动没有生成构建日志。B001 资源包、Windows 测试版和实际场景内的 A/B 验收仍待完成，可使用上面的两个 Unity 菜单操作继续。
