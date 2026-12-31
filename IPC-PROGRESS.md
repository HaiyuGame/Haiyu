# Haiyu 后台进程分离进度

更新于 2026-12-31，.NET SDK 11.0.101，Windows x64。

## 当前可用范围

`src/WutheringWavesTool.slnx` 已包含三个项目。前台 `WutheringWavesTool/Instance.cs` 注册了 `LifeClient` 单例，尚未自动部署或启动后台，现有页面仍在使用原服务。本轮验证的调用方是独立控制台 `HaiyuIPCTest`。没有启动真实游戏、操作账号或请求管理员权限。

| 项目 | 已完成 |
| --- | --- |
| Haiyu.IPC | Enums、Models、Clients、Transport、Properties 分目录，每个类型单独成文件。命令和事件分管道，使用 MemoryPack 和四字节小端长度头，单帧上限 128 KiB。 |
| Haiyu.DesktopLifeProgram | 通用主机、同会话实例互斥、管道监听、按游戏通道维护校验任务。支持快照、提交、暂停、恢复、取消和空闲退出。 |
| HaiyuIPCTest | 自定义断言及独立子进程，Tests/Transport 和 Tests/Verification 分类管理，无第三方测试框架。 |

管道名按版本、会话和实例区分，限定当前用户。前台退出不取消任务。事件连接首次发送完整快照，之后每 100 毫秒检查变化，空闲时约每两秒发一次快照。通过 HostId、Revision 和 JobId 区分后台实例、快照和任务。重连只自动重试查询。后台进程重启会丢失内存任务，不能据此承诺跨进程重启续传。

## 五类服务的迁移边界

| 目标 | 本轮状态 | 下一步验收 |
| --- | --- | --- |
| ITaskManager | 可选远程代理，默认保留 Instance.CreateTask | 补齐通知回传、鉴权、宿主启动及真实业务联调。 |
| IGameContextV2 | 已复用 GameContextFactory 的七个本地通道名称和 Waves.Core 的 VerifyTask 单文件只读校验。完整上下文仍由 AppContext.InitGameCoreAsync 初始化。 | 接入七个真实上下文和前台代理，按通道交接配置、下载、修复、计时和取消。避免双写和重复计时。 |
| ICloudGameContext | 通用接口定义云游戏事件，IKuroCloudGameContext 承载具体能力。现有初始化未切换。 | 将会话和节点状态放入后台，UI 保留显示与交互，验证断线恢复和显式结束。 |
| ABI 提权进程 | ABIRuntimeService、ElevationLauncher 与现有专用通道未调整。 | 普通后台负责协调生命周期，保留显式 UAC 和原专用协议。普通 IPC 不能接收任意提权命令。 |
| RpcService | 仍在主程序注册并监听。 | 迁移 RpcSettings、日志与 IRpcMethodService，验证单监听者、端口冲突处理和鉴权。 |

## 实测结果

- Debug 后台和 Release Native AOT 后台分别通过全部 22 条断言，测试客户端均为普通 .NET 控制台。覆盖 16 个并发查询、后台重启后双通道重连、真实文件校验、异常输入、活动任务退出保护、暂停后提交方断开再由新客户端接管、取消及正常退出。
- 初次 AOT 运行在首帧断开。显式注册四个 MemoryPack 源生成格式化器并对齐反序列化泛型的裁剪注解后复测通过。MemoryPack.Core 仍有 IL2104、IL3053 汇总警告，Haiyu.KuroClient 有 NU1510。主程序 WinUI 整包、生产部署和五类服务完整切换尚未验证。
- CSharpier 1.2.5 检查三个新项目的 19 个 C# 文件通过。新增代码按目录和命名空间分层，中文注释，写完各类后执行格式化。
- 现场日志位于 `src/HaiyuIPCTest/obj/` 下的 `jit-test.log`、`aot-test.log`、`build.log`、`publish.log`。清理构建目录会清除日志。

## 复测

从 Haiyu 仓库的 src 目录执行，测试使用独立 GUID 和临时文件。

```powershell
dotnet run --project HaiyuIPCTest
dotnet publish Haiyu.DesktopLifeProgram -c Release -r win-x64 -o HaiyuIPCTest/obj/AotHost
dotnet run --project HaiyuIPCTest --no-build -- HaiyuIPCTest/obj/AotHost/Haiyu.DesktopLifeProgram.exe
```

接入真实业务前应补充后台启动和就绪握手、对端进程身份校验、对已配置游戏目录的路径限制，以及前后台版本协商。当前校验入口只读本机文件，同用户限制本身无法证明调用方是 Haiyu。

## 第二阶段 · ITaskManager 调度

- 管道协议升级到 v2，前后台需要同步更新。ScheduledTaskState 包含任务元数据、定时器状态、操作编号、忙碌标记及异常类型。提交后释放命令管道，事件管道负责确认完成。忙碌或定时运行时拒绝空闲退出，运行中的定时任务不接受手动重复执行。单次执行可按操作编号取消。快照只保留最近一次操作，后续命令可能覆盖结果。
- RemoteTaskManager 实现原接口，自动启动选项仍由前台读取。后台 ScheduleRegistry 注册从原项目复制并去除 UI 语言依赖的两个签到服务。默认前台使用本地实现，默认后台不注册账号任务。实验模式需先独立启动带 --tasks 的后台，再给前台设置 HAIYU_REMOTE_TASKS=1。不要同时启动本地调度。原定时器初始化会立即执行业务，可能触发真实账号操作。
- 隔离实例只创建 DiagnosticTask。HaiyuIPCTest/Tests/Tasks 新增 10 条断言。Debug 和 win-x64 Release Native AOT 后台各通过 32 条断言。没有读取真实账号或执行签到、点赞、分享。CSharpier 检查通过。
- 尚未实现可信对端认证。实验模式同一用户的其他进程也能提交命令，暂不默认启用。账号配置刷新、系统通知回传、前台自动拉起和真实网络流程仍需验证。业务服务目前有两份源码，切换完成后应合并维护。
- WinUI 主项目 Haiyu.csproj 的 Debug x64 / win-x64 构建成功，954 个警告，0 个错误。未启动真实 UI 联调。后台发布仍有 MemoryPack 裁剪和 AOT 分析警告。
