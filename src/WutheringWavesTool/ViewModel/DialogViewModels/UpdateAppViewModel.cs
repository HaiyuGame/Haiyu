using System;
using System.Collections.Generic;
using System.Text;
using Haiyu.Common.Contracts;
using Haiyu.Plugin.Common.LegacyMessageBox;
using Haiyu.Plugin.Contracts;
using Haiyu.Plugin.Models;
using System.Net.Http;
using Windows.ApplicationModel.DataTransfer;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class UpdateAppViewModel : DialogViewModelBase
{
    private DisplayVersionInfo _info;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAppUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(SkipAppUpdateCommand))]
    public partial bool IsDownloading { get; set; }

    public bool CanDownload => !IsDownloading;

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Changelog { get; set; } = "";

    [ObservableProperty]
    public partial Visibility NotesVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string DownloadLabel { get; set; } = "";

    [ObservableProperty]
    public partial string Version { get; set; }

    [ObservableProperty]
    public partial string Size { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial Visibility SkipVisiblity { get; set; }

    public IUpdateService UpdateService { get; private set; }
    public IAppContext<App> AppContext { get; }

    public UpdateAppViewModel(DialogSession dialogSession, IAppContext<App> appContext)
        : base(dialogSession)
    {
        if (AppSettings.GetUpdateTypeAsync().GetAwaiter().GetResult() == "Github")
        {
            UpdateService = Instance.Host.Services.GetRequiredKeyedService<IUpdateService>(
                "GitHub"
            );
        }
        else
        {
            UpdateService = Instance.Host.Services.GetRequiredKeyedService<IUpdateService>(
                "Mirror"
            );
        }

        AppContext = appContext;

        if (dialogSession.Parameter is DisplayVersionInfo info)
        {
            SetInfo(info);
        }
    }

    internal void SetInfo(DisplayVersionInfo info)
    {
        this._info = info;
        Changelog = info.Changelog?.Trim() ?? "";
        NotesVisibility = Changelog.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        DownloadLabel = LanguageService.GetString(
            info.UpdateSource == null ? "Display_UpdatesInstall" : "Display_Downloads"
        );
        UpdateService = info.UpdateSource ?? UpdateService;
        this.Version = _info.Version;
        this.Size = $"{ByteConversion.BytesToMegabytes(_info.Size, 2)}Mib";
        this.SkipVisiblity =
            info.IsApply == true ? Visibility.Collapsed : Visibility.Visible;
    }

    [RelayCommand]
    void CopyChangelog()
    {
        if (string.IsNullOrWhiteSpace(Changelog))
            return;

        var package = new DataPackage();
        package.SetText(Changelog);
        Clipboard.SetContent(package);
        StatusText = "已复制更新日志";
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    async Task SkipAppUpdate()
    {
        if (_info is null)
            return;
        await AppSettings.SetSkipAppVersionAsync(_info.Version);
        await this.Close();
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    async Task DownloadAppUpdate()
    {
        IsDownloading = true;
        Progress = 0;
        ProgressText = "0%";
        StatusText = "正在下载更新…";
        try
        {
            IProgress<double> progress = new Progress<double>(s =>
            {
                var clamped = Math.Clamp(s, 0, 100);
                this.AppContext.WindowManager.Shell.TryInvoke(() =>
                {
                    Progress = clamped;
                    ProgressText = $"{clamped:F0}%";
                });
            });
            string? path;
            try
            {
                path = await UpdateService.DownloadProgramInfoAsync(progress, this.CTS.Token);
            }
            catch (OperationCanceledException)
            {
                StatusText = "已取消下载";
                return;
            }
            catch (HttpRequestException)
            {
                path = null;
            }
            catch (System.IO.IOException)
            {
                path = null;
            }
            catch (UnauthorizedAccessException)
            {
                path = null;
            }
            if (path == null)
            {
                StatusText = LanguageService.GetString("AppUpdate_DownloadFailed") ?? "下载失败";
                LegacyMessageBox.ShowError(LanguageService.GetString("AppUpdate_DownloadFailed"));
                return;
            }
            Progress = 100;
            ProgressText = "100%";
            StatusText = "正在启动安装程序…";
            ProcessStartInfo info = new ProcessStartInfo(path);
            info.Verb = "runas";
            info.UseShellExecute = true;
            Process.Start(info);
            await global::Haiyu.Services.DesktopPages.ShutdownAllAsync();
        }
        finally
        {
            IsDownloading = false;
        }
    }
}
