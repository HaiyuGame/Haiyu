using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using ABI.Models;
using ABIRuntime;
using ABIRuntime.Abstractions;
using ABIRuntime.Runtime;
using Haiyu.ABI.Services;
using MemoryPack;
using Microsoft.Extensions.DependencyInjection;

namespace ABIRuntime.TransportTests;

internal static class Program
{
    private static readonly List<string> Results = [];
    private static int _lastJsonMonitorSize;
    private static int _lastMemoryPackMonitorSize;

    private static async Task TestXboxPollingDisposalAsync()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        for (var attempt = 0; attempt < 24; attempt++)
        {
            var provider = new ServiceCollection().AddBuiltInServices().BuildServiceProvider(
                new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            var service = provider.GetRequiredService<XBoxService>();
            var tasks = new[] { (object)service, service.Controller }
                .SelectMany(owner => owner.GetType().GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Where(field => typeof(Task).IsAssignableFrom(field.FieldType))
                    .Select(field => (Task)field.GetValue(owner)!))
                .ToArray();
            Check(tasks.Length == 3, "未捕获服务与控制器的三条轮询任务");
            await Task.Run(provider.Dispose).WaitAsync(TimeSpan.FromSeconds(2));
            Check(tasks.All(task => task.IsCompletedSuccessfully), "容器释放后仍有轮询任务运行或发生退出竞态");
            service.Dispose();
            service.Controller.Dispose();
        }
    }

    private static async Task TestDisabledXboxRejectsStaleButtonsAsync()
    {
        using var provider = new ServiceCollection().AddBuiltInServices().BuildServiceProvider();
        var service = provider.GetRequiredService<XBoxService>();
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var update = typeof(XBoxService).GetMethod("UpdateMouseButtonState", flags)!;
        // 模拟轮询已采样按下、但直到禁用完成后才提交的交错；不得调用真实鼠标输入。
        await service.SetModelAsync(false);
        update.Invoke(service, [true, true]);
        if ((bool)typeof(XBoxService).GetField("_xPressed", flags)!.GetValue(service)!
            || (bool)typeof(XBoxService).GetField("_bPressed", flags)!.GetValue(service)!)
            throw new InvalidDataException("关闭模拟后接受了过期的按钮按下状态");
        service.Dispose();
        update.Invoke(service, [true, true]);
        if ((bool)typeof(XBoxService).GetField("_xPressed", flags)!.GetValue(service)!
            || (bool)typeof(XBoxService).GetField("_bPressed", flags)!.GetValue(service)!)
            throw new InvalidDataException("服务释放后接受了按钮按下状态");
        if ((await service.SetModelAsync(true)).code == 0)
            throw new InvalidDataException("已释放的 Xbox 服务仍允许启用模拟");
    }

    private static async Task<int> Main(string[] args)
    {
        ABIMemoryPack.EnsureFormatters();
        var tests = new (string Name, Func<Task> Run)[]
        {
            ("Xbox 档位、序列化、服务与本机 XInput", TestXboxSessionsAsync),
            ("DI 构造注入、作用域与释放", TestDependencyInjectionAsync),
            ("Xbox 容器释放停止全部轮询", TestXboxPollingDisposalAsync),
            ("Xbox 关闭及释放后拒绝过期按钮", TestDisabledXboxRejectsStaleButtonsAsync),
            ("MonitorRecord JSON/MemoryPack AOT 序列化", TestMonitorSerializationAsync),
            ("64 MiB 分帧与双向完整性", TestLargeMessagesAsync),
            ("并发独立请求管道", TestConcurrentPipesAsync),
            ("请求 ID 关联取消", TestCancellationMessageAsync),
            ("ComputerMonitorService 实际采样", TestDirectMonitorAsync),
            ("ComputerMonitorService 管道进度链", TestMonitorServicePipeAsync),
            ("控制管道与独立请求管道完整调用", TestElevatedHostRoutingAsync),
        };

        int failures = 0;
        foreach ((string name, Func<Task> run) in tests)
        {
            try
            {
                var stopwatch = Stopwatch.StartNew();
                await run();
                Results.Add($"PASS  {name}  {stopwatch.ElapsedMilliseconds} ms");
            }
            catch (Exception exception)
            {
                failures++;
                Results.Add($"FAIL  {name}\n{exception}");
            }
        }

        if (args.Length > 0)
        {
            try
            {
                await TestPublishedNativeDllAsync(Path.GetFullPath(args[0]));
                Results.Add("PASS  已部署 NativeAOT DLL 实际采样");
            }
            catch (Exception exception)
            {
                failures++;
                Results.Add($"FAIL  已部署 NativeAOT DLL 实际采样\n{exception}");
            }
        }

        foreach (string result in Results)
            Console.WriteLine(result);
        if (_lastJsonMonitorSize > 0 && _lastMemoryPackMonitorSize > 0)
        {
            double reduction = 1d - (double)_lastMemoryPackMonitorSize / _lastJsonMonitorSize;
            Console.WriteLine($"MONITOR PAYLOAD: JSON={_lastJsonMonitorSize} bytes, " +
                              $"MemoryPack={_lastMemoryPackMonitorSize} bytes, " +
                              $"reduction={reduction:P1}");
        }
        Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : $"FAILED: {failures}");
        return failures == 0 ? 0 : 1;
    }

    private static async Task TestXboxSessionsAsync()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        foreach (byte type in new byte[] { 0, 1, 2, 3, 255 })
        foreach (byte level in new byte[] { 0, 1, 2, 3, 255 })
        {
            var session = new XboxSession { IsConnected = true, Power = 99 };
            XInputSessionSource.ApplyBattery(session, type, level);
            var expected = type is 2 or 3 && level <= 3
                ? (XboxBatteryLevel)(level + 1) : XboxBatteryLevel.Unknown;
            Check(session.BatteryLevel == expected && session.Power is null, "电量有效性错误");
        }
        var snapshot = new XboxSessionReportProcess([
            new() { UserIndex = 0, BatteryType = XboxBatteryType.Disconnected },
            new() { UserIndex = 1, IsConnected = true, ConnectionType = XboxConnectionType.Wired, BatteryType = XboxBatteryType.Wired },
            new() { UserIndex = 2, IsConnected = true, ConnectionType = XboxConnectionType.Wireless, BatteryType = XboxBatteryType.Alkaline, BatteryLevel = XboxBatteryLevel.Low },
            new() { UserIndex = 3, StateErrorCode = 123 },
        ]);
        var json = JsonSerializer.Serialize(snapshot, ABIJsonContext.Default.XboxSessionReportProcess);
        var jsonCopy = JsonSerializer.Deserialize(json, ABIJsonContext.Default.XboxSessionReportProcess)!;
        var bytes = MemoryPackSerializer.Serialize(snapshot, ABIMemoryPack.Options);
        var copy = MemoryPackSerializer.Deserialize<XboxSessionReportProcess>(bytes, ABIMemoryPack.Options)!;
        Check(jsonCopy.Controllers.Length == 4 && copy.Controllers[2].BatteryLevel == XboxBatteryLevel.Low
            && copy.Controllers[3].StateErrorCode == 123 && copy.Controllers[0].Power is null, "Xbox 序列化错误");
        XboxSessionReportProcess? reported = null;
        var service = new XboxSessionService(new XboxFixtureSource(snapshot.Controllers));
        var result = await service.ExecuteAsync(new(), new InlineProgress<XboxSessionReportProcess>(p => reported = p), default);
        Check(result == RunResult.Success && reported?.Controllers.Length == 4, "Xbox 快照服务错误");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try
        {
            await service.ExecuteAsync(new(), new InlineProgress<XboxSessionReportProcess>(_ => throw new Exception()), cts.Token);
            throw new InvalidDataException("Xbox 取消未生效");
        }
        catch (OperationCanceledException) { }
        using var provider = new ServiceCollection().AddBuiltInServices().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var registered = scope.ServiceProvider.GetRequiredKeyedService<IPrivilegedService<XboxSessionRequest, XboxSessionReportProcess, RunResult>>(Contract.XboxSessionContract.Operation);
        reported = null;
        result = await registered.ExecuteAsync(new(), new InlineProgress<XboxSessionReportProcess>(p => reported = p), default);
        Check(result == RunResult.Success && reported?.Controllers.Length == 4, "本机 XInput 查询失败");
        Check(reported!.Controllers.Select(x => x.UserIndex).SequenceEqual(new[] { 0, 1, 2, 3 }), "槽位顺序错误");
        Console.WriteLine("Xbox connected slots: " + string.Join(",", reported.Controllers.Where(x => x.IsConnected).Select(x => x.UserIndex)));
    }

    private sealed class XboxFixtureSource(XboxSession[] sessions) : IXboxSessionSource
    {
        public XboxSession[] GetSessions() => sessions;
    }

    private static async Task TestDependencyInjectionAsync()
    {
        var services = new ServiceCollection();
        services.AddScoped<ProbeDependency>();
        services.AddPrivilegedService<CleanMemoryRequest, CleanMemoryProgress, RunResult, ProbeService>(Contract.CleanMemoryContract);
        try
        {
            services.AddPrivilegedService<CleanMemoryRequest, CleanMemoryProgress, RunResult, ProbeService>(Contract.CleanMemoryContract);
            throw new InvalidDataException("重复操作名未被拒绝。");
        }
        catch (InvalidOperationException) { }

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true, ValidateOnBuild = true,
        });
        ProbeDependency dependency;
        await using (var scope = provider.CreateAsyncScope())
        {
            var service = (ProbeService)scope.ServiceProvider
                .GetRequiredKeyedService<IPrivilegedService<CleanMemoryRequest, CleanMemoryProgress, RunResult>>(Contract.CleanMemoryContract.Operation);
            dependency = service.Dependency;
            Equal(dependency, scope.ServiceProvider.GetRequiredService<ProbeDependency>());
            var invoker = scope.ServiceProvider.GetRequiredKeyedService<IServiceInvoker>(Contract.CleanMemoryContract.Operation);
            Equal(invoker, scope.ServiceProvider.GetRequiredKeyedService<IServiceInvoker>(Contract.CleanMemoryContract.Operation));
            Equal(true, scope.ServiceProvider.GetKeyedService<IServiceInvoker>("unknown") is null);
            await using var other = provider.CreateAsyncScope();
            Equal(false, ReferenceEquals(dependency, other.ServiceProvider.GetRequiredService<ProbeDependency>()));
        }
        Equal(true, dependency.Disposed);
    }

    private sealed class ProbeDependency : IAsyncDisposable
    {
        public bool Disposed { get; private set; }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private sealed class ProbeService(ProbeDependency dependency)
        : IPrivilegedService<CleanMemoryRequest, CleanMemoryProgress, RunResult>
    {
        public ProbeDependency Dependency { get; } = dependency;
        public PrivilegedServiceContract<CleanMemoryRequest, CleanMemoryProgress, RunResult> Contract => ABIRuntime.Contract.CleanMemoryContract;
        public ValueTask<RunResult> ExecuteAsync(CleanMemoryRequest request,
            IProgress<CleanMemoryProgress> progress, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new RunResult(0, "ok"));
    }

    private static Task TestMonitorSerializationAsync()
    {
        CMonitorProgress source = CreateMonitorProgress(512);
        byte[] utf8 = JsonSerializer.SerializeToUtf8Bytes(
            source, ABIJsonContext.Default.CMonitorProgress);
        CMonitorProgress restored = JsonSerializer.Deserialize(
            utf8, ABIJsonContext.Default.CMonitorProgress)
            ?? throw new InvalidDataException("反序列化结果为空。");

        byte[] binary = MemoryPackSerializer.Serialize(source, ABIMemoryPack.Options);
        CMonitorProgress binaryRestored = MemoryPackSerializer.Deserialize<CMonitorProgress>(
            binary, ABIMemoryPack.Options)
            ?? throw new InvalidDataException("MemoryPack 反序列化结果为空。");

        Equal(2, restored.data.Cpus.Count);
        Equal(source.data.Cpus[0].Hardware.Name, restored.data.Cpus[0].Hardware.Name);
        Equal(source.data.Cpus[0].Load.Count, restored.data.Cpus[0].Load.Count);
        Equal(source.data.Gpus![0].Sensors.Count, restored.data.Gpus![0].Sensors.Count);
        Equal(2, binaryRestored.data.Cpus.Count);
        Equal(source.data.Cpus[0].Hardware.Name, binaryRestored.data.Cpus[0].Hardware.Name);
        Equal(source.data.Cpus[0].Load.Count, binaryRestored.data.Cpus[0].Load.Count);
        Equal(source.data.Gpus[0].Sensors.Count, binaryRestored.data.Gpus![0].Sensors.Count);
        return Task.CompletedTask;
    }

    private static async Task TestLargeMessagesAsync()
    {
        foreach (int payloadSize in new[] { 1024, 4 * 1024 * 1024 + 123, 16 * 1024 * 1024,
                     48 * 1024 * 1024 })
        {
            await RoundTripPipeAsync(payloadSize, $"large-{payloadSize}");
        }
    }

    private static Task TestConcurrentPipesAsync() => Task.WhenAll(
        Enumerable.Range(0, 8).Select(index =>
            RoundTripPipeAsync(8 * 1024 * 1024 + index * 31, $"parallel-{index}")));

    private static async Task RoundTripPipeAsync(int payloadSize, string operation)
    {
        string pipeName = $"ABIRuntime.Test.{Guid.NewGuid():N}";
        byte[] payload = CreateDeterministicPayload(payloadSize);
        string expectedHash = Convert.ToHexString(SHA256.HashData(payload));
        Guid requestId = Guid.NewGuid();

        await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", pipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        Task connectClient = client.ConnectAsync(timeout.Token);
        await server.WaitForConnectionAsync(timeout.Token);
        await connectClient;

        var sent = new PipeMessage(PipeMessageKind.Progress, requestId,
            PipeProtocolVersion.Current,
            operation, payload, 50, "large payload");
        Task writer = PipeProtocol.WriteAsync(server, sent, timeout.Token).AsTask();
        PipeMessage received = await PipeProtocol.ReadAsync(client, timeout.Token);
        await writer;

        Equal(requestId, received.RequestId);
        Equal(payloadSize, received.Payload.Length);
        Equal(expectedHash, Convert.ToHexString(SHA256.HashData(received.Payload)));

        Task echoWriter = PipeProtocol.WriteAsync(client, received, timeout.Token).AsTask();
        PipeMessage echoed = await PipeProtocol.ReadAsync(server, timeout.Token);
        await echoWriter;
        if (!payload.AsSpan().SequenceEqual(echoed.Payload))
            throw new InvalidDataException("回传 Payload 内容不一致。");
    }

    private static async Task TestCancellationMessageAsync()
    {
        string pipeName = $"ABIRuntime.CancelTest.{Guid.NewGuid():N}";
        Guid id = Guid.NewGuid();
        await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", pipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task connection = client.ConnectAsync(timeout.Token);
        await server.WaitForConnectionAsync(timeout.Token);
        await connection;

        Task writer = PipeProtocol.WriteAsync(client,
            new PipeMessage(PipeMessageKind.Cancel, id, PipeProtocolVersion.Current,
                "cancel.test", Array.Empty<byte>()),
            timeout.Token).AsTask();
        PipeMessage message = await PipeProtocol.ReadAsync(server, timeout.Token);
        await writer;
        Equal(PipeMessageKind.Cancel, message.Kind);
        Equal(id, message.RequestId);
    }

    private static async Task TestDirectMonitorAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        int count = 0;
        int largestPayload = 0;
        var progress = new InlineProgress<CMonitorProgress>(value =>
        {
            byte[] jsonPayload = JsonSerializer.SerializeToUtf8Bytes(
                value, ABIJsonContext.Default.CMonitorProgress);
            byte[] payload = MemoryPackSerializer.Serialize(value, ABIMemoryPack.Options);
            CMonitorProgress roundTrip = MemoryPackSerializer.Deserialize<CMonitorProgress>(
                payload, ABIMemoryPack.Options)
                ?? throw new InvalidDataException("监控进度反序列化为空。");
            if (roundTrip.data.Cpus.Count == 0 || roundTrip.data.Cpus[0].Hardware is null)
                throw new InvalidDataException("CPU 硬件数据为空。");
            largestPayload = Math.Max(largestPayload, payload.Length);
            _lastJsonMonitorSize = Math.Max(_lastJsonMonitorSize, jsonPayload.Length);
            _lastMemoryPackMonitorSize = Math.Max(_lastMemoryPackMonitorSize, payload.Length);
            if (Interlocked.Increment(ref count) >= 3)
                timeout.Cancel();
        });

        try
        {
            await new ComputerMonitorService().ExecuteAsync(
                new CMonitorRequest(), progress, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
        }

        if (count < 3 || largestPayload == 0)
            throw new InvalidDataException($"监控采样不足：{count}，数据长度：{largestPayload}。");
    }

    private static async Task TestMonitorServicePipeAsync()
    {
        string pipeName = $"ABIRuntime.ServiceTest.{Guid.NewGuid():N}";
        Guid requestId = Guid.NewGuid();
        await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", pipeName,
            PipeDirection.InOut, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        Task connection = client.ConnectAsync(timeout.Token);
        await server.WaitForConnectionAsync(timeout.Token);
        await connection;

        await using var registry = new ServiceCollection()
            .AddBuiltInServices().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = registry.CreateAsyncScope();
        IServiceInvoker invoker = scope.ServiceProvider.GetRequiredKeyedService<IServiceInvoker>(
            Contract.ComputerMonitorContract.Operation);

        byte[] requestPayload = MemoryPackSerializer.Serialize(
            new CMonitorRequest(), ABIMemoryPack.Options);
        var request = new PipeMessage(PipeMessageKind.Request, requestId,
            PipeProtocolVersion.Current,
            Contract.ComputerMonitorContract.Operation, requestPayload);
        using var serviceCancellation = new CancellationTokenSource();

        Task hostTask = Task.Run(async () =>
        {
            try
            {
                await invoker.InvokeAsync(server, request, serviceCancellation.Token);
            }
            catch (OperationCanceledException) when (serviceCancellation.IsCancellationRequested)
            {
                await PipeProtocol.WriteAsync(server,
                    new PipeMessage(PipeMessageKind.Cancelled, requestId,
                        PipeProtocolVersion.Current, request.Operation, Array.Empty<byte>()),
                    CancellationToken.None);
            }
        });

        int progressCount = 0;
        while (true)
        {
            PipeMessage message = await PipeProtocol.ReadAsync(client, timeout.Token);
            Equal(requestId, message.RequestId);
            if (message.Kind == PipeMessageKind.Progress)
            {
                CMonitorProgress value = MemoryPackSerializer.Deserialize<CMonitorProgress>(
                    message.Payload, ABIMemoryPack.Options)
                    ?? throw new InvalidDataException("管道监控进度为空。");
                if (value.data.Cpus.Count == 0 || value.data.Cpus[0].Hardware is null)
                    throw new InvalidDataException("管道 CPU 数据为空。");
                if (++progressCount == 3)
                    serviceCancellation.Cancel();
            }
            else if (message.Kind == PipeMessageKind.Cancelled)
            {
                break;
            }
        }

        await hostTask.WaitAsync(timeout.Token);
        Equal(3, progressCount);
    }

    private static async Task TestElevatedHostRoutingAsync()
    {
        string controlName = $"ABIRuntime.ControlTest.{Guid.NewGuid():N}";
        string controlSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var control = new NamedPipeServerStream(controlName, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var registry = new ServiceCollection()
            .AddBuiltInServices().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        Task<int> hostTask = ElevatedHost.RunForTestAsync(controlName, controlSecret, registry);
        await control.WaitForConnectionAsync(timeout.Token);
        PipeMessage controlHandshake = await PipeProtocol.ReadAsync(control, timeout.Token);
        Equal(OperationNames.Handshake, controlHandshake.Operation);
        if (!Convert.FromHexString(controlSecret).AsSpan()
                .SequenceEqual(controlHandshake.Payload))
            throw new InvalidDataException("控制管道密钥不匹配。");

        Guid requestId = Guid.NewGuid();
        string requestName = $"ABIRuntime.RequestTest.{Guid.NewGuid():N}";
        string requestSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var requestPipe = new NamedPipeServerStream(requestName,
            PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        byte[] openPayload = MemoryPackSerializer.Serialize(
            new OpenRequestMessage(requestName, requestSecret), ABIMemoryPack.Options);

        Task openWriter = PipeProtocol.WriteAsync(control,
            new PipeMessage(PipeMessageKind.Request, requestId,
                PipeProtocolVersion.Current,
                OperationNames.OpenRequest, openPayload), timeout.Token).AsTask();
        await requestPipe.WaitForConnectionAsync(timeout.Token);
        await openWriter;
        PipeMessage requestHandshake = await PipeProtocol.ReadAsync(requestPipe, timeout.Token);
        Equal(requestId, requestHandshake.RequestId);
        Equal(OperationNames.RequestHandshake, requestHandshake.Operation);
        if (!Convert.FromHexString(requestSecret).AsSpan()
                .SequenceEqual(requestHandshake.Payload))
            throw new InvalidDataException("请求管道密钥不匹配。");

        byte[] requestPayload = MemoryPackSerializer.Serialize(
            new CMonitorRequest(), ABIMemoryPack.Options);
        await PipeProtocol.WriteAsync(requestPipe,
            new PipeMessage(PipeMessageKind.Request, requestId,
                PipeProtocolVersion.Current,
                Contract.ComputerMonitorContract.Operation, requestPayload), timeout.Token);

        int samples = 0;
        while (true)
        {
            PipeMessage message;
            try
            {
                message = await PipeProtocol.ReadAsync(requestPipe, timeout.Token);
            }
            catch (EndOfStreamException) when (samples >= 3)
            {
                // 宿主取消后关闭当前请求管道，控制管道继续存活。
                break;
            }
            if (message.Kind == PipeMessageKind.Progress)
            {
                CMonitorProgress progress = MemoryPackSerializer.Deserialize<CMonitorProgress>(
                    message.Payload, ABIMemoryPack.Options)
                    ?? throw new InvalidDataException("宿主路由进度为空。");
                if (progress.data.Cpus.Count == 0 || progress.data.Cpus[0].Hardware is null)
                    throw new InvalidDataException("宿主路由 CPU 数据为空。");
                if (++samples == 3)
                {
                    Task cancelWriter = PipeProtocol.WriteAsync(requestPipe,
                        new PipeMessage(PipeMessageKind.Cancel, requestId,
                            PipeProtocolVersion.Current,
                            Contract.ComputerMonitorContract.Operation, Array.Empty<byte>()),
                        timeout.Token).AsTask();
                    await cancelWriter;
                }
            }
            else if (message.Kind == PipeMessageKind.Cancelled)
            {
                break;
            }
            else if (message.Kind == PipeMessageKind.Error)
            {
                throw new InvalidOperationException(message.Message);
            }
        }

        Equal(3, samples);
        control.Dispose();
        Equal(0, await hostTask.WaitAsync(timeout.Token));
    }

    private static async Task TestPublishedNativeDllAsync(string dllPath)
    {
        if (!File.Exists(dllPath))
            throw new FileNotFoundException("NativeAOT DLL 不存在。", dllPath);

        string report = Path.Combine(Path.GetTempPath(),
            $"Haiyu.ABI.NativeTest.{Guid.NewGuid():N}.txt");
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "rundll32.exe",
                Arguments = $"\"{dllPath}\",MonitorSelfTest \"{report}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            }) ?? throw new InvalidOperationException("rundll32 启动失败。");

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(timeout.Token);
            string result = File.Exists(report) ? await File.ReadAllTextAsync(report) : string.Empty;
            if (process.ExitCode != 0 || !result.StartsWith("PASS|", StringComparison.Ordinal))
                throw new InvalidDataException(
                    $"NativeAOT 自检失败。ExitCode={process.ExitCode}, Report={result}");
        }
        finally
        {
            File.Delete(report);
        }
    }

    private static CMonitorProgress CreateMonitorProgress(int sensors)
    {
        var values = Enumerable.Range(0, sensors)
            .ToDictionary(index => $"Sensor-{index:D5}", index => index / 10d);
        var hardware = new HardwareInfo("Synthetic CPU", "/cpu/0", "Cpu",
            new Dictionary<string, string> { ["Vendor"] = "Fixture" });
        var cpu = new CPUData
        {
            Hardware = hardware,
            Voltages = new(values),
            Temperature = 56.5,
            Load = new(values),
            Clock = new(values),
        };
        var gpu = new GPUData
        {
            Hardware = new HardwareInfo("Synthetic GPU", "/gpu/0", "GpuNvidia",
                new Dictionary<string, string>()),
            Voltages = new(values), Temperatures = new(values), Load = new(values),
            Clock = new(values), Fans = new(values), Power = new(values),
            Memory = new(values), Throughput = new(values), Controls = new(values),
            Factors = new(values), Sensors = new(values),
        };
        var secondCpu = new CPUData
        {
            Hardware = new HardwareInfo("Synthetic CPU 2", "/cpu/1", "Cpu",
                new Dictionary<string, string> { ["Vendor"] = "Fixture" }),
            Voltages = new(values), Temperature = 54.5,
            Load = new(values), Clock = new(values),
        };
        return new CMonitorProgress(new MonitorRecord([cpu, secondCpu], [gpu]));
    }

    private static byte[] CreateDeterministicPayload(int size)
    {
        byte[] payload = GC.AllocateUninitializedArray<byte>(size);
        for (int index = 0; index < payload.Length; index++)
            payload[index] = (byte)(index * 31 + 17);
        return payload;
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidDataException($"断言失败。Expected={expected}, Actual={actual}");
    }

    private sealed class InlineProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }
}
