using System.Text.Json;
using Haiyu.DesktopLifeProgram.Services.Games;
using Haiyu.DesktopLifeProgram.Services.Verification;
using Haiyu.IPC.Models;
using Haiyu.IPC.Server;
using Microsoft.Extensions.Hosting;
using Waves.Core.GameContext;

namespace Haiyu.DesktopLifeProgram.Transport;

internal sealed class ScopedHost(
    string instance,
    GameHub games,
    Services.Abi.AbiHost abi,
    Services.Tray.TrayService tray,
    Services.Notifications.SystemNotificationBridge notifications,
    VerificationJobs jobs
) : BackgroundService
{
    private readonly DateTimeOffset _startedUtc = DateTimeOffset.UtcNow;

    protected override Task ExecuteAsync(CancellationToken stop) =>
        new ScopedServer(instance).ListenAsync(Handle, stop);

    private readonly StatePublisher probe = new("probe", "test", [0]);

    private Task Probe(LifeFrame request, Stream pipe, CancellationToken token)
    {
        if (request.Kind != FrameKind.Command)
            return probe.ServeAsync(request, pipe, token);
        probe.Publish(request.Data!);
        return ScopedServer.SendAsync(pipe, new(FrameKind.Result, "probe", "test"), token);
    }

    private DesktopHealthSnapshot BuildHealthSnapshot()
    {
        var activity = games.GetActivitySnapshot();
        long uptimeSeconds = Math.Max(0, (long)(DateTimeOffset.UtcNow - _startedUtc).TotalSeconds);
        return new DesktopHealthSnapshot(
            Environment.ProcessId,
            uptimeSeconds,
            Environment.WorkingSet,
            GC.GetTotalMemory(forceFullCollection: false),
            activity.ActiveTransferCount,
            activity.RunningGameCount,
            activity.ActiveGameKeys,
            jobs.ActiveScheduledTaskCount,
            activity.IsCloudQueueing,
            abi.IsRunning
        );
    }

    private async Task HandleHealthAsync(LifeFrame request, Stream pipe, CancellationToken token)
    {
        if (request.Kind == FrameKind.Query && request.Key == "status")
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(
                BuildHealthSnapshot(),
                DesktopJson.Default.DesktopHealthSnapshot
            );
            await ScopedServer.SendAsync(pipe, new(FrameKind.State, "health", "status", payload), token);
            return;
        }

        if (request.Kind == FrameKind.Command && request.Key == "gc")
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var payload = JsonSerializer.SerializeToUtf8Bytes(
                BuildHealthSnapshot(),
                DesktopJson.Default.DesktopHealthSnapshot
            );
            await ScopedServer.SendAsync(pipe, new(FrameKind.Result, "health", "gc", payload), token);
            return;
        }

        throw new InvalidDataException();
    }

    private Task Handle(LifeFrame request, Stream pipe, CancellationToken token) =>
        request.Topic switch
        {
            "probe" when instance != "Main" => Probe(request, pipe, token),
            "ui" => tray.HandleAsync(request, pipe, token),
            "system" => notifications.HandleAsync(request, pipe, token),
            "abi" => abi.HandleAsync(request, pipe, token),
            "health" => HandleHealthAsync(request, pipe, token),
            "ping" => ScopedServer.SendAsync(pipe, new(FrameKind.Result, "ping", ""), token),
            "cloud" when instance == "Main" => games.CloudAsync(request, pipe, token),
            "game" or "status" => games.HandleAsync(request, pipe, token),
            _ => throw new InvalidDataException(),
        };
}
