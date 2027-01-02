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
    private readonly object cloudStateGate = new();
    private CloudCoreType cloudLastType = CloudCoreType.None;
    private readonly StatePublisher cloudEvents = new(
        "cloud",
        "queue",
        JsonSerializer.SerializeToUtf8Bytes(
            new CloudMessageArgs(CloudCoreType.None),
            DesktopJson.Default.CloudMessageArgs
        )
    );
    private IKuroCloudGameContext? cloud;

    public readonly record struct ActivitySnapshot(
        int ActiveTransferCount,
        int RunningGameCount,
        string[] ActiveGameKeys,
        bool IsCloudQueueing
    );

    public ActivitySnapshot GetActivitySnapshot()
    {
        int activeTransfers = 0;
        int runningGames = 0;
        List<string> activeKeys = [];
        foreach (var pair in games)
        {
            if (!pair.Value.IsValueCreated || !pair.Value.Value.IsCompletedSuccessfully)
                continue;
            var g = pair.Value.Value.Result.Context;
            bool transferring =
                g.ProgressState.IsActive
                || g.DownloadState?.IsActive == true
                || g.ProdDownloadState?.IsActive == true;
            bool running = g.RuntimeState.IsRunning;
            if (transferring)
                activeTransfers++;
            if (running)
                runningGames++;
            if (transferring || running)
                activeKeys.Add(pair.Key);
        }

        bool cloudQueueing;
        lock (cloudStateGate)
            cloudQueueing = cloudLastType == CloudCoreType.QueueUp;

        return new ActivitySnapshot(
            activeTransfers,
            runningGames,
            activeKeys.Count == 0 ? [] : activeKeys.ToArray(),
            cloudQueueing
        );
    }

    public string BuildTrayTooltip()
    {
        string? transferLabel = null;
        double? transferPercent = null;
        string? speedText = null;
        string? runningLabel = null;
        TimeSpan? runningSession = null;
        int totalActive = 0;

        foreach (var pair in games)
        {
            if (!pair.Value.IsValueCreated || !pair.Value.Value.IsCompletedSuccessfully)
                continue;
            var g = pair.Value.Value.Result.Context;
            bool transferring =
                g.ProgressState.IsActive
                || g.DownloadState?.IsActive == true
                || g.ProdDownloadState?.IsActive == true;
            bool running = g.RuntimeState.IsRunning;

            if (transferring)
            {
                totalActive++;
                if (transferLabel is null)
                {
                    var tracker = g.ProgressState;
                    var action = tracker.LastArgs?.Type ?? tracker.CurrentAction;
                    bool isPaused =
                        tracker.IsPaused
                        || g.DownloadState?.IsPaused == true
                        || g.ProdDownloadState?.IsPaused == true;
                    string verb = isPaused
                        ? "已暂停"
                        : action switch
                        {
                            GameContextActionType.Download => "下载中",
                            GameContextActionType.Verify => "校验中",
                            GameContextActionType.Decompress or GameContextActionType.ZipDecompress => "解压中",
                            GameContextActionType.Preparing => "准备中",
                            GameContextActionType.CdnSelect => "选节点",
                            _ => "处理中",
                        };
                    transferLabel = $"{FormatChannelName(pair.Key)} {verb}";
                    transferPercent = tracker.Percentage;
                    double speed = action switch
                    {
                        GameContextActionType.Download => tracker.DownloadSpeed,
                        GameContextActionType.Verify => tracker.VerifySpeed,
                        GameContextActionType.Decompress => tracker.DiffSpeed,
                        GameContextActionType.ZipDecompress => tracker.ZipSpeed,
                        _ => 0,
                    };
                    speedText =
                        speed > 0
                            ? $"{Waves.Core.Services.GameProgressTracker.FormatBytes(speed)}/s"
                            : null;
                }
            }
            else if (running)
            {
                totalActive++;
                if (runningLabel is null)
                {
                    runningLabel = FormatChannelName(pair.Key);
                    runningSession = g.RuntimeState.SessionTime;
                }
            }
        }

        bool cloudQueueing;
        lock (cloudStateGate)
            cloudQueueing = cloudLastType == CloudCoreType.QueueUp;
        if (cloudQueueing)
            totalActive++;

        int extraCount = Math.Max(0, totalActive - 1);
        return Waves.Core.Helpers.DesktopTrayFormatter.FormatTrayTooltip(
            transferLabel,
            transferPercent,
            speedText,
            cloudQueueing,
            runningLabel,
            runningSession,
            extraCount
        );
    }

    private static string FormatChannelName(string key) =>
        key switch
        {
            "WavesMainGameContextV2" => "鸣潮官服",
            "WavesBiliBiliGameContextV2" => "鸣潮B服",
            "WavesGlobalGameContextV2" => "鸣潮国际服",
            "PunishMainGameContextV2" => "战双官服",
            "PunishBiliBiliGameContextV2" => "战双B服",
            "PunishTwGameContextV2" => "战双台服",
            "PunishGlobalGameContextV2" => "战双国际服",
            _ => key,
        };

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
        else if (frame.Key == "ack")
        {
            // 前端已消费一次性 OpeningWeb 或错误提示后将快照复位为 None，避免切页或重连时重放旧状态。
            lock (cloudStateGate)
            {
                if (cloudLastType is CloudCoreType.OpeningWeb or CloudCoreType.Message)
                {
                    cloudLastType = CloudCoreType.None;
                    cloudEvents.Publish(
                        JsonSerializer.SerializeToUtf8Bytes(
                            new CloudMessageArgs(CloudCoreType.None),
                            DesktopJson.Default.CloudMessageArgs
                        )
                    );
                }
            }
        }
        else if (frame.Key == "start")
        {
            var start = JsonSerializer.Deserialize(frame.Data!, DesktopJson.Default.CloudStart)!;
            await cloudGate.WaitAsync(token);
            try
            {
                if (cloud == null)
                {
                    // 后台不重复登录云游戏账号，避免顶掉前端会话；排队与取消仅使用前端传入的 start.Session。
                    var context = services.GetRequiredKeyedService<IKuroCloudGameContext>(
                        nameof(KuroCloudGameContext)
                    );
                    await context.InitAsync();
                    await context.CloudGameEventPublisher.SubscribeAsync(value =>
                    {
                        byte[] payload;
                        var eventType = value.Type;
                        try
                        {
                            payload = JsonSerializer.SerializeToUtf8Bytes(
                                value,
                                DesktopJson.Default.CloudMessageArgs
                            );
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine($"CloudMessageArgs serialize failed: {ex.GetType().Name}: {ex.Message}");
                            eventType = CloudCoreType.Message;
                            payload = JsonSerializer.SerializeToUtf8Bytes(
                                CloudMessageArgs.CreateMessage($"云游戏状态序列化失败：{ex.Message}"),
                                DesktopJson.Default.CloudMessageArgs
                            );
                        }
                        lock (cloudStateGate)
                        {
                            cloudLastType = eventType;
                            cloudEvents.Publish(payload);
                        }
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
