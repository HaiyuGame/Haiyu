using System;
using System.Collections.Generic;
using System.Text;
using Haiyu.Common.Contracts;
using Haiyu.Plugin.Common.LegacyMessageBox;
using Haiyu.Plugin.Contracts;
using Haiyu.Plugin.Models;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class UpdateAppViewModel : DialogViewModelBase
{
    private DisplayVersionInfo _info;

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
            info.IsApply == true
                ? SkipVisiblity = Visibility.Collapsed
                : SkipVisiblity = Visibility.Visible;
    }

    [RelayCommand]
    async Task SkipAppUpdate()
    {
        await AppSettings.SetSkipAppVersionAsync(_info.Version);
        await this.Close();
    }

    [RelayCommand]
    async Task DownloadAppUpdate()
    {
        IProgress<double> progress = new Progress<double>(s =>
        {
            this.AppContext.WindowManager.Shell.TryInvoke(() =>
            {
                Progress = s;
            });
        });
        string? path;
        try
        {
            path = await UpdateService.DownloadProgramInfoAsync(progress, this.CTS.Token);
        }
        catch (OperationCanceledException)
        {
            return;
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
            LegacyMessageBox.ShowError(LanguageService.GetString("AppUpdate_DownloadFailed"));
            return;
        }
        ProcessStartInfo info = new ProcessStartInfo(path);
        info.Verb = "runas";
        info.UseShellExecute = true;
        Process.Start(info);
        Instance.Host.Services.GetRequiredService<WinUiApplicationHost>().RequestShutdown();
    }
}
