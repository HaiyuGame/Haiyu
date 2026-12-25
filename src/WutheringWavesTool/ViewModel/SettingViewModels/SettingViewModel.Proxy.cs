using Haiyu.Models.Settings;
using Haiyu.Plugin.Services;
using Microsoft.Windows.AppLifecycle;
using Waves.Settings.Models;
using Windows.ApplicationModel.Core;

namespace Haiyu.ViewModel;

partial class SettingViewModel
{
    public ObservableCollection<ProxySettingItem> ProxyItems { get; } =
    [
        new("AppUpdate", LanguageService.GetString("ProxyAppUpdalte")),
        new("GameDownload", LanguageService.GetString("ProxyGameDownloadName")),
        new("Default", LanguageService.GetString("ProxyDefaultName")),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditProxySettings))]
    [NotifyCanExecuteChangedFor(nameof(SaveProxySettingsCommand))]
    public partial bool ProxySettingsLoaded { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditProxySettings))]
    [NotifyCanExecuteChangedFor(nameof(SaveProxySettingsCommand))]
    [NotifyCanExecuteChangedFor(nameof(LoadProxySettingsCommand))]
    public partial bool ProxySettingsBusy { get; set; }

    public bool CanEditProxySettings => ProxySettingsLoaded && !ProxySettingsBusy;
    public bool CanLoadProxySettings => !ProxySettingsBusy;


    [RelayCommand(CanExecute = nameof(CanLoadProxySettings))]
    private Task LoadProxySettings() => RunWhileAliveAsync(async token =>
    {
        ProxySettingsBusy = true;
        try
        {
            var updateEnabled = await SystemProxySettings.GetAppUpdateProxyEnableAsync(token);
            var update = await SystemProxySettings.GetAppUpdateProxyConfigAsync(token);
            var gameEnabled = await SystemProxySettings.GetGameDownloadProxyEnableAsync(token);
            var game = await SystemProxySettings.GetGameDownloadProxyConfigAsync(token);
            var defaultEnabled = await SystemProxySettings.GetDefaultProxyEnableAsync(token);
            var defaults = await SystemProxySettings.GetDefaultProxyConfigAsync(token);
            token.ThrowIfCancellationRequested();
            ProxyItems[0].Load(updateEnabled, update);
            ProxyItems[1].Load(gameEnabled, game);
            ProxyItems[2].Load(defaultEnabled, defaults);
            ProxySettingsLoaded = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
        }
        finally
        {
            if (IsAlive) ProxySettingsBusy = false;
        }
    });

    [RelayCommand(CanExecute = nameof(CanEditProxySettings))]
    private Task SaveProxySettings() => RunWhileAliveAsync(async token =>
    {
        var values = ProxyItems.Select(item => (item.Title, item.Enabled, Config: item.Snapshot())).ToArray();
        foreach (var item in values)
        {
            if (!item.Enabled) continue;
            Socks5ProxyOption? endpoint = item.Config.Type switch
            {
                ProxyType.Sockets5 => item.Config.Socks5Proxy,
                ProxyType.Https => item.Config.HttpsProxy,
                _ => null,
            };
            if (endpoint is not null && (string.IsNullOrWhiteSpace(endpoint.Host)
                || endpoint.Port is < 1 or > 65535))
            {
                return;
            }
        }
        ProxySettingsBusy = true;
        try
        {
            // Routing handlers resolve the new configuration on the next request.
            await SystemProxySettings.SetAppUpdateProxyConfigAsync(values[0].Config, token);
            await SystemProxySettings.SetAppUpdateProxyEnableAsync(values[0].Enabled, token);
            await SystemProxySettings.SetGameDownloadProxyConfigAsync(values[1].Config, token);
            await SystemProxySettings.SetGameDownloadProxyEnableAsync(values[1].Enabled, token);
            await SystemProxySettings.SetDefaultProxyConfigAsync(values[2].Config, token);
            await SystemProxySettings.SetDefaultProxyEnableAsync(values[2].Enabled, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
        }
        finally
        {
            if (IsAlive) ProxySettingsBusy = false;
        }

        AppRestartFailureReason restartError = AppInstance.Restart(null);
    });
}
