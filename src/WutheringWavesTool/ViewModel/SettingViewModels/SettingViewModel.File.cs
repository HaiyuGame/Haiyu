using System.Security.Principal;
using Haiyu.Common.KuroWebView;
using Haiyu.DynamicIsland.Helpers;
using Haiyu.Models.Wrapper;
using Haiyu.Plugin.Extensions;
using Microsoft.WindowsAppSDK;
using Waves.Core.Common;
using Waves.Core.Helpers;
using Waves.Settings;
using Windows.ApplicationModel.DataTransfer;
using Windows.Management.Deployment;

namespace Haiyu.ViewModel;

partial class SettingViewModel
{
    [ObservableProperty]
    public partial string WebViewVersion { get; set; }

    [ObservableProperty]
    public partial string WindowsAppSdkVersion { get; set; }

    [ObservableProperty]
    public partial string RunType { get; set; }

    [ObservableProperty]
    public partial string FrameworkType { get; set; }

    [ObservableProperty]
    public partial bool SatoriGc { get; set; } =
        GC.GetConfigurationVariables().ContainsKey("SatoriGC");

    [ObservableProperty]
    public partial string RpcToken { get; set; }

    [ObservableProperty]
    public partial string MusicCacheFolder { get; set; } = AppSettings.MusicCacheFolder;

    [ObservableProperty]
    public partial string TotalCacheSizeText { get; set; } = "统计中…";

    [ObservableProperty]
    public partial string WebCacheSizeText { get; set; } = "统计中…";

    [ObservableProperty]
    public partial string MusicCacheSizeText { get; set; } = "统计中…";

    [ObservableProperty]
    public partial string WallpaperCacheSizeText { get; set; } = "统计中…";

    [ObservableProperty]
    public partial string AppLogsSizeText { get; set; } = "统计中…";

    [ObservableProperty]
    public partial bool IsCalculatingStorage { get; set; }

    private static string AppLogsFolder => Path.Combine(AppSettings.BassFolder, "appLogs");

    [ObservableProperty]
    public partial WebViewRuntimeWrapper? WebViewRuntimeItem { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<WebViewRuntimeWrapper> WebViewRuntimeOptions { get; set; } =
    [];

    private bool _webViewRuntimeLoaded;

    async Task GetAllVersionAsync()
    {
        WindowsAppSdkVersion = Microsoft.WindowsAppSDK.Runtime.Version.DotQuadString;
        RunType = RuntimeFeature.IsDynamicCodeCompiled ? "JIT" : "AOT";
        FrameworkType = RuntimeInformation.FrameworkDescription;
        await LoadWebViewRuntimeModeAsync();
        await LoadMusicCacheFolderAsync();
        _ = RefreshStorageStatsAsync();
    }

    [RelayCommand]
    public async Task RefreshStorageStatsAsync()
    {
        if (IsCalculatingStorage)
        {
            return;
        }

        IsCalculatingStorage = true;
        try
        {
            string webPath = AppSettings.WebCacheFolder;
            string musicPath = string.IsNullOrWhiteSpace(MusicCacheFolder)
                ? AppSettings.MusicCacheFolder
                : MusicCacheFolder;
            string wallpaperPath = AppSettings.WrallpaperFolder;
            string logsPath = AppLogsFolder;

            var (web, music, wallpaper, logs) = await Task.Run(() => (
                StorageSizeHelper.MeasureDirectory(webPath),
                StorageSizeHelper.MeasureDirectory(musicPath),
                StorageSizeHelper.MeasureDirectory(wallpaperPath),
                StorageSizeHelper.MeasureDirectory(logsPath)
            ));

            long total = web.Bytes + music.Bytes + wallpaper.Bytes + logs.Bytes;
            WebCacheSizeText = $"{StorageSizeHelper.FormatByteSize(web.Bytes)} · {web.FileCount} 个文件";
            MusicCacheSizeText = $"{StorageSizeHelper.FormatByteSize(music.Bytes)} · {music.FileCount} 个文件";
            WallpaperCacheSizeText = $"{StorageSizeHelper.FormatByteSize(wallpaper.Bytes)} · {wallpaper.FileCount} 个文件";
            AppLogsSizeText = $"{StorageSizeHelper.FormatByteSize(logs.Bytes)} · {logs.FileCount} 个文件";
            TotalCacheSizeText = $"合计占用 {StorageSizeHelper.FormatByteSize(total)}";
        }
        finally
        {
            IsCalculatingStorage = false;
        }
    }

    private static string FormatCleanupSummary(string label, DirectoryCleanupResult result)
    {
        string freed = StorageSizeHelper.FormatByteSize(result.FreedBytes);
        return result.SkippedFiles > 0
            ? $"{label}已清理：释放 {freed}（跳过 {result.SkippedFiles} 个占用中文件）"
            : $"{label}已清理：释放 {freed}";
    }

    private async Task LoadMusicCacheFolderAsync()
    {
        string effective = await AppSettings.GetEffectiveMusicCacheFolderAsync(LifetimeToken);
        MusicCacheFolder = effective;
        await MusicPlayerService.SetCacheDirectoryAsync(effective, LifetimeToken);
    }

    private async Task LoadWebViewRuntimeModeAsync()
    {
        var mode = await AppSettings.GetWebViewRuntimeModeAsync(LifetimeToken) ?? "Evergreen";
        var evergreen =
            CoreWebView2Environment.GetAvailableBrowserVersionString()
            ?? LanguageService.GetString("WebViewEnv_NotInstalled");

        var options = new ObservableCollection<WebViewRuntimeWrapper>
        {
            new() { DisplayName = $"System（{evergreen}）", RuntimePath = "Evergreen" },
        };

        foreach (var item in WebView2EnvironmentProvider.GetFixedRuntimeFolders())
        {
            options.Add(item);
        }
        WebViewRuntimeOptions = options;
        WebViewRuntimeItem =
            WebViewRuntimeOptions.FirstOrDefault(x =>
                x.RuntimePath.Equals(mode, StringComparison.OrdinalIgnoreCase)
            ) ?? WebViewRuntimeOptions.FirstOrDefault();

        WebViewVersion =
            WebViewRuntimeItem?.DisplayName
            ?? WebView2EnvironmentProvider.GetSelectedRuntimeVersion();
        _webViewRuntimeLoaded = true;
    }

    async partial void OnWebViewRuntimeItemChanged(WebViewRuntimeWrapper? value)
    {
        if (!_webViewRuntimeLoaded || value is null)
        {
            return;
        }

        await AppSettings.SetWebViewRuntimeModeAsync(value.RuntimePath);
        WebViewVersion = value.DisplayName;
    }

    [RelayCommand]
    async Task SetRpcToken()
    {
        if (string.IsNullOrWhiteSpace(this.RpcToken))
        {
            await WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetStringByText("密钥不能为空"),
                Symbol.Clear
            );
            return;
        }
        await RpcSettings.SetAuthTokenAsync(Md5Helper.ComputeMd532(RpcToken));
        await WindowManager.Shell.TipShow.ShowMessageAsync(
            LanguageService.GetStringByText("密钥已经更新"),
            Symbol.Accept
        );
    }

    [RelayCommand]
    void OpenConfigFolder()
    {
        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            AppSettings.BassFolder,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    [RelayCommand]
    async Task DeleteWebCacheCommand()
    {
        var result = await Task.Run(() =>
            StorageSizeHelper.CleanDirectorySafe(AppSettings.WebCacheFolder)
        );
        await RefreshStorageStatsAsync();
        await WindowManager.Shell.TipShow.ShowMessageAsync(
            FormatCleanupSummary("网页缓存", result),
            result.SkippedFiles > 0 ? Symbol.Important : Symbol.Accept
        );
    }

    [RelayCommand]
    async Task SelectMusicCacheFolderAsync()
    {
        var folder = await PickersService.GetFolderPicker();
        if (folder is null || string.IsNullOrWhiteSpace(folder.Path))
        {
            return;
        }

        string targetPath = folder.Path.Trim();
        await AppSettings.SetMusicCachePathAsync(targetPath);
        MusicCacheFolder = targetPath;
        await MusicPlayerService.SetCacheDirectoryAsync(targetPath);
        await WindowManager.Shell.TipShow.ShowMessageAsync("音乐缓存目录已更新", Symbol.Accept);
    }

    [RelayCommand]
    async Task ResetMusicCacheFolderAsync()
    {
        string defaultPath = AppSettings.MusicCacheFolder;
        await AppSettings.SetMusicCachePathAsync(string.Empty);
        MusicCacheFolder = defaultPath;
        await MusicPlayerService.SetCacheDirectoryAsync(defaultPath);
        await WindowManager.Shell.TipShow.ShowMessageAsync("已恢复默认音乐缓存目录", Symbol.Accept);
    }

    [RelayCommand]
    void OpenMusicCacheFolder()
    {
        string targetPath = string.IsNullOrWhiteSpace(MusicCacheFolder)
            ? AppSettings.MusicCacheFolder
            : MusicCacheFolder;
        try
        {
            Directory.CreateDirectory(targetPath);
        }
        catch { }

        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            targetPath,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    [RelayCommand]
    async Task DeleteMusicCacheAsync()
    {
        string targetPath = string.IsNullOrWhiteSpace(MusicCacheFolder)
            ? AppSettings.MusicCacheFolder
            : MusicCacheFolder;

        var result = await Task.Run(() => StorageSizeHelper.CleanDirectorySafe(targetPath));
        DynamicIslandMusicCoverCache.Clear();
        await RefreshStorageStatsAsync();
        await WindowManager.Shell.TipShow.ShowMessageAsync(
            FormatCleanupSummary("音乐缓存", result),
            result.SkippedFiles > 0 ? Symbol.Important : Symbol.Accept
        );
    }

    [RelayCommand]
    void OpenWallpaperCacheFolder()
    {
        try
        {
            Directory.CreateDirectory(AppSettings.WrallpaperFolder);
        }
        catch { }

        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            AppSettings.WrallpaperFolder,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    [RelayCommand]
    async Task CleanWallpaperCacheAsync()
    {
        var result = await Task.Run(() =>
            StorageSizeHelper.CleanDirectorySafe(AppSettings.WrallpaperFolder)
        );
        await RefreshStorageStatsAsync();
        await WindowManager.Shell.TipShow.ShowMessageAsync(
            FormatCleanupSummary("壁纸缓存", result),
            result.SkippedFiles > 0 ? Symbol.Important : Symbol.Accept
        );
    }

    [RelayCommand]
    void OpenAppLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(AppLogsFolder);
        }
        catch { }

        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            AppLogsFolder,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    [RelayCommand]
    async Task CleanAppLogsAsync()
    {
        var result = await Task.Run(() =>
            StorageSizeHelper.CleanDirectorySafe(AppLogsFolder)
        );
        await RefreshStorageStatsAsync();
        await WindowManager.Shell.TipShow.ShowMessageAsync(
            FormatCleanupSummary("应用日志", result),
            result.SkippedFiles > 0 ? Symbol.Important : Symbol.Accept
        );
    }

    [RelayCommand]
    void OpenCaptureFolder()
    {
        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            AppSettings.ScreenCaptures,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    [RelayCommand]
    async Task CreateLink()
    {
        try
        {
            var saveDialog = await PickersService.GetFileSavePicker(
                new List<string>() { ".lnk" },
                "Haiyu"
            );
            if (saveDialog != null)
            {
                if (File.Exists(saveDialog.Path))
                {
                    File.Delete(saveDialog.Path);
                }
                PackageManager packageManager = new PackageManager();
                var packages = packageManager.FindPackagesForUser(
                    WindowsIdentity.GetCurrent().User!.Value
                );
                var haiyu = packages.Where(x => x.DisplayName.Contains("Haiyu")).FirstOrDefault();
                if (haiyu == null)
                {
                    await WindowManager.Shell.TipShow.ShowMessageAsync(
                        LanguageService.GetStringByText("当前应用程序为独立模式，无法创建桌面图标"),
                        Symbol.Accept
                    );
                    return;
                }
                CreateUwpShortcut(saveDialog.Path, $"shell:AppsFolder\\{haiyu.Id.FamilyName}!App");
                await WindowManager.Shell.TipShow.ShowMessageAsync(
                    LanguageService.GetStringByText("桌面图标创建成功"),
                    Symbol.Accept
                );
            }
        }
        catch (Exception ex)
        {
            await WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.FormatByText(
                    LanguageService.GetStringByText("桌面图标创建异常:{0}"),
                    ex.Message
                ),
                Symbol.Clear
            );
        }
    }

    [RelayCommand]
    async Task OpenWebViewCabDialog()
    {
        await this.WindowManager.Shell.DialogManager.ShowWebViewCabManangerAsync();
        _webViewRuntimeLoaded = false;
        await LoadWebViewRuntimeModeAsync();
    }

    [RelayCommand]
    public async Task CopyDiagnosticReportAsync()
    {
        DesktopHealthSnapshot? health = null;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(LifetimeToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(1));
            health = await global::Haiyu.Services.DesktopPages.GetHealthAsync(timeoutCts.Token);
        }
        catch { }

        string webPath = AppSettings.WebCacheFolder;
        string musicPath = string.IsNullOrWhiteSpace(MusicCacheFolder)
            ? AppSettings.MusicCacheFolder
            : MusicCacheFolder;
        string wallpaperPath = AppSettings.WrallpaperFolder;
        string logsPath = AppLogsFolder;

        var (web, music, wallpaper, logs) = await Task.Run(() => (
            StorageSizeHelper.MeasureDirectory(webPath),
            StorageSizeHelper.MeasureDirectory(musicPath),
            StorageSizeHelper.MeasureDirectory(wallpaperPath),
            StorageSizeHelper.MeasureDirectory(logsPath)
        ));

        var input = new DiagnosticReportInput(
            AppVersion: global::Haiyu.App.AppVersion,
            OsDescription: RuntimeInformation.OSDescription,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            FrameworkDescription: RuntimeInformation.FrameworkDescription,
            WindowsAppSdkVersion: Microsoft.WindowsAppSDK.Runtime.Version.DotQuadString,
            RunType: RuntimeFeature.IsDynamicCodeCompiled ? "JIT" : "AOT",
            SatoriGc: SatoriGc,
            WebViewRuntime: WebViewVersion ?? "未知",
            DesktopLifeOnline: health is not null,
            DesktopLifePid: health?.ProcessId ?? 0,
            DesktopLifeUptimeSeconds: health?.UptimeSeconds ?? 0,
            DesktopLifeWorkingSetBytes: health?.WorkingSetBytes ?? 0,
            DesktopLifeManagedHeapBytes: health?.ManagedHeapBytes ?? 0,
            ActiveTransferCount: health?.ActiveTransferCount ?? 0,
            RunningGameCount: health?.RunningGameCount ?? 0,
            ActiveGameKeys: health?.ActiveGameKeys ?? [],
            ActiveTaskCount: health?.ActiveTaskCount ?? 0,
            IsCloudQueueing: health?.IsCloudQueueing ?? false,
            IsAbiRunning: health?.IsAbiRunning ?? false,
            WebCacheBytes: web.Bytes,
            MusicCacheBytes: music.Bytes,
            WallpaperCacheBytes: wallpaper.Bytes,
            AppLogsBytes: logs.Bytes
        );

        string report = DiagnosticReportFormatter.BuildReport(input);
        var package = new DataPackage();
        package.SetText(report);
        Clipboard.SetContent(package);

        await WindowManager.Shell.TipShow.ShowMessageAsync(
            "诊断报告已复制（已自动脱敏用户目录）",
            Symbol.Accept
        );
    }

    public static string CreateUwpShortcut(string filePath, string target)
    {
        string psScript =
            $@"
                $target = '{target}'
                $shortcutPath = '{filePath}'
                $shell = New-Object -ComObject WScript.Shell
                $shortcut = $shell.CreateShortcut($shortcutPath)
                $shortcut.TargetPath = $target
                $shortcut.Description = 'Haiyu'
                $shortcut.Save()
                Write-Output $shortcutPath";
        using (Process process = new Process())
        {
            process.StartInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{psScript}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            process.Start();
            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            // 3. 检查执行结果
            if (process.ExitCode != 0)
                throw new Exception(
                    LanguageService.FormatByText(
                        LanguageService.GetStringByText("PowerShell执行失败: {0}"),
                        error
                    )
                );

            return output.Trim();
        }
    }
}
