using Haiyu.DesktopLifeProgram.Services.Games;
using Haiyu.IPC.Models;
using Haiyu.IPC.Server;
using Microsoft.Extensions.Hosting;

namespace Haiyu.DesktopLifeProgram.Transport;

internal sealed class ScopedHost(
    string instance,
    GameHub games,
    Services.Abi.AbiHost abi,
    Services.Tray.TrayService tray,
    Services.Notifications.SystemNotificationBridge notifications
) : BackgroundService
{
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

    private Task Handle(LifeFrame request, Stream pipe, CancellationToken token) =>
        request.Topic switch
        {
            "probe" when instance != "Main" => Probe(request, pipe, token),
            "ui" => tray.HandleAsync(request, pipe, token),
            "system" => notifications.HandleAsync(request, pipe, token),
            "abi" => abi.HandleAsync(request, pipe, token),
            "ping" => ScopedServer.SendAsync(pipe, new(FrameKind.Result, "ping", ""), token),
            "cloud" when instance == "Main" => games.CloudAsync(request, pipe, token),
            "game" or "status" => games.HandleAsync(request, pipe, token),
            _ => throw new InvalidDataException(),
        };
}
