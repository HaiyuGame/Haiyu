using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Threading.Channels;
using ABI.Models;
using ABIRuntime;
using ABIRuntime.Abstractions;
using ABIRuntime.Runtime;
using Haiyu.IPC.Models;
using Haiyu.IPC.Server;
using Waves.Settings;

namespace Haiyu.DesktopLifeProgram.Services.Abi;

internal sealed class AbiHost(string? baseDirectory = null) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private PrivilegedRuntime? runtime;

    public bool IsRunning => Volatile.Read(ref runtime) is { IsConnected: true };

    private async Task<PrivilegedRuntime> GetAsync(CancellationToken token)
    {
        await gate.WaitAsync(token);
        try
        {
            if (Volatile.Read(ref runtime) is { IsConnected: true } existing) return existing;
            if (Volatile.Read(ref runtime) is { } stale) await stale.DisposeAsync();
            Volatile.Write(ref runtime, null);
            var folder = baseDirectory ?? AppSettings.ABIRuntimeSavePath;
            var path = Path.Combine(folder, "Haiyu.ABI.dll");
            if (!File.Exists(path)) throw new FileNotFoundException();
            var candidate = new PrivilegedRuntime(path);
            try
            {
                var result = await candidate.InvokeAsync(Contract.ABISystemConfigContract,
                    new ABISystemConfigRequest { BaseDirectory = folder }, null, token);
                if (!result.IsSuccess) throw new InvalidOperationException();
                Volatile.Write(ref runtime, candidate);
                return candidate;
            }
            catch { await candidate.DisposeAsync(); throw; }
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (Volatile.Read(ref runtime) is { } existing) await existing.DisposeAsync();
            Volatile.Write(ref runtime, null);
        }
        finally { gate.Release(); }
    }

    private sealed class Sink<T>(Action<T> send) : IProgress<T>
    {
        public void Report(T value) => send(value);
    }

    public async Task HandleAsync(LifeFrame frame, Stream pipe, CancellationToken token)
    {
        if (frame.Kind == FrameKind.Query && frame.Key == "status")
        {
            bool running = Volatile.Read(ref runtime) is { IsConnected: true };
            await ScopedServer.SendAsync(pipe, new(FrameKind.State, "abi", "status", [running ? (byte)1 : (byte)0]), token);
            return;
        }
        if (frame.Kind != FrameKind.Command) throw new InvalidDataException();
        switch (frame.Key)
        {
            case "initialize": await GetAsync(token); break;
            case "close": await DisposeAsync(); break;
            case "haiyu.clean.v1": await Invoke(Contract.CleanMemoryContract); return;
            case "haiyu.monitor.v1": await Invoke(Contract.ComputerMonitorContract); return;
            case "haiyu.fpsMonitor.v1": await Invoke(Contract.FpsMonitorContract); return;
            case "haiyu.xboxOpen.v1": await Invoke(Contract.XboxOpenControllerContract); return;
            default: throw new InvalidDataException();
        }
        await ScopedServer.SendAsync(pipe, new(FrameKind.Result, "abi", frame.Key), token);

        async Task Invoke<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] P>(PrivilegedServiceContract<T, P, RunResult> contract)
        {
            var request = JsonSerializer.Deserialize(frame.Data!, contract.RequestType)
                ?? throw new InvalidDataException();
            var host = await GetAsync(token);
            var queue = Channel.CreateBounded<LifeFrame>(new BoundedChannelOptions(16)
                { FullMode = BoundedChannelFullMode.DropOldest });
            var progress = new Sink<IPrivilegedProgress<P>>(p =>
                queue.Writer.TryWrite(new(FrameKind.Event, "abi", frame.Key,
                    p.Data == null ? null : JsonSerializer.SerializeToUtf8Bytes(p.Data, contract.ProgressType),
                    Revision: ((long)p.Stage << 32) | (uint)p.Percentage, Error: p.Message)));
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(token);
            async Task Run()
            {
                try
                {
                    var result = await host.InvokeAsync(contract, request, progress, operation.Token);
                    queue.Writer.TryWrite(new(FrameKind.Result, "abi", frame.Key,
                        result.Data == null ? null : JsonSerializer.SerializeToUtf8Bytes(result.Data, contract.ResponseType),
                        Revision: result.StatusCode, Error: result.IsSuccess ? null : result.Message));
                }
                finally { queue.Writer.TryComplete(); }
            }
            var task = Run();
            try
            {
                await foreach (var message in queue.Reader.ReadAllAsync(token))
                    await ScopedServer.SendAsync(pipe, message, token);
            }
            finally { await operation.CancelAsync(); await task; }
        }
    }
}
