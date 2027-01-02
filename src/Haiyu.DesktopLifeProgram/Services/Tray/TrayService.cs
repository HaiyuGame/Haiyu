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
    private CancellationTokenSource? _tooltipCts;
    private Task? _tooltipLoop;
    private string? _lastTooltip;

    public Task StartAsync(CancellationToken token)
    {
        tray.Start(Action);
        _tooltipCts = new CancellationTokenSource();
        _tooltipLoop = RunTooltipLoopAsync(_tooltipCts.Token);
        return Task.CompletedTask;
    }

    private async Task RunTooltipLoopAsync(CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
            do
            {
                var tip = games.BuildTrayTooltip();
                if (!string.Equals(tip, _lastTooltip, StringComparison.Ordinal))
                {
                    _lastTooltip = tip;
                    tray.UpdateTooltip(tip);
                }
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetType().Name);
        }
    }

    public async Task StopAsync(CancellationToken token)
    {
        if (_tooltipCts is not null)
        {
            await _tooltipCts.CancelAsync();
            if (_tooltipLoop is not null)
            {
                try
                {
                    await _tooltipLoop.WaitAsync(token);
                }
                catch { }
            }
            _tooltipCts.Dispose();
            _tooltipCts = null;
            _tooltipLoop = null;
        }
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
