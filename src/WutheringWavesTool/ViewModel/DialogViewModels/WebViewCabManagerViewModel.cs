using Haiyu.Common.Contracts;
using Haiyu.Common.KuroWebView;
using Haiyu.Plugin.Models;

namespace Haiyu.ViewModel.DialogViewModels;

/// <summary>
/// WebView 环境管理
/// </summary>
public partial class WebViewCabManagerViewModel : DialogViewModelBase
{
    private readonly IWindowManager _windowManager;

    public WebViewCabManagerViewModel(
        DialogSession dialogSession,
        IWindowManager windowManager
    )
        : base(dialogSession)
    {
        _windowManager = windowManager;
        Runtimes = [];
        PickersService = this.AppContext.WindowManager.Shell.PickersService;
        RegisterMessager();
    }

    public IPickersService PickersService { get; }

    [ObservableProperty]
    public partial ObservableCollection<WebViewRuntimeWrapper> Runtimes { get; set; }

    [ObservableProperty]
    public partial string CurrentVersion { get; set; } = "—";

    [ObservableProperty]
    public partial double ZipArchiveProgress { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SelectCabFilesCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadRuntimeCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplySelectCommand))]
    public partial bool IsImporting { get; set; }

    [ObservableProperty]
    public partial bool HasRuntimes { get; set; }

    private bool CanOperate() => !IsImporting;

    private void RegisterMessager()
    {
        WeakReferenceMessenger.Default.Register<DeleteWebViewRuntimeMessager>(
            this,
            DeleteRuntimeMethod
        );
    }

    private async void DeleteRuntimeMethod(object recipient, DeleteWebViewRuntimeMessager message)
    {
        if (IsImporting)
            return;

        try
        {
            await DeleteRuntimeAsync(message.Runtime);
        }
        catch (Exception ex)
        {
            Logger.WriteError($"删除 WebView 运行时失败: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task LoadedAsync()
    {
        await LoadLocalWebViewCabEnvironmentAsync();
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task RefreshAsync()
    {
        await LoadLocalWebViewCabEnvironmentAsync();
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    public Task SelectCabFilesAsync() => ImportRuntimeAsync(download: false);

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private Task DownloadRuntimeAsync() => ImportRuntimeAsync(download: true);

    private async Task ImportRuntimeAsync(bool download)
    {
        if (IsImporting)
            return;

        var extractRoot = Path.Combine(AppSettings.WebViewFixRuntime, Guid.NewGuid().ToString("N"));
        string? downloadedFile = null;
        IsImporting = true;
        ZipArchiveProgress = 0;
        try
        {
            string zipPath;
            if (download)
            {
                var result = await _windowManager.ShowDownloadFileDialogAsync(new DownloadFileInfo
                {
                    DownloadUrl = PluginPackageDownloadHelper.WebCoreDownloadUrl,
                    LocalFileName = "FixWebView.zip",
                });
                if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.LocalFilePath))
                    return;

                downloadedFile = zipPath = result.LocalFilePath;
            }
            else
            {
                var file = await PickersService.GetFileOpenPicker((string[])[".zip"]);
                if (file is null || !File.Exists(file.Path))
                    return;

                zipPath = file.Path;
            }

            if (!IsAlive)
                return;

            var progress = new Progress<double>(value =>
            {
                if (IsImporting && IsAlive)
                    ZipArchiveProgress = Math.Clamp(value * 100d, 0d, 100d);
            });
            await ZipArchiveHelper.UnZipFileAsync(zipPath, extractRoot, progress, CTS.Token);

            var runtimeFolder = FindRuntimeFolder(extractRoot);
            if (runtimeFolder is null)
            {
                TryDeleteDirectory(extractRoot);
                await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                    LanguageService.GetString("WebViewEnv_NoFindExe"),
                    Symbol.Clear
                );
                return;
            }

            await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("WebViewEnv_ImportComplete"),
                Symbol.Accept
            );
            await LoadLocalWebViewCabEnvironmentAsync();
        }
        catch (OperationCanceledException)
        {
            TryDeleteDirectory(extractRoot);
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(extractRoot);
            Logger.WriteError($"导入 WebView 固定运行时失败: {ex}");
            await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                string.Format(LanguageService.GetString("WebViewEnv_ImportFailed"), ex.Message),
                Symbol.Clear
            );
        }
        finally
        {
            // 仅清理下载器创建的临时文件，本地选择的 ZIP 始终保留。
            if (downloadedFile != null)
            {
                try
                {
                    File.Delete(downloadedFile);
                    Directory.Delete(Path.GetDirectoryName(downloadedFile)!);
                }
                catch (Exception ex)
                {
                    Logger.WriteError(ex.Message);
                }
            }
            IsImporting = false;
            ZipArchiveProgress = 0;
        }
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private async Task ApplySelectAsync()
    {
        var selected = Runtimes.FirstOrDefault(x => x.IsSelect);
        if (selected is null)
        {
            await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("WebViewEnv_SelectExeTip"),
                Symbol.Clear
            );
            return;
        }

        foreach (var item in Runtimes)
        {
            if (!ReferenceEquals(item, selected))
                item.IsSelect = false;
        }

        await AppSettings.SetWebViewRuntimeModeAsync(selected.RuntimePath);
        CurrentVersion = selected.DisplayName;
        await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
            LanguageService.GetString("WebViewEnv_ApplyComplete"),
            Symbol.Accept
        );
        await Close();
    }

    private async Task DeleteRuntimeAsync(WebViewRuntimeWrapper runtime)
    {
        if (runtime.IsEvergreen)
            return;

        if (!IsUnderFixRuntimeRoot(runtime.RuntimePath))
        {
            await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("WebViewEnv_OnlyDeleteTip"),
                Symbol.Clear
            );
            return;
        }

        try
        {
            var mode = await AppSettings.GetWebViewRuntimeModeAsync(CTS.Token) ?? "Evergreen";
            var wasSelected =
                mode.Equals(runtime.RuntimePath, StringComparison.OrdinalIgnoreCase)
                || runtime.IsSelect;

            var deleteRoot = ResolveImportRoot(runtime.RuntimePath);
            await Task.Run(
                () =>
                {
                    if (Directory.Exists(deleteRoot))
                        Directory.Delete(deleteRoot, true);
                },
                CTS.Token
            );

            if (wasSelected)
            {
                await AppSettings.SetWebViewRuntimeModeAsync("Evergreen");
            }

            await LoadLocalWebViewCabEnvironmentAsync();
            await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("WebViewEnv_DeleteComplete"),
                Symbol.Accept
            );
        }
        catch (Exception ex)
        {
            Logger.WriteError($"删除 WebView 固定运行时失败: {ex}");
            await AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("WebViewEnv_DeleteError") + ": " + ex.Message,
                Symbol.Clear
            );
        }
    }

    public async Task LoadLocalWebViewCabEnvironmentAsync()
    {
        var selectedMode = await AppSettings.GetWebViewRuntimeModeAsync(CTS.Token) ?? "Evergreen";
        var evergreenVersion =
            CoreWebView2Environment.GetAvailableBrowserVersionString() ?? LanguageService.GetString("WebViewEnv_NotInstalled");

        var items = new ObservableCollection<WebViewRuntimeWrapper>
        {
            new()
            {
                DisplayName = $"WebView2（{evergreenVersion}）",
                RuntimePath = "Evergreen",
                IsSelect = selectedMode.Equals("Evergreen", StringComparison.OrdinalIgnoreCase),
            },
        };

        foreach (var item in WebView2EnvironmentProvider.GetFixedRuntimeFolders())
        {
            item.IsSelect = selectedMode.Equals(
                item.RuntimePath,
                StringComparison.OrdinalIgnoreCase
            );
            items.Add(item);
        }

        if (!items.Any(x => x.IsSelect))
        {
            items[0].IsSelect = true;
        }

        Runtimes = items;
        HasRuntimes = items.Count > 0;
        CurrentVersion =
            items.FirstOrDefault(x => x.IsSelect)?.DisplayName
            ?? WebView2EnvironmentProvider.GetSelectedRuntimeVersion();
    }

    private static string? FindRuntimeFolder(string extractRoot)
    {
        if (!Directory.Exists(extractRoot))
            return null;

        if (File.Exists(Path.Combine(extractRoot, "msedgewebview2.exe")))
            return extractRoot;

        foreach (
            var executable in Directory.EnumerateFiles(
                extractRoot,
                "msedgewebview2.exe",
                SearchOption.AllDirectories
            )
        )
        {
            return Path.GetDirectoryName(executable);
        }

        return null;
    }

    private static bool IsUnderFixRuntimeRoot(string runtimePath)
    {
        if (string.IsNullOrWhiteSpace(runtimePath))
            return false;

        var root = Path.GetFullPath(AppSettings.WebViewFixRuntime)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(runtimePath);
        return full.StartsWith(
                root + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            ) || full.Equals(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveImportRoot(string runtimePath)
    {
        var root = Path.GetFullPath(AppSettings.WebViewFixRuntime);
        var full = Path.GetFullPath(runtimePath);
        var relative = Path.GetRelativePath(root, full);
        var firstSegment = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries
        );
        return firstSegment.Length == 0 ? full : Path.Combine(root, firstSegment[0]);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
        catch
        {
            // ignore cleanup failures
        }
    }

    public override void AfterClose()
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
        Runtimes.Clear();
        base.AfterClose();
    }
}
