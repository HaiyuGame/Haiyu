using System.Collections.Concurrent;
using System.Text.Json;
using GrayExtension;
using Haiyu.IPC.Models;
using Haiyu.IPC.Server;
using Microsoft.Extensions.DependencyInjection;
using Waves.Core.Contracts;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.GameContext;
using Waves.Core.Models;
using Waves.Core.Models.CloudGame;
using Waves.Core.Models.Enums;
using Waves.Core.Services;
using Waves.Settings;

namespace Haiyu.DesktopLifeProgram.Services.Games;

internal sealed class GameHub(IServiceProvider services)
{
    private readonly ConcurrentDictionary<string, Lazy<Task<Entry>>> games = new();
    private readonly Lazy<Task> gray = new(() =>
        services.GetRequiredService<GrayOpenService>().InitAsync(AppSettings.GrayTestFile)
    );

    private readonly SemaphoreSlim cloudGate = new(1);
    private readonly StatePublisher cloudEvents = new(
        "cloud",
        "queue",
        JsonSerializer.SerializeToUtf8Bytes(
            new CloudMessageArgs(CloudCoreType.None),
            DesktopJson.Default.CloudMessageArgs
        )
    );
    private IKuroCloudGameContext? cloud;

    public async Task StopAsync()
    {
        var running = games
            .Values.Where(l => l.IsValueCreated && l.Value.IsCompletedSuccessfully)
            .Select(l => l.Value.Result.Context)
            .Where(g =>
                g.ProgressState.IsActive
                || g.DownloadState?.IsActive == true
                || g.ProdDownloadState?.IsActive == true
            );
        var pauses = running
            .Select(g => g.PauseDownloadAsync())
            .Cast<Task>()
            .Append(CancelCloudAsync());
        try
        {
            await Task.WhenAll(pauses).WaitAsync(TimeSpan.FromSeconds(6));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.GetType().Name);
        }
    }

    public async Task CancelCloudAsync()
    {
        await cloudGate.WaitAsync();
        try
        {
            if (cloud != null)
                await cloud.StopQueueAsync();
        }
        finally
        {
            cloudGate.Release();
        }
    }

    public async Task CloudAsync(LifeFrame frame, Stream pipe, CancellationToken token)
    {
        if (frame.Kind != FrameKind.Command)
        {
            await cloudEvents.ServeAsync(frame, pipe, token);
            return;
        }
        if (frame.Key == "cancel")
            await CancelCloudAsync();
        else if (frame.Key == "start")
        {
            var start = JsonSerializer.Deserialize(frame.Data!, DesktopJson.Default.CloudStart)!;
            await cloudGate.WaitAsync(token);
            try
            {
                if (cloud == null)
                {
                    await services.GetRequiredService<IWavesCloudGameService>().InitAsync();
                    var context = services.GetRequiredKeyedService<IKuroCloudGameContext>(
                        nameof(KuroCloudGameContext)
                    );
                    await context.InitAsync();
                    await context.CloudGameEventPublisher.SubscribeAsync(value =>
                    {
                        cloudEvents.Publish(
                            JsonSerializer.SerializeToUtf8Bytes(
                                value,
                                DesktopJson.Default.CloudMessageArgs
                            )
                        );
                        return default;
                    });
                    cloud = context;
                }
                await cloud.StartGameAsync(
                    start.Session,
                    start.Nodes,
                    start.Node,
                    start.Options,
                    start.PayType
                );
            }
            finally
            {
                cloudGate.Release();
            }
        }
        else
            throw new InvalidDataException();
        await ScopedServer.SendAsync(pipe, new(FrameKind.Result, "cloud", frame.Key), token);
    }

    private sealed record Entry(IGameContextV2 Context, StatePublisher Publisher, Action Refresh);

    private async Task<Entry> CreateAsync(string key)
    {
        await gray.Value;
        var game = services.GetRequiredKeyedService<IGameContextV2>(key);
        await game.InitAsync();
        var gate = new object();
        GameContextOutputArgs? progress = game.ProgressState.LastArgs;
        long progressVersion = progress == null ? 0 : 1;
        static TransferState? Snapshot(Waves.Core.Common.DownloadState? state) =>
            state == null
                ? null
                : new(
                    state.IsActive,
                    state.IsPaused,
                    state.CancelToken?.IsCancellationRequested == true
                );
        byte[] State() =>
            JsonSerializer.SerializeToUtf8Bytes(
                new DesktopState(
                    game.RuntimeState,
                    progress,
                    Snapshot(game.DownloadState),
                    Snapshot(game.ProdDownloadState),
                    progressVersion
                ),
                DesktopJson.Default.DesktopState
            );
        var publisher = new StatePublisher("game", key, State());
        game.RuntimeStateChanged += (_, _) =>
        {
            lock (gate)
                publisher.Publish(State());
        };
        await game.GameEventPublisher.SubscribeAsync(value =>
        {
            lock (gate)
            {
                progress = value;
                progressVersion++;
                publisher.Publish(State());
            }
            return default;
        });
        return new(
            game,
            publisher,
            () =>
            {
                lock (gate)
                    publisher.Publish(State());
            }
        );
    }

    public async Task HandleAsync(LifeFrame request, Stream pipe, CancellationToken token)
    {
        if (!GameContextFactory.GetAllLocalContextName().Contains(request.Key))
            throw new InvalidDataException();
        var lazy = games.GetOrAdd(
            request.Key,
            key => new Lazy<Task<Entry>>(() => CreateAsync(key))
        );
        var entry = await lazy.Value;
        if (request.Topic == "status" && request.Kind == FrameKind.Query)
        {
            var status = await entry.Context.GetGameContextStatusAsync(token);
            await ScopedServer.SendAsync(
                pipe,
                new(
                    FrameKind.State,
                    "status",
                    request.Key,
                    JsonSerializer.SerializeToUtf8Bytes(
                        status,
                        DesktopJson.Default.GameContextStatus
                    )
                ),
                token
            );
            return;
        }
        if (request.Kind != FrameKind.Command)
        {
            await entry.Publisher.ServeAsync(request, pipe, token);
            return;
        }
        var op =
            JsonSerializer.Deserialize(request.Data!, DesktopJson.Default.DesktopOperation)
            ?? throw new InvalidDataException();
        var game = entry.Context;
        bool accepted;
        switch (op.Action)
        {
            case "download":
                accepted = await game.StartDownloadTaskAsync(
                    op.Folder!,
                    op.Delete,
                    default,
                    op.Selection
                );
                break;
            case "repair":
                accepted = await game.RepairGameAsync(op.Delete, op.Skip, op.Selection);
                break;
            case "update":
                accepted = await game.UpdateGameResourceAsync(op.Folder, op.Selection);
                break;
            case "preload":
                accepted = await game.StartProdDownloadGameResourceAsync(op.Folder, op.Selection);
                break;
            case "pause":
                accepted = await game.PauseDownloadAsync();
                break;
            case "resume":
                accepted = await game.ResumeDownloadAsync();
                break;
            case "cancel":
                accepted = await game.StopCannelTaskAsync();
                break;
            case "speed":
                await game.SetDownloadSpeedAsync(op.Speed);
                accepted = true;
                break;
            case "launch":
                accepted = await game.StartGameAsync();
                break;
            case "stop":
                accepted = await game.StopGameAsync();
                break;
            case "advance":
                await game.AdvanceInstallGameResourceAsync(op.Selection);
                accepted = true;
                break;
            case "install":
                await game.StartInstallGameResource(op.Install!, op.Selection);
                accepted = true;
                break;
            default:
                throw new InvalidDataException();
        }
        entry.Refresh();
        await ScopedServer.SendAsync(
            pipe,
            new(FrameKind.Result, "game", request.Key, [accepted ? (byte)1 : (byte)0]),
            token
        );
    }
}
