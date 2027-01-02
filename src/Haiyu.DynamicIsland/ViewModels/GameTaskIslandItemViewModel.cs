using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.Models;
using Haiyu.DynamicIsland.Models.GameTask;
using Haiyu.DynamicIsland.Views.GameTask.Services;
using Waves.Core.Models.Enums;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 游戏核心任务状态胶囊 ViewModel（固定 3 级优先级、懒加载、纯只读消息展示 + 一键跳转）。
/// 已移除活动文件模块；所有属性仅在值变化时通知绑定层，步骤列表采用就地增量更新。
/// </summary>
public sealed partial class GameTaskIslandItemViewModel
    : DynamicIslandCapsuleViewModelBase
{
    private readonly List<GameTaskSnapshot> _tasks = new();
    private int _currentIndex;
    private string _lastIconUri = string.Empty;

    private ImageSource? _gameIconSource;
    private string _titleText = "游戏任务";
    private string _actionLabel = "处理中";
    private string _actionGlyph = "\uE896";
    private Color _currentAccentColor = GameTaskSnapshot.DownloadAccent;
    private Visibility _predownloadVisibility = Visibility.Collapsed;
    private bool _isIndeterminate = true;
    private double _progressPercent;
    private string _progressPercentText = "----";
    private string _compactPercentText = string.Empty;
    private Visibility _compactPercentVisibility = Visibility.Collapsed;
    private Visibility _compactSpinnerVisibility = Visibility.Visible;
    private string _compactSpeedText = string.Empty;
    private Visibility _compactSpeedVisibility = Visibility.Collapsed;
    private string _stepHeaderText = "任务步骤 (0/0)";
    private string _stepDetailText = "正在执行任务…";
    private string _metric1Label = "当前速率";
    private string _metric2Label = "预计剩余";
    private string _metric3Label = "数据容量";
    private Visibility _progressBarVisibility = Visibility.Visible;
    private Visibility _progressPercentVisibility = Visibility.Visible;
    private string _speedText = "----";
    private string _remainingTimeText = "----";
    private string _dataSizeText = "---- / ----";
    private int _taskCount;
    private Visibility _multipleTaskVisibility = Visibility.Collapsed;
    private string _extraTaskCountText = string.Empty;
    private string _pageIndicatorText = "0 / 0";
    private Visibility _hasMultipleActiveVisibility = Visibility.Collapsed;
    private bool _canExtend;
    private Visibility _canExtendVisibility = Visibility.Collapsed;
    private Visibility _hasStepsVisibility = Visibility.Collapsed;
    private Visibility _canTogglePauseVisibility = Visibility.Collapsed;
    private string _pauseResumeLabel = "暂停";
    private string _pauseResumeGlyph = "\uE769";

    public GameTaskIslandItemViewModel(IDynamicIslandService islandService)
        : base(islandService)
    {
        AccentColor = GameTaskSnapshot.DownloadAccent;
    }

    public override string Id => GameTaskCapsuleCoordinator.CapsuleId;

    public override string Kind => GameTaskCapsuleCoordinator.CapsuleKind;

    public override DynamicIslandPriority Priority => DynamicIslandPriority.Status;

    public override bool IsPreloaded => false;

    public override bool CanExtend => _canExtend;

    public GameTaskSnapshot? CurrentTask =>
        _tasks.Count > 0 && _currentIndex >= 0 && _currentIndex < _tasks.Count
            ? _tasks[_currentIndex]
            : null;

    public ImageSource? GameIconSource => _gameIconSource;

    public string TitleText => _titleText;

    public string ActionLabel => _actionLabel;

    public string ActionGlyph => _actionGlyph;

    public Color CurrentAccentColor => _currentAccentColor;

    public Visibility PredownloadVisibility => _predownloadVisibility;

    public bool IsIndeterminate => _isIndeterminate;

    public double ProgressPercent => _progressPercent;

    public string ProgressPercentText => _progressPercentText;

    public string CompactPercentText => _compactPercentText;

    public Visibility CompactPercentVisibility => _compactPercentVisibility;

    public Visibility CompactSpinnerVisibility => _compactSpinnerVisibility;

    public string CompactSpeedText => _compactSpeedText;

    public Visibility CompactSpeedVisibility => _compactSpeedVisibility;

    public string StepHeaderText => _stepHeaderText;

    public string StepDetailText => _stepDetailText;

    public string Metric1Label => _metric1Label;

    public string Metric2Label => _metric2Label;

    public string Metric3Label => _metric3Label;

    public Visibility ProgressBarVisibility => _progressBarVisibility;

    public Visibility ProgressPercentVisibility => _progressPercentVisibility;

    public string SpeedText => _speedText;

    public string RemainingTimeText => _remainingTimeText;

    public string DataSizeText => _dataSizeText;

    public int TaskCount => _taskCount;

    public Visibility MultipleTaskVisibility => _multipleTaskVisibility;

    public string ExtraTaskCountText => _extraTaskCountText;

    public string PageIndicatorText => _pageIndicatorText;

    public Visibility HasMultipleActiveVisibility => _hasMultipleActiveVisibility;

    public Visibility CanExtendVisibility => _canExtendVisibility;

    public ObservableCollection<GameTaskStepItem> Steps { get; } = new();

    public Visibility HasStepsVisibility => _hasStepsVisibility;

    public Visibility CanTogglePauseVisibility => _canTogglePauseVisibility;

    public string PauseResumeLabel => _pauseResumeLabel;

    public string PauseResumeGlyph => _pauseResumeGlyph;

    public void UpsertTask(GameTaskSnapshot snapshot)
    {
        if (IsDisposed || snapshot is null)
        {
            return;
        }

        int existingIndex = _tasks.FindIndex(item =>
            string.Equals(item.ContextKey, snapshot.ContextKey, StringComparison.Ordinal)
        );

        bool addedNew = false;
        if (existingIndex >= 0)
        {
            _tasks[existingIndex] = snapshot;
        }
        else
        {
            _tasks.Add(snapshot);
            addedNew = true;
            if (_tasks.Count == 1)
            {
                _currentIndex = 0;
            }
        }

        if (addedNew && _tasks.Count > 1)
        {
            UpdateTaskCountProperties();
            return;
        }

        if (existingIndex < 0 || existingIndex == _currentIndex)
        {
            SyncCurrentPresentation();
        }
    }

    /// <summary>
    /// 移除指定游戏上下文的任务快照，返回是否仍有活跃任务。
    /// </summary>
    public bool RemoveTask(string contextKey)
    {
        if (IsDisposed || string.IsNullOrWhiteSpace(contextKey))
        {
            return _tasks.Count > 0;
        }

        int existingIndex = _tasks.FindIndex(item =>
            string.Equals(item.ContextKey, contextKey, StringComparison.Ordinal)
        );
        if (existingIndex >= 0)
        {
            bool removedCurrent = existingIndex == _currentIndex;
            _tasks.RemoveAt(existingIndex);
            if (_currentIndex >= _tasks.Count)
            {
                _currentIndex = Math.Max(0, _tasks.Count - 1);
            }
            else if (existingIndex < _currentIndex)
            {
                _currentIndex--;
            }

            if (removedCurrent || _tasks.Count == 0)
            {
                SyncCurrentPresentation();
            }
            else
            {
                UpdateTaskCountProperties();
            }
        }

        return _tasks.Count > 0;
    }

    protected override void OnStateChanged(DynamicIslandState state)
    {
        var nextMultiVis = HasMultipleActive ? Visibility.Visible : Visibility.Collapsed;
        SetProperty(ref _hasMultipleActiveVisibility, nextMultiVis, nameof(HasMultipleActiveVisibility));

        if (state == DynamicIslandState.Extended && CurrentTask is { Steps.Count: > 0 } current)
        {
            SyncStepsInPlace(current.Steps);
        }
        else if (state != DynamicIslandState.Extended && Steps.Count > 0)
        {
            Steps.Clear();
            SetProperty(ref _hasStepsVisibility, Visibility.Collapsed, nameof(HasStepsVisibility));
        }
    }

    [RelayCommand]
    private void TogglePauseResume()
    {
        var task = CurrentTask;
        if (task is not { IsGameSession: false, IsCloud: false } || IsDisposed)
        {
            return;
        }

        Messenger.Send(new ToggleGameTaskPauseMessage(task.ContextKey, !task.IsPaused));
    }

    [RelayCommand]
    private void OpenTaskPage()
    {
        var task = CurrentTask;
        if (task is null || IsDisposed)
        {
            return;
        }

        Messenger.Send(new NavigateToGameTaskMessage(task.GameType, task.ContextKey, task.IsCloud));
        SetIslandState(DynamicIslandState.Compact);
    }

    [RelayCommand]
    private void PreviousTask()
    {
        if (_tasks.Count <= 1)
        {
            return;
        }

        _currentIndex = (_currentIndex - 1 + _tasks.Count) % _tasks.Count;
        SyncCurrentPresentation();
    }

    [RelayCommand]
    private void NextTask()
    {
        if (_tasks.Count <= 1)
        {
            return;
        }

        _currentIndex = (_currentIndex + 1) % _tasks.Count;
        SyncCurrentPresentation();
    }

    private void SyncCurrentPresentation()
    {
        var current = CurrentTask;
        var nextAccent = current?.AccentColor ?? GameTaskSnapshot.DownloadAccent;
        if (AccentColor != nextAccent)
        {
            AccentColor = nextAccent;
        }
        SetProperty(ref _currentAccentColor, nextAccent, nameof(CurrentAccentColor));

        string iconUri = current?.IconUri ?? string.Empty;
        if (!string.Equals(_lastIconUri, iconUri, StringComparison.Ordinal))
        {
            _lastIconUri = iconUri;
            var nextIcon = string.IsNullOrEmpty(iconUri)
                ? null
                : DynamicIslandGameIconCache.GetByUri(iconUri);
            SetProperty(ref _gameIconSource, nextIcon, nameof(GameIconSource));
        }

        SetProperty(ref _titleText, current?.TitleText ?? "游戏任务", nameof(TitleText));
        SetProperty(ref _actionLabel, current?.ActionLabel ?? "处理中", nameof(ActionLabel));
        SetProperty(ref _actionGlyph, current?.ActionGlyph ?? "\uE896", nameof(ActionGlyph));
        SetProperty(
            ref _predownloadVisibility,
            current?.IsPredownload == true ? Visibility.Visible : Visibility.Collapsed,
            nameof(PredownloadVisibility)
        );

        bool nextIndeterminate = current?.IsIndeterminate ?? true;
        bool isGameSession = current?.IsGameSession == true;
        double nextPercent = current?.ProgressPercent ?? 0.0;
        SetProperty(ref _isIndeterminate, nextIndeterminate, nameof(IsIndeterminate));
        SetProperty(ref _progressPercent, nextPercent, nameof(ProgressPercent));
        SetProperty(
            ref _progressBarVisibility,
            isGameSession ? Visibility.Collapsed : Visibility.Visible,
            nameof(ProgressBarVisibility)
        );
        SetProperty(
            ref _progressPercentVisibility,
            isGameSession ? Visibility.Collapsed : Visibility.Visible,
            nameof(ProgressPercentVisibility)
        );
        SetProperty(
            ref _progressPercentText,
            isGameSession ? string.Empty : (nextIndeterminate ? "----" : $"{nextPercent:0.#}%"),
            nameof(ProgressPercentText)
        );
        SetProperty(
            ref _compactPercentText,
            isGameSession || nextIndeterminate ? string.Empty : $"{Math.Round(nextPercent):0}%",
            nameof(CompactPercentText)
        );
        SetProperty(
            ref _compactPercentVisibility,
            isGameSession || nextIndeterminate ? Visibility.Collapsed : Visibility.Visible,
            nameof(CompactPercentVisibility)
        );
        SetProperty(
            ref _compactSpinnerVisibility,
            !isGameSession && nextIndeterminate ? Visibility.Visible : Visibility.Collapsed,
            nameof(CompactSpinnerVisibility)
        );

        SetProperty(ref _metric1Label, current?.Metric1Label ?? "当前速率", nameof(Metric1Label));
        SetProperty(ref _metric2Label, current?.Metric2Label ?? "预计剩余", nameof(Metric2Label));
        SetProperty(ref _metric3Label, current?.Metric3Label ?? "数据容量", nameof(Metric3Label));

        string speedText = current?.SpeedText ?? "----";
        string compactSpeed = !string.IsNullOrEmpty(speedText) && !string.Equals(speedText, "----", StringComparison.Ordinal)
            ? speedText
            : string.Empty;
        SetProperty(ref _speedText, speedText, nameof(SpeedText));
        SetProperty(ref _compactSpeedText, compactSpeed, nameof(CompactSpeedText));
        SetProperty(
            ref _compactSpeedVisibility,
            string.IsNullOrEmpty(compactSpeed) ? Visibility.Collapsed : Visibility.Visible,
            nameof(CompactSpeedVisibility)
        );

        SetProperty(ref _stepHeaderText, current?.StepHeaderText ?? "任务步骤 (0/0)", nameof(StepHeaderText));
        SetProperty(ref _stepDetailText, current?.StepDetailText ?? "正在执行任务…", nameof(StepDetailText));
        SetProperty(ref _remainingTimeText, current?.RemainingTimeText ?? "----", nameof(RemainingTimeText));
        SetProperty(ref _dataSizeText, current?.DataSizeText ?? "---- / ----", nameof(DataSizeText));

        bool canTogglePause =
            current is { IsGameSession: false, IsCloud: false }
            && current.ActionType is GameContextActionType.Download
                or GameContextActionType.Verify
                or GameContextActionType.Decompress
                or GameContextActionType.ZipDecompress;
        SetProperty(
            ref _canTogglePauseVisibility,
            canTogglePause ? Visibility.Visible : Visibility.Collapsed,
            nameof(CanTogglePauseVisibility)
        );
        SetProperty(
            ref _pauseResumeLabel,
            current?.IsPaused == true ? "继续" : "暂停",
            nameof(PauseResumeLabel)
        );
        SetProperty(
            ref _pauseResumeGlyph,
            current?.IsPaused == true ? "\uE768" : "\uE769",
            nameof(PauseResumeGlyph)
        );

        bool hasSteps = current is { Steps.Count: > 0 };
        SetProperty(ref _canExtend, hasSteps, nameof(CanExtend));
        SetProperty(
            ref _canExtendVisibility,
            hasSteps ? Visibility.Visible : Visibility.Collapsed,
            nameof(CanExtendVisibility)
        );

        var nextMultiActiveVis = HasMultipleActive ? Visibility.Visible : Visibility.Collapsed;
        SetProperty(ref _hasMultipleActiveVisibility, nextMultiActiveVis, nameof(HasMultipleActiveVisibility));

        UpdateTaskCountProperties();

        if (IslandService.CurrentState == DynamicIslandState.Extended && current is not null)
        {
            SyncStepsInPlace(current.Steps);
        }
        else if (Steps.Count > 0)
        {
            Steps.Clear();
            SetProperty(ref _hasStepsVisibility, Visibility.Collapsed, nameof(HasStepsVisibility));
        }
    }

    private void UpdateTaskCountProperties()
    {
        int count = _tasks.Count;
        SetProperty(ref _taskCount, count, nameof(TaskCount));
        SetProperty(
            ref _multipleTaskVisibility,
            count > 1 ? Visibility.Visible : Visibility.Collapsed,
            nameof(MultipleTaskVisibility)
        );
        SetProperty(
            ref _extraTaskCountText,
            count > 1 ? $"+{count - 1}" : string.Empty,
            nameof(ExtraTaskCountText)
        );
        SetProperty(
            ref _pageIndicatorText,
            count > 0 ? $"{_currentIndex + 1} / {count}" : "0 / 0",
            nameof(PageIndicatorText)
        );
    }

    private void SyncStepsInPlace(
        IReadOnlyList<(int Index, string Name, bool IsCompleted, bool IsCurrent)> nextSteps
    )
    {
        int targetCount = nextSteps.Count;
        for (int i = 0; i < targetCount; i++)
        {
            var data = nextSteps[i];
            if (i < Steps.Count)
            {
                Steps[i].Update(data.Index, data.Name, data.IsCompleted, data.IsCurrent);
            }
            else
            {
                Steps.Add(new GameTaskStepItem(data.Index, data.Name, data.IsCompleted, data.IsCurrent));
            }
        }

        while (Steps.Count > targetCount)
        {
            Steps.RemoveAt(Steps.Count - 1);
        }

        SetProperty(
            ref _hasStepsVisibility,
            Steps.Count > 0 ? Visibility.Visible : Visibility.Collapsed,
            nameof(HasStepsVisibility)
        );
    }

    protected override void OnDisposing()
    {
        _tasks.Clear();
        Steps.Clear();
        _gameIconSource = null;
        _lastIconUri = string.Empty;
    }
}
