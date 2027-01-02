using ABI.Models;
using ABIRuntime.Abstractions;
using Haiyu.Common.Contracts;
using Waves.Core.Helpers;

namespace Haiyu.ViewModel.DialogViewModels;

public partial class ClearMemoryViewModel : DialogViewModelBase
{
    Progress<IPrivilegedProgress<CleanMemoryProgress>>? _cleanProgress = null;
    Progress<IPrivilegedProgress<CMonitorProgress>>? _moniterProgress = null;

    private Task cleanTask;

    public ClearMemoryViewModel(DialogSession session)
        : base(session) { }

    [ObservableProperty]
    public partial double MemoryTotal { get; set; }

    [ObservableProperty]
    public partial double MemoryUsed { get; set; }

    [ObservableProperty]
    public partial string MemoryUsedStr { get; set; } = "--";

    [ObservableProperty]
    public partial string MemoryDetailStr { get; set; } = "等待采样…";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCleanupStatusVisibility))]
    public partial string CleanupStatusStr { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClean))]
    public partial bool IsCleaning { get; set; }

    public bool CanClean => !IsCleaning;

    public Visibility HasCleanupStatusVisibility =>
        string.IsNullOrEmpty(CleanupStatusStr) ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    public partial int Progress { get; set; }

    [ObservableProperty]
    public partial string ProgressStr { get; set; }

    [RelayCommand]
    async Task Loaded()
    {
        bool initialized = await AppContext.ABIRuntimeService.Initialize(
            Waves.Settings.AppSettings.ABIRuntimeSavePath
        );
        if (!initialized && IsAlive && string.IsNullOrEmpty(CleanupStatusStr))
        {
            CleanupStatusStr = "ABI 运行时未就绪，可使用“应用 GC”释放软件内存";
        }
        _moniterProgress = new Progress<IPrivilegedProgress<CMonitorProgress>>(
            (s) =>
            {
                if (s.Stage == PrivilegedStage.Executing && s.Data is { } data)
                {
                    if (data.data == null || data.data.Memory == null)
                        return;
                    this.MemoryTotal = data.data.Memory.Total;
                    this.MemoryUsed = data.data.Memory.Used;
                    this.MemoryUsedStr = MemoryMetricsFormatter.FormatUsagePercent(
                        data.data.Memory.Used,
                        data.data.Memory.Total
                    );
                    this.MemoryDetailStr = MemoryMetricsFormatter.FormatUsageDetail(
                        data.data.Memory.Used,
                        data.data.Memory.Total
                    );
                }
            }
        );
        _ = Task.Run(() => MonitorAsync(_moniterProgress, this.CTS));
    }

    [RelayCommand]
    async Task InvokeClear()
    {
        if (IsCleaning)
        {
            return;
        }

        IsCleaning = true;
        double beforeUsed = MemoryUsed;
        CleanupStatusStr = "正在清理系统内存…";
        try
        {
            bool initialized = await AppContext.ABIRuntimeService.Initialize(
                Waves.Settings.AppSettings.ABIRuntimeSavePath
            );
            if (!initialized || AppContext.ABIRuntimeService.Runtime is null || !IsAlive)
            {
                if (IsAlive)
                {
                    CleanupStatusStr = "ABI 运行时未就绪，可使用右侧“应用 GC”释放软件内存";
                }
                return;
            }
            _cleanProgress = new Progress<IPrivilegedProgress<CleanMemoryProgress>>(
                (s) =>
                {
                    if (s.Stage == PrivilegedStage.Executing && s.Data is { } data)
                    {
                        Progress = s.Percentage;
                        ProgressStr = s.Message;
                    }
                }
            );
            var runTask = CleanerAsyncWithResult(_cleanProgress, this.CTS);
            cleanTask = runTask;
            bool succeeded = await runTask;
            if (succeeded && IsAlive)
            {
                await Task.Delay(600, CTS.Token);
                if (IsAlive)
                {
                    CleanupStatusStr = MemoryMetricsFormatter.FormatFreedSummary(beforeUsed, MemoryUsed);
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (IsAlive)
            {
                IsCleaning = false;
            }
        }
    }

    [RelayCommand]
    async Task CollectAppGc()
    {
        if (IsCleaning)
        {
            return;
        }

        IsCleaning = true;
        CleanupStatusStr = "正在执行前后台 GC 回收…";
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            try
            {
                await global::Haiyu.Services.DesktopPages.CollectDesktopGcAsync(CTS.Token);
            }
            catch { }

            if (IsAlive)
            {
                CleanupStatusStr = "已完成主进程与后台托管堆回收";
            }
        }
        finally
        {
            if (IsAlive)
            {
                IsCleaning = false;
            }
        }
    }

    public Task CleanerAsync(
        Progress<IPrivilegedProgress<CleanMemoryProgress>> progress,
        CancellationTokenSource token
    ) => CleanerAsyncWithResult(progress, token);

    private async Task<bool> CleanerAsyncWithResult(
        Progress<IPrivilegedProgress<CleanMemoryProgress>> progress,
        CancellationTokenSource token
    )
    {
        try
        {
            if (AppContext.ABIRuntimeService.Runtime == null)
                return false;
            IPrivilegedResult<RunResult> result =
                await AppContext.ABIRuntimeService.Runtime!.InvokeAsync(
                    ABIRuntime.Contract.CleanMemoryContract,
                    new CleanMemoryRequest(true, true, true, true, true, true, true, true, "Haiyu"),
                    progress,
                    token.Token
                );

            if (!result.IsSuccess)
            {
                this.AppContext.WindowManager.Shell.TryInvoke(() =>
                {
                    this.AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                        string.Format(LanguageService.GetString("MemoryClean_ShowFailure"), result.StatusCode, result.Message),
                        Symbol.Message
                    );
                });
                if (IsAlive)
                {
                    CleanupStatusStr = $"清理失败：{result.Message}";
                }
                return false;
            }
            return true;
        }
        catch (OperationCanceledException) when (token.Token.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception)
        {
            this.AppContext.WindowManager.Shell.TryInvoke(() =>
            {
                this.AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                    $"{exception.Message}",
                    Symbol.Message
                );
            });
            if (IsAlive)
            {
                CleanupStatusStr = $"清理异常：{exception.Message}";
            }
            return false;
        }
    }

    public async Task MonitorAsync(
        Progress<IPrivilegedProgress<CMonitorProgress>> progress,
        CancellationTokenSource token
    )
    {
        try
        {
            if (AppContext.ABIRuntimeService.Runtime == null)
                return;
            IPrivilegedResult<RunResult> result =
                await AppContext.ABIRuntimeService.Runtime!.InvokeAsync(
                    ABIRuntime.Contract.ComputerMonitorContract,
                    new CMonitorRequest(),
                    progress,
                    token.Token
                );

            if (!result.IsSuccess)
            {
                this.AppContext.WindowManager.Shell.TryInvoke(() =>
                {

                    Logger.WriteError(result.Message+result.IsSuccess);
                });
            }
        }
        catch (OperationCanceledException) when (token.Token.IsCancellationRequested) { }
        catch (System.Exception exception)
        {
            this.AppContext.WindowManager.Shell.TryInvoke(() =>
            {
                Logger.WriteError(exception.Message);
            });
        }
    }
}
