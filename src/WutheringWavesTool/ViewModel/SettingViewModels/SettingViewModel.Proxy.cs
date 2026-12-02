using Haiyu.Models.Settings;
using Microsoft.Windows.AppLifecycle;
using Waves.Settings.Models;
using Windows.ApplicationModel.Core;

namespace Haiyu.ViewModel;

partial class SettingViewModel
{
    public ObservableCollection<ProxySettingItem> ProxyItems { get; } =
    [
        new("AppUpdate", "应用更新代理"),
        new("GameDownload", "游戏下载代理"),
        new("Default", "普通请求代理"),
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

    [ObservableProperty]
    public partial string ProxyStatus { get; set; } = "";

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
            ProxyStatus = "代理配置已读取，保存后对后续请求生效。";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (IsAlive) ProxyStatus = $"读取失败：{ex.Message}";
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
                ProxyStatus = $"{item.Title}：请输入主机地址及 1–65535 的端口。";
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
            if (IsAlive) ProxyStatus = "代理配置已保存。";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (IsAlive) ProxyStatus = $"保存失败：{ex.Message}";
        }
        finally
        {
            if (IsAlive) ProxySettingsBusy = false;
        }

        AppRestartFailureReason restartError = AppInstance.Restart(null);
    });
}
