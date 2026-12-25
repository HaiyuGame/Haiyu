using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Microsoft.UI.Dispatching;

namespace Haiyu.DynamicIsland.ViewModels;

public sealed class StatusLogEntry
{
    public required string Time { get; init; }
    public required string Step { get; init; }
    public required string Detail { get; init; }
}

/// <summary>
/// 第二个示例胶囊 ViewModel，用于验证多胶囊切换及内部 UI 展开/收起时的纯自动高度弹簧形变。
/// </summary>
public sealed partial class StatusIslandItemViewModel : ObservableObject, IDynamicIslandItem, IDisposable
{
    private readonly IDynamicIslandService _service;
    private readonly DispatcherQueue _dispatcherQueue;
    private DispatcherQueueTimer? _timer;
    private bool _isActive;
    private bool _disposed;

    public string Id => "status-demo";
    public string Kind => "status";
    public int Priority => 20;
    public bool CanExtend => true;
    public bool IsActive => _isActive;

    public ObservableCollection<StatusLogEntry> Logs { get; } = new();

    public StatusIslandItemViewModel(IDynamicIslandService service)
    {
        _service = service;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        AccentColor = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81);
        SeedInitialLogs();

        _service.PropertyChanged += OnServicePropertyChanged;
    }

    private void OnServicePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDynamicIslandService.HasMultipleActiveItems))
        {
            OnPropertyChanged(nameof(HasMultipleActive));
        }
    }

    [ObservableProperty]
    public partial Color? AccentColor { get; set; }

    [ObservableProperty]
    public partial string StatusHeadline { get; set; } = "资源校验";

    [ObservableProperty]
    public partial string DetailSummary { get; set; } = "正在扫描本地索引与差分清单，展开详情可实时查看灵动岛自动高度弹簧动画。";

    [ObservableProperty]
    public partial double ProgressPercent { get; set; } = 36;

    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial bool IsDetailVisible { get; set; }

    [ObservableProperty]
    public partial bool IsExtended { get; set; }

    public bool HasMultipleActive => _service.HasMultipleActiveItems;

    public string ProgressText => $"{Math.Round(ProgressPercent):0}%";

    public string RunPauseGlyph => IsRunning ? "\uE769" : "\uE768";

    public string DetailToggleLabel => IsDetailVisible ? "收起详情" : "展开详情";

    partial void OnProgressPercentChanged(double value)
    {
        OnPropertyChanged(nameof(ProgressText));
    }

    partial void OnIsRunningChanged(bool value)
    {
        OnPropertyChanged(nameof(RunPauseGlyph));
        UpdateTimer();
    }

    partial void OnIsDetailVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(DetailToggleLabel));
    }

    internal void SetActiveFlag(bool active)
    {
        if (_isActive == active)
        {
            return;
        }

        _isActive = active;
        OnPropertyChanged(nameof(IsActive));
        if (active)
        {
            IsRunning = true;
        }
        else
        {
            IsRunning = false;
            IsExtended = false;
            IsDetailVisible = false;
        }
    }

    public bool IsPreloaded => true;

    public void OnActivated() => SetActiveFlag(true);

    public void OnDeactivated() => SetActiveFlag(false);

    public void OnIslandStateChanged(DynamicIslandState state)
    {
        IsExtended = state == DynamicIslandState.Extended;
        OnPropertyChanged(nameof(HasMultipleActive));
    }

    [RelayCommand]
    private void ToggleRun()
    {
        IsRunning = !IsRunning;
    }

    [RelayCommand]
    private void ResetProgress()
    {
        ProgressPercent = 0;
        StatusHeadline = "资源校验";
        AccentColor = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81);
        Logs.Clear();
        SeedInitialLogs();
    }

    [RelayCommand]
    private void ToggleDetail()
    {
        IsDetailVisible = !IsDetailVisible;
    }

    [RelayCommand]
    private void ToggleExtend()
    {
        _service.CurrentState = _service.CurrentState == DynamicIslandState.Extended
            ? DynamicIslandState.Expanded
            : DynamicIslandState.Extended;
    }

    [RelayCommand]
    private void Collapse()
    {
        _service.CurrentState = DynamicIslandState.Compact;
    }

    [RelayCommand]
    private void CycleCapsule()
    {
        _service.CycleNext();
    }

    [RelayCommand]
    private void Close()
    {
        SetActiveFlag(false);
        _service.Deactivate(Id);
    }

    private void UpdateTimer()
    {
        if (IsRunning)
        {
            if (_timer is null)
            {
                _timer = _dispatcherQueue.CreateTimer();
                _timer.Interval = TimeSpan.FromMilliseconds(280);
                _timer.Tick += OnTimerTick;
            }
            if (!_timer.IsRunning)
            {
                _timer.Start();
            }
        }
        else
        {
            _timer?.Stop();
        }
    }

    private void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (ProgressPercent >= 100.0)
        {
            ProgressPercent = 100.0;
            StatusHeadline = "校验完成";
            IsRunning = false;
            Logs.Insert(0, new StatusLogEntry
            {
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Step = "已完成",
                Detail = "全部 42 个模拟分片通过完整性检查。",
            });
            return;
        }

        double next = Math.Min(100.0, ProgressPercent + 1.5);
        int prevBucket = (int)(ProgressPercent / 25.0);
        int nextBucket = (int)(next / 25.0);
        ProgressPercent = next;

        if (nextBucket > prevBucket && next < 100.0)
        {
            Logs.Insert(0, new StatusLogEntry
            {
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Step = $"阶段 {nextBucket}/4",
                Detail = $"模拟校验进度达到 {nextBucket * 25}%。",
            });
        }
    }

    private void SeedInitialLogs()
    {
        Logs.Add(new StatusLogEntry
        {
            Time = DateTime.Now.ToString("HH:mm:ss"),
            Step = "初始化",
            Detail = "加载本地清单 (演示模式)",
        });
        Logs.Add(new StatusLogEntry
        {
            Time = DateTime.Now.ToString("HH:mm:ss"),
            Step = "缓存索引",
            Detail = "命中 18 个历史哈希记录",
        });
        Logs.Add(new StatusLogEntry
        {
            Time = DateTime.Now.ToString("HH:mm:ss"),
            Step = "差分比对",
            Detail = "示例胶囊与音乐胶囊完全解耦",
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _service.PropertyChanged -= OnServicePropertyChanged;
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            _timer = null;
        }
    }
}
