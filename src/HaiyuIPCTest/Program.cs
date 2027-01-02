using Haiyu.IPC.Clients;
using HaiyuIPCTest.Infrastructure;
using HaiyuIPCTest.Tests.Abi;
using HaiyuIPCTest.Tests.Tasks;
using HaiyuIPCTest.Tests.Transport;
using HaiyuIPCTest.Tests.Verification;

// 可显式传入发布后的 Native AOT 后台路径，默认使用同配置构建的后台。
var config = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
var exe =
    args.Length == 1
        ? Path.GetFullPath(args[0])
        : Path.GetFullPath(
            $"../../../../Haiyu.DesktopLifeProgram/bin/{config}/net11.0/Haiyu.DesktopLifeProgram.exe",
            AppContext.BaseDirectory
        );
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
using var host = new TestHost(exe);
using var client = new LifeClient(host.Instance);
await ConnectionTests.RunAsync(host, client, timeout.Token);
await PageTests.RunAsync(host.Instance, timeout.Token);
await ScheduleTests.RunAsync(client, timeout.Token);
await FileTests.RunAsync(host.Instance, client, timeout.Token);
await AbiTests.RunAsync(host.Instance, timeout.Token);
await HealthTests.RunAsync(host.Instance, timeout.Token);
await host.StopAsync(client, timeout.Token);
await LifecycleTests.RunAsync(exe, timeout.Token);
Console.WriteLine("全部测试通过");
