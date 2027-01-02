using Waves.Core.Contracts;
using Waves.Core.Helpers;
using Waves.Core.Models;
using Waves.Core.Models.Enums;
using Waves.Core.Services;
using Waves.Core.Services.CloudGameServices;

namespace Haiyu.DynamicIsland.Models.GameTask;

/// <summary>
/// 单个 <see cref="IGameContextV2"/> 活跃核心任务的只读展示快照
/// </summary>
public sealed class GameTaskSnapshot
{
    public const string CloudWavesContextKey = "cloud:waves";
    public static readonly Color DownloadAccent = Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8);
    public static readonly Color VerifyAccent = Color.FromArgb(0xFF, 0xA8, 0x55, 0xF7);
    public static readonly Color DecompressAccent = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81);
    public static readonly Color GamingAccent = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81);
    public static readonly Color CloudAccent = Color.FromArgb(0xFF, 0x0E, 0xA5, 0xE9);
    public static readonly Color WarningAccent = Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B);
    public static readonly Color PreparingAccent = Color.FromArgb(0xFF, 0x60, 0xA5, 0xFA);

    public required string ContextKey { get; init; }

    public required GameType GameType { get; init; }

    public required string TitleText { get; init; }

    public required string IconUri { get; init; }

    public required bool IsPredownload { get; init; }

    public required bool IsPaused { get; init; }

    public bool IsGameSession { get; init; }

    public bool IsCloud { get; init; }

    public string Metric1Label { get; init; } = "当前速率";

    public string Metric2Label { get; init; } = "预计剩余";

    public string Metric3Label { get; init; } = "数据容量";

    public required GameContextActionType ActionType { get; init; }

    public required string ActionLabel { get; init; }

    public required string ActionGlyph { get; init; }

    public required Color AccentColor { get; init; }

    public required bool IsIndeterminate { get; init; }

    public required double ProgressPercent { get; init; }

    public required string StepHeaderText { get; init; }

    public required string StepDetailText { get; init; }

    public required string SpeedText { get; init; }

    public required string RemainingTimeText { get; init; }

    public required string DataSizeText { get; init; }

    public required IReadOnlyList<(int Index, string Name, bool IsCompleted, bool IsCurrent)> Steps { get; init; }

    /// <summary>
    /// 从正在运行的游戏会话状态构建只读灵动岛实时计时快照。
    /// </summary>
    public static GameTaskSnapshot FromRunningSession(
        IGameContextV2 context,
        ServerDisplay server,
        string gameName,
        string iconUri,
        GameRuntimeState runtimeState
    )
    {
        string title = string.IsNullOrWhiteSpace(server.Display)
            ? gameName
            : $"{gameName} · {server.Display}";
        var session = runtimeState.SessionTime < TimeSpan.Zero ? TimeSpan.Zero : runtimeState.SessionTime;
        var total = runtimeState.TotalTime < TimeSpan.Zero ? TimeSpan.Zero : runtimeState.TotalTime;
        return new GameTaskSnapshot
        {
            ContextKey = server.Key,
            GameType = context.GameType,
            TitleText = title,
            IconUri = iconUri,
            IsPredownload = false,
            IsPaused = false,
            IsGameSession = true,
            ActionType = GameContextActionType.None,
            ActionLabel = "游戏中",
            ActionGlyph = "\uE7FC",
            AccentColor = GamingAccent,
            IsIndeterminate = false,
            ProgressPercent = 100.0,
            StepHeaderText = "本次游玩会话",
            StepDetailText = "后台正在记录游玩时长",
            Metric1Label = "本次时长",
            SpeedText = DesktopTrayFormatter.FormatUptime(session),
            Metric2Label = "累计游玩",
            RemainingTimeText = DesktopTrayFormatter.FormatPlayDuration(total),
            Metric3Label = "运行状态",
            DataSizeText = "运行中",
            Steps = Array.Empty<(int, string, bool, bool)>(),
        };
    }

    /// <summary>
    /// 从云鸣潮排号跟踪器构建灵动岛实时排队快照。
    /// </summary>
    public static GameTaskSnapshot FromCloudQueue(CloudGameProcessTracker tracker)
    {
        string queueText = tracker.QueueQty > 0 ? $"第 {tracker.QueueQty} 位" : "排队中";
        string waitText = tracker.QueueWaitSecond > 0
            ? $"约 {DesktopTrayFormatter.FormatUptime(TimeSpan.FromSeconds(tracker.QueueWaitSecond))}"
            : "计算中";
        string regionText = string.IsNullOrWhiteSpace(tracker.CurrentRegion)
            ? "默认节点"
            : tracker.CurrentRegion.Trim();

        return new GameTaskSnapshot
        {
            ContextKey = CloudWavesContextKey,
            GameType = GameType.Waves,
            TitleText = "云鸣潮 · 排号队列",
            IconUri = "ms-appx:///Assets/GameIcons/wavescloud.ico",
            IsPredownload = false,
            IsPaused = false,
            IsGameSession = true,
            IsCloud = true,
            ActionType = GameContextActionType.None,
            ActionLabel = "排队中",
            ActionGlyph = "\uE753",
            AccentColor = CloudAccent,
            IsIndeterminate = false,
            ProgressPercent = 100.0,
            StepHeaderText = "云游戏排队中",
            StepDetailText = string.IsNullOrWhiteSpace(tracker.Message)
                ? "点击跳转至云鸣潮页面查看详情"
                : tracker.Message.Trim(),
            Metric1Label = "当前排位",
            SpeedText = queueText,
            Metric2Label = "预计等待",
            RemainingTimeText = waitText,
            Metric3Label = "当前节点",
            DataSizeText = regionText,
            Steps = Array.Empty<(int, string, bool, bool)>(),
        };
    }

    /// <summary>
    /// 从 <see cref="GameProgressTracker"/> 的当前状态构建只读 UI 快照，修剪成灵动岛展示数据
    /// </summary>
    public static GameTaskSnapshot FromTracker(
        IGameContextV2 context,
        ServerDisplay server,
        string gameName,
        string iconUri,
        GameProgressTracker tracker,
        bool preferDownload
    )
    {
        var args = tracker.LastArgs;
        var actionType = args?.Type is { } lastType && lastType != GameContextActionType.TipMessage
            ? lastType
            : tracker.CurrentAction;
        bool isPaused = tracker.IsPaused || (args?.IsPause ?? false);
        bool isPredownload = tracker.Prod || (args?.Prod ?? false);

        if (!isPaused && actionType == GameContextActionType.Verify && preferDownload)
        {
            actionType = GameContextActionType.Download;
        }

        (Color accent, string glyph, string label) = ResolveActionPresentation(actionType, isPaused);

        bool isPreparingStage = actionType is GameContextActionType.Preparing or GameContextActionType.CdnSelect;
        bool isBottomDeleteStage = actionType == GameContextActionType.BottomText;
        int fileCurrent = args?.CurrentFile ?? 0;
        int fileTotal = args?.FileTotal ?? 0;

        bool isIndeterminate = !isPaused
            && (isPreparingStage
                || (isBottomDeleteStage && fileTotal <= 0)
                || (!isBottomDeleteStage && tracker.TotalBytes <= 0));

        double progressPercent;
        if (isBottomDeleteStage && fileTotal > 0)
        {
            progressPercent = Math.Clamp(fileCurrent * 100.0 / fileTotal, 0.0, 100.0);
        }
        else
        {
            double raw = tracker.Percentage;
            progressPercent = double.IsFinite(raw) ? Math.Clamp(raw, 0.0, 100.0) : 0.0;
        }

        var allSteps = tracker.AllSteps ?? [];
        int safeStepIndex = allSteps.Count > 0
            ? Math.Clamp(tracker.CurrentStepIndex, 0, allSteps.Count - 1)
            : -1;
        string stepHeader = allSteps.Count > 0
            ? $"任务步骤 ({safeStepIndex + 1}/{allSteps.Count})"
            : "任务步骤 (0/0)";

        string stepDetail = ResolveStepDetail(actionType, allSteps, safeStepIndex, tracker, args);

        string speedText;
        if (isPaused || isPreparingStage || isBottomDeleteStage)
        {
            speedText = "----";
        }
        else
        {
            double effectiveSpeed = actionType switch
            {
                GameContextActionType.Download => tracker.DownloadSpeed,
                GameContextActionType.Verify => tracker.VerifySpeed,
                GameContextActionType.Decompress => tracker.DiffSpeed,
                GameContextActionType.ZipDecompress => tracker.ZipSpeed,
                _ => 0.0,
            };
            speedText = effectiveSpeed > 0.0
                ? $"{GameProgressTracker.FormatBytes(effectiveSpeed)}/s"
                : "----";
        }

        string remainingTime = isPaused || isPreparingStage || isBottomDeleteStage
            ? "----"
            : string.IsNullOrWhiteSpace(tracker.RemainingTimeText)
                ? "----"
                : tracker.RemainingTimeText;

        string dataSizeText;
        if (isBottomDeleteStage && fileTotal > 0)
        {
            dataSizeText = $"{fileCurrent} / {fileTotal} 项";
        }
        else if (tracker.TotalBytes > 0)
        {
            dataSizeText =
                $"{GameProgressTracker.FormatBytes(tracker.CurrentBytes)} / {GameProgressTracker.FormatBytes(tracker.TotalBytes)}";
        }
        else
        {
            dataSizeText = "---- / ----";
        }

        IReadOnlyList<(int Index, string Name, bool IsCompleted, bool IsCurrent)> stepData;
        if (allSteps.Count > 0)
        {
            var stepList = new List<(int, string, bool, bool)>(allSteps.Count);
            for (int i = 0; i < allSteps.Count; i++)
            {
                stepList.Add((i + 1, allSteps[i], i < safeStepIndex, i == safeStepIndex));
            }
            stepData = stepList;
        }
        else
        {
            stepData = Array.Empty<(int, string, bool, bool)>();
        }

        string title = string.IsNullOrWhiteSpace(server.Display)
            ? gameName
            : $"{gameName} · {server.Display}";

        return new GameTaskSnapshot
        {
            ContextKey = server.Key,
            GameType = context.GameType,
            TitleText = title,
            IconUri = iconUri,
            IsPredownload = isPredownload,
            IsPaused = isPaused,
            ActionType = actionType,
            ActionLabel = label,
            ActionGlyph = glyph,
            AccentColor = accent,
            IsIndeterminate = isIndeterminate,
            ProgressPercent = progressPercent,
            StepHeaderText = stepHeader,
            StepDetailText = stepDetail,
            SpeedText = speedText,
            RemainingTimeText = remainingTime,
            DataSizeText = dataSizeText,
            Steps = stepData,
        };
    }

    private static (Color Accent, string Glyph, string Label) ResolveActionPresentation(
        GameContextActionType actionType,
        bool isPaused
    )
    {
        if (isPaused)
        {
            return (WarningAccent, "\uE769", "已暂停");
        }

        return actionType switch
        {
            GameContextActionType.Download => (DownloadAccent, "\uE896", "下载中"),
            GameContextActionType.Verify => (VerifyAccent, "\uE73E", "校验中"),
            GameContextActionType.Decompress or GameContextActionType.ZipDecompress =>
                (DecompressAccent, "\uF012", "解压中"),
            GameContextActionType.Preparing => (PreparingAccent, "\uE895", "准备中"),
            GameContextActionType.CdnSelect => (PreparingAccent, "\uE704", "选节点"),
            GameContextActionType.BottomText => (WarningAccent, "\uE74D", "清理中"),
            _ => (DownloadAccent, "\uE896", "处理中"),
        };
    }

    private static string ResolveStepDetail(
        GameContextActionType actionType,
        IReadOnlyList<string> allSteps,
        int safeStepIndex,
        GameProgressTracker tracker,
        GameContextOutputArgs? args
    )
    {
        if (safeStepIndex >= 0 && safeStepIndex < allSteps.Count && !string.IsNullOrWhiteSpace(allSteps[safeStepIndex]))
        {
            return allSteps[safeStepIndex];
        }

        if (!string.IsNullOrWhiteSpace(tracker.CurrentStepTip))
        {
            return tracker.CurrentStepTip.Trim();
        }

        if (args is not null && !string.IsNullOrWhiteSpace(args.TipMessage))
        {
            return args.TipMessage.Trim();
        }

        return actionType switch
        {
            GameContextActionType.CdnSelect => "正在选择最优 CDN 节点…",
            GameContextActionType.Preparing => "正在获取资源列表…",
            GameContextActionType.BottomText => "正在清理冗余文件…",
            _ => "正在执行任务…",
        };
    }
}
