using Haiyu.Common.Contracts;
using Waves.Core.Helpers;
using Windows.ApplicationModel.DataTransfer;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class GameResourceViewModelV2 : DialogViewModelBase
{
    private string? _lastInstallPath;
    private long _lastGameSizeBytes;
    private long _lastProdSizeBytes;

    public GameResourceViewModelV2(DialogSession dialogSession)
        : base(dialogSession)
    {
        if (dialogSession.Parameter is string str)
        {
            SetData(str);
        }
    }

    public string ContextName { get; private set; }
    public IGameContextV2 GameContext { get; private set; }
    public IViewFactorys ViewFactorys { get; }

    [ObservableProperty]
    public partial string GameFilesSize { get; set; }

    [ObservableProperty]
    public partial string GameProdSize { get; set; }

    [ObservableProperty]
    public partial string GameSizeSummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool DeleteGameResourceEnable { get; set; } = true;

    [ObservableProperty]
    public partial bool DeleteProdGameResourceEnable { get; set; } = true;

    [ObservableProperty]
    public partial FileVersion Dlss { get; private set; }

    [ObservableProperty]
    public partial FileVersion DlssG { get; private set; }

    [ObservableProperty]
    public partial FileVersion Xess { get; private set; }

    internal void SetData(string contextName)
    {
        ContextName = contextName;
        this.GameContext = Instance.Host.Services.GetRequiredKeyedService<IGameContextV2>(
            contextName
        );
    }

    [RelayCommand]
    async Task Loaded()
    {
        await RefreshAsync();
    }

    [RelayCommand]
    async Task RefreshAsync()
    {
        if (IsLoading || GameContext is null)
        {
            return;
        }

        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var result = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.GameLauncherBassFolder
            );
            var prodFolder = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.ProdDownloadPath
            );

            _lastInstallPath = result;
            var (gameSize, prodSize) = await Task.Run(
                () => GameResourceReportFormatter.ScanGameResourceSizes(result, prodFolder)
            );
            _lastGameSizeBytes = gameSize;
            _lastProdSizeBytes = prodSize;

            GameFilesSize = StorageSizeHelper.FormatByteSize(gameSize);
            GameProdSize = StorageSizeHelper.FormatByteSize(prodSize);
            GameSizeSummaryText = prodSize > 0
                ? $"本体 {GameFilesSize} · 预下载 {GameProdSize}"
                : $"本体 {GameFilesSize}";

            this.DeleteGameResourceEnable = gameSize > 0;
            this.DeleteProdGameResourceEnable = prodSize > 0;

            this.Dlss = await GameContext.GetLocalDLSSAsync();
            this.DlssG = await GameContext.GetLocalDLSSGenerateAsync();
            this.Xess = await GameContext.GetLocalXeSSGenerateAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"扫描失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    void CopyReport()
    {
        var summary = new GameResourceReportData(
            ContextName ?? string.Empty,
            _lastInstallPath,
            _lastGameSizeBytes,
            _lastProdSizeBytes,
            Dlss?.Version,
            DlssG?.Version,
            Xess?.Version
        );
        var report = GameResourceReportFormatter.FormatReport(summary);
        var package = new DataPackage();
        package.SetText(report);
        Clipboard.SetContent(package);
        StatusMessage = "已复制资源报告";
    }

    [RelayCommand]
    async Task OpenFolder()
    {
        var path =
            await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.GameLauncherBassFolder
            ) ?? "";

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            StatusMessage = "游戏目录不存在或未设置";
            return;
        }

        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            path,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    [RelayCommand]
    async Task SendDeleteGameResource()
    {
        WeakReferenceMessenger.Default.Send<DeleteGameResource>(new(true, ContextName));
        await Close();
    }

    [RelayCommand]
    async Task SendDeleteProdGameResource()
    {
        WeakReferenceMessenger.Default.Send<DeleteGameResource>(new(false, ContextName));
        await Close();
    }
}
