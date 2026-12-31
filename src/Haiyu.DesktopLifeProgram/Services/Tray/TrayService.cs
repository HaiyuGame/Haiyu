using System.Diagnostics;
using System.Threading.Channels;
using Haiyu.DesktopLifeProgram.Services.Games;
using Haiyu.IPC.Models;
using Haiyu.IPC.Server;
using Microsoft.Extensions.Hosting;

namespace Haiyu.DesktopLifeProgram.Services.Tray;

internal sealed class TrayService(
    GameHub games,
    Services.Abi.AbiHost abi,
    IHostApplicationLifetime lifetime
) : IHostedService
{
    private readonly object gate = new();
    private Channel<string>? ui;
    private readonly NativeTray tray = new();
    private long lastLaunch;
    private int stopping;

    public Task StartAsync(CancellationToken token)
    {
        tray.Start(Action);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken token)
    {
        tray.Stop();
        await games.StopAsync().WaitAsync(token);
        try
        {
            await abi.DisposeAsync().AsTask().WaitAsync(token);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetType().Name);
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(500);
            Process.GetCurrentProcess().Kill();
        });
    }

    private void Action(int id)
    {
        if (id == 3)
        {
            _ = ShutdownAsync();
            return;
        }
        lock (gate)
        {
            if (Volatile.Read(ref stopping) != 0)
                return;
            if (ui?.Writer.TryWrite(id == 1 ? "show" : "exit") == true || id != 1)
                return;
            long now = Environment.TickCount64;
            if (lastLaunch != 0 && now - lastLaunch < 3000)
                return;
            lastLaunch = now;
            var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Haiyu.exe"));
            if (File.Exists(path))
                Process
                    .Start(
                        new ProcessStartInfo(path)
                        {
                            WorkingDirectory = Path.GetDirectoryName(path)!,
                        }
                    )
                    ?.Dispose();
        }
    }

    private async Task ShutdownAsync()
    {
        if (Interlocked.Exchange(ref stopping, 1) != 0)
            return;
        Channel<string>? target;
        lock (gate)
        {
            target = ui;
            target?.Writer.TryWrite("shutdown");
        }
        if (target != null)
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!wait.IsCancellationRequested)
            {
                lock (gate)
                    if (ui != target)
                        break;
                await Task.Delay(50);
            }
        }
        lifetime.StopApplication();
    }

    public async Task HandleAsync(LifeFrame request, Stream pipe, CancellationToken token)
    {
        if (request.Kind == FrameKind.Command && request.Key == "shutdown")
        {
            await ScopedServer.SendAsync(pipe, new(FrameKind.Result, "ui", "shutdown"), token);
            _ = ShutdownAsync();
            return;
        }
        if (request.Kind != FrameKind.Subscribe || request.Key != "window")
            throw new InvalidDataException();
        var channel = Channel.CreateBounded<string>(16);
        lock (gate)
        {
            ui?.Writer.TryComplete();
            ui = channel;
            if (stopping != 0)
                channel.Writer.TryWrite("shutdown");
        }
        try
        {
            await foreach (var command in channel.Reader.ReadAllAsync(token))
                await ScopedServer.SendAsync(pipe, new(FrameKind.Event, "ui", command), token);
        }
        finally
        {
            lock (gate)
                if (ui == channel)
                    ui = null;
        }
    }
}
