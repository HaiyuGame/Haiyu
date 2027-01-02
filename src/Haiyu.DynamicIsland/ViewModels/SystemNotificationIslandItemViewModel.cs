using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.Models;
using Haiyu.DynamicIsland.Models.Notification;
using Haiyu.DynamicIsland.Views.Notification.Services;
using Waves.Api.Models;
using Waves.Api.Models.Messanger;
using Windows.ApplicationModel.DataTransfer;

namespace Haiyu.DynamicIsland.ViewModels;

public sealed partial class SystemNotificationIslandItemViewModel
    : DynamicIslandCapsuleViewModelBase
{
    private const int MaxActiveNotifications = 20;
    private const double TimerIntervalSeconds = 0.2;
    private const double ResumeMinGraceSeconds = 1.5;

    private DispatcherQueueTimer? _countdownTimer;
    private int _currentIndex;
    private bool _isTimerPaused;

    public SystemNotificationIslandItemViewModel(IDynamicIslandService islandService)
        : base(islandService)
    {
        AccentColor = SystemNotificationItem.InfoAccent;
        Messenger.Register<
            SystemNotificationIslandItemViewModel,
            DismissSystemNotificationItemMessage
        >(this, static (recipient, message) => recipient.RemoveItem(message.Item));
        Messenger.Register<SystemNotificationIslandItemViewModel, SystemMessageClose>(
            this,
            static (recipient, message) => recipient.RemoveBySourceModel(message.Message)
        );
    }

    public event Action? EmptyCleared;

    public override string Id => SystemNotificationCapsuleCoordinator.CapsuleId;

    public override string Kind => SystemNotificationCapsuleCoordinator.CapsuleKind;

    public override DynamicIslandPriority Priority => DynamicIslandPriority.Notification;

    public override bool IsPreloaded => false;

    public override bool CanExtend => Notifications.Count > 1;

    /// <summary>
    /// 当前活跃的通知队列（最新消息位于索引 0）。
    /// </summary>
    public ObservableCollection<SystemNotificationItem> Notifications { get; } = new();

    public int CurrentIndex
    {
        get => _currentIndex;
        private set
        {
            int clamped =
                Notifications.Count == 0 ? 0 : Math.Clamp(value, 0, Notifications.Count - 1);
            if (_currentIndex != clamped)
            {
                _currentIndex = clamped;
                OnPropertyChanged();
            }
        }
    }

    public SystemNotificationItem? CurrentNotification =>
        Notifications.Count > 0 && _currentIndex >= 0 && _currentIndex < Notifications.Count
            ? Notifications[_currentIndex]
            : null;

    public string CurrentTitle => CurrentNotification?.Title ?? "系统通知";

    public string CurrentMessage => CurrentNotification?.Message ?? string.Empty;

    public string CurrentTimeString => CurrentNotification?.TimeString ?? string.Empty;

    public string CurrentGlyph =>
        CurrentNotification?.Glyph ?? SystemNotificationItem.GetGlyph(SystemMessageLevel.Info);

    public Color CurrentAccentColor =>
        CurrentNotification?.AccentColor ?? SystemNotificationItem.InfoAccent;

    public string CurrentLevelLabel => CurrentNotification?.LevelLabel ?? "系统通知";

    public int NotificationCount => Notifications.Count;

    public bool HasMultipleNotifications => Notifications.Count > 1;

    public Visibility MultipleCountVisibility =>
        Notifications.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility SingleCountVisibility =>
        Notifications.Count <= 1 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CanExtendVisibility => CanExtend ? Visibility.Visible : Visibility.Collapsed;

    public Visibility HasMultipleActiveVisibility =>
        HasMultipleActive ? Visibility.Visible : Visibility.Collapsed;

    public string ExtraCountText =>
        Notifications.Count > 1 ? $"+{Notifications.Count - 1}" : string.Empty;

    public string PageIndicatorText =>
        Notifications.Count > 0 ? $"{_currentIndex + 1} / {Notifications.Count}" : "0 / 0";

    public string CountdownText
    {
        get
        {
            var current = CurrentNotification;
            if (current is null || current.IsPersistent)
            {
                return "常驻通知";
            }

            if (_isTimerPaused)
            {
                return "已暂停倒计时";
            }

            int seconds = Math.Max(1, (int)Math.Ceiling(current.RemainingSeconds));
            return $"{seconds} 秒后收起";
        }
    }

    public double CountdownProgress
    {
        get
        {
            var current = CurrentNotification;
            if (current is null || current.IsPersistent || current.DelaySeconds <= 0.0)
            {
                return 0.0;
            }

            return Math.Clamp(current.RemainingSeconds * 100.0 / current.DelaySeconds, 0.0, 100.0);
        }
    }

    public Visibility CountdownProgressVisibility =>
        CurrentNotification is { IsPersistent: false } ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// 将新的系统消息压入队列顶部并切换为当前展示项。
    /// </summary>
    public void EnqueueMessage(SystemMessagerModel model)
    {
        if (IsDisposed || model is null)
        {
            return;
        }

        var item = new SystemNotificationItem(model);
        Notifications.Insert(0, item);
        while (Notifications.Count > MaxActiveNotifications)
        {
            Notifications.RemoveAt(Notifications.Count - 1);
        }

        _currentIndex = 0;
        SyncCurrentPresentation();
        UpdateTimerState();
    }

    protected override void OnStateChanged(DynamicIslandState state)
    {
        bool shouldPause = state is DynamicIslandState.Expanded or DynamicIslandState.Extended;
        if (_isTimerPaused != shouldPause)
        {
            _isTimerPaused = shouldPause;
            if (!shouldPause)
            {
                foreach (var item in Notifications)
                {
                    if (!item.IsPersistent && item.RemainingSeconds < ResumeMinGraceSeconds)
                    {
                        item.RemainingSeconds = ResumeMinGraceSeconds;
                    }
                }
            }
            NotifyCountdownProperties();
            UpdateTimerState();
        }

        OnPropertyChanged(nameof(HasMultipleActiveVisibility));
    }

    public void LoadHistoryItems(IReadOnlyList<SystemMessagerModel> items)
    {
        if (IsDisposed)
        {
            return;
        }

        StopAndReleaseTimer();
        Notifications.Clear();
        foreach (var model in items.Take(MaxActiveNotifications))
        {
            var copy = new SystemMessagerModel
            {
                Title = model.Title,
                Message = model.Message,
                Level = model.Level,
                Delay = 0,
                Time = model.Time,
            };
            if (!string.IsNullOrWhiteSpace(model.TimeString))
            {
                copy.TimeString = model.TimeString;
            }
            Notifications.Add(new SystemNotificationItem(copy));
        }

        _currentIndex = 0;
        SyncCurrentPresentation();
        UpdateTimerState();
    }

    [RelayCommand]
    private void CopyCurrent()
    {
        var current = CurrentNotification;
        if (current is null)
        {
            return;
        }

        string text = string.Equals(current.Title, current.Message, StringComparison.Ordinal)
            ? $"[{current.TimeString}] {current.Message}"
            : $"[{current.TimeString}] {current.Title}: {current.Message}";

        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    [RelayCommand]
    private void DismissCurrent()
    {
        var current = CurrentNotification;
        if (current is not null)
        {
            RemoveItem(current);
        }
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (IsDisposed || Notifications.Count == 0)
        {
            NotifyEmptyCleared();
            return;
        }

        StopAndReleaseTimer();
        Notifications.Clear();
        _currentIndex = 0;
        SyncCurrentPresentation();
        NotifyEmptyCleared();
    }

    [RelayCommand]
    private void PreviousNotification()
    {
        if (Notifications.Count <= 1)
        {
            return;
        }

        _currentIndex = (_currentIndex - 1 + Notifications.Count) % Notifications.Count;
        SyncCurrentPresentation();
    }

    [RelayCommand]
    private void NextNotification()
    {
        if (Notifications.Count <= 1)
        {
            return;
        }

        _currentIndex = (_currentIndex + 1) % Notifications.Count;
        SyncCurrentPresentation();
    }

    protected override void Close()
    {
        ClearAll();
    }

    private void RemoveBySourceModel(SystemMessagerModel? sourceModel)
    {
        if (IsDisposed || sourceModel is null)
        {
            return;
        }

        RunOnUIThread(() =>
        {
            var matched = Notifications.FirstOrDefault(item =>
                ReferenceEquals(item.SourceModel, sourceModel)
            );
            if (matched is not null)
            {
                RemoveItemInternal(matched);
            }
        });
    }

    private void RemoveItem(SystemNotificationItem? item)
    {
        if (IsDisposed || item is null)
        {
            return;
        }

        RunOnUIThread(() => RemoveItemInternal(item));
    }

    private void RemoveItemInternal(SystemNotificationItem item)
    {
        int removedIndex = Notifications.IndexOf(item);
        if (removedIndex < 0)
        {
            return;
        }

        Notifications.RemoveAt(removedIndex);
        if (Notifications.Count == 0)
        {
            StopAndReleaseTimer();
            _currentIndex = 0;
            SyncCurrentPresentation();
            NotifyEmptyCleared();
            return;
        }

        if (_currentIndex >= Notifications.Count)
        {
            _currentIndex = Notifications.Count - 1;
        }
        else if (removedIndex < _currentIndex)
        {
            _currentIndex--;
        }

        SyncCurrentPresentation();
        UpdateTimerState();
    }

    private void UpdateTimerState()
    {
        bool needsTimer =
            !IsDisposed && !_isTimerPaused && Notifications.Any(item => !item.IsPersistent);

        if (!needsTimer)
        {
            _countdownTimer?.Stop();
            return;
        }

        if (_countdownTimer is null)
        {
            _countdownTimer = DispatcherQueue.CreateTimer();
            _countdownTimer.Interval = TimeSpan.FromSeconds(TimerIntervalSeconds);
            _countdownTimer.Tick += OnCountdownTimerTick;
        }

        if (!_countdownTimer.IsRunning)
        {
            _countdownTimer.Start();
        }
    }

    private void OnCountdownTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (IsDisposed || _isTimerPaused)
        {
            _countdownTimer?.Stop();
            return;
        }

        List<SystemNotificationItem>? expired = null;
        foreach (var item in Notifications)
        {
            if (item.IsPersistent)
            {
                continue;
            }

            item.RemainingSeconds -= TimerIntervalSeconds;
            if (item.RemainingSeconds <= 0.0)
            {
                expired ??= new List<SystemNotificationItem>();
                expired.Add(item);
            }
        }

        if (expired is not null)
        {
            foreach (var item in expired)
            {
                int idx = Notifications.IndexOf(item);
                if (idx >= 0)
                {
                    Notifications.RemoveAt(idx);
                    if (_currentIndex >= Notifications.Count)
                    {
                        _currentIndex = Math.Max(0, Notifications.Count - 1);
                    }
                    else if (idx < _currentIndex)
                    {
                        _currentIndex--;
                    }
                }
            }

            if (Notifications.Count == 0)
            {
                StopAndReleaseTimer();
                _currentIndex = 0;
                SyncCurrentPresentation();
                NotifyEmptyCleared();
                return;
            }

            SyncCurrentPresentation();
            UpdateTimerState();
            return;
        }

        NotifyCountdownProperties();
    }

    private void SyncCurrentPresentation()
    {
        AccentColor = CurrentNotification?.AccentColor ?? SystemNotificationItem.InfoAccent;
        OnPropertyChanged(nameof(CurrentIndex));
        OnPropertyChanged(nameof(CurrentNotification));
        OnPropertyChanged(nameof(CurrentTitle));
        OnPropertyChanged(nameof(CurrentMessage));
        OnPropertyChanged(nameof(CurrentTimeString));
        OnPropertyChanged(nameof(CurrentGlyph));
        OnPropertyChanged(nameof(CurrentAccentColor));
        OnPropertyChanged(nameof(CurrentLevelLabel));
        OnPropertyChanged(nameof(NotificationCount));
        OnPropertyChanged(nameof(HasMultipleNotifications));
        OnPropertyChanged(nameof(MultipleCountVisibility));
        OnPropertyChanged(nameof(SingleCountVisibility));
        OnPropertyChanged(nameof(CanExtend));
        OnPropertyChanged(nameof(CanExtendVisibility));
        OnPropertyChanged(nameof(HasMultipleActiveVisibility));
        OnPropertyChanged(nameof(ExtraCountText));
        OnPropertyChanged(nameof(PageIndicatorText));
        NotifyCountdownProperties();
    }

    private void NotifyCountdownProperties()
    {
        OnPropertyChanged(nameof(CountdownText));
        OnPropertyChanged(nameof(CountdownProgress));
        OnPropertyChanged(nameof(CountdownProgressVisibility));
    }

    private void NotifyEmptyCleared()
    {
        EmptyCleared?.Invoke();
    }

    private void StopAndReleaseTimer()
    {
        if (_countdownTimer is not null)
        {
            _countdownTimer.Stop();
            _countdownTimer.Tick -= OnCountdownTimerTick;
            _countdownTimer = null;
        }
    }

    protected override void OnDisposing()
    {
        EmptyCleared = null;
        StopAndReleaseTimer();
        Notifications.Clear();
    }
}
