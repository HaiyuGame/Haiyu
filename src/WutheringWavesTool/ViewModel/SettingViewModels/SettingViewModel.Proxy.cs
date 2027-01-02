using Haiyu.Models.Settings;
using Microsoft.Windows.AppLifecycle;
using Waves.Core.Helpers;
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
    [NotifyCanExecuteChangedFor(nameof(SaveProxySettingsOnlyCommand))]
    public partial bool ProxySettingsLoaded { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditProxySettings))]
    [NotifyCanExecuteChangedFor(nameof(SaveProxySettingsCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveProxySettingsOnlyCommand))]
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
    private Task SaveProxySettingsOnly() =>
        RunWhileAliveAsync(token => SaveProxySettingsCoreAsync(restartAfterSave: false, token));

    [RelayCommand(CanExecute = nameof(CanEditProxySettings))]
    private Task SaveProxySettings() =>
        RunWhileAliveAsync(token => SaveProxySettingsCoreAsync(restartAfterSave: true, token));

    private async Task<bool> SaveProxySettingsCoreAsync(bool restartAfterSave, CancellationToken token)
    {
        var values = ProxyItems.Select(item => (item.Title, item.Enabled, Config: item.Snapshot())).ToArray();
        foreach (var item in values)
        {
            var validation = ProxyValidationHelper.Validate(item.Enabled, item.Config);
            if (!validation.IsValid)
            {
                await WindowManager.Shell.TipShow.ShowMessageAsync(
                    $"{item.Title}：{validation.ErrorMessage}",
                    Symbol.Clear
                );
                return false;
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
            await WindowManager.Shell.TipShow.ShowMessageAsync(
                $"保存代理配置失败：{ex.Message}",
                Symbol.Clear
            );
            return false;
        }
        finally
        {
            if (IsAlive) ProxySettingsBusy = false;
        }

        if (!restartAfterSave)
        {
            await WindowManager.Shell.TipShow.ShowMessageAsync(
                "代理配置已保存并立即生效",
                Symbol.Accept
            );
            return true;
        }

        AppRestartFailureReason restartError = AppInstance.Restart(null);
        return restartError == AppRestartFailureReason.RestartPending;
    }

    public async Task TestProxyItemAsync(ProxySettingItem? item)
    {
        if (item is null || item.IsTesting)
        {
            return;
        }

        var config = item.Snapshot();
        if (!item.Enabled)
        {
            item.TestStatusText = "当前未启用，将直连网络";
        }
        else
        {
            var validation = ProxyValidationHelper.Validate(item.Enabled, config);
            if (!validation.IsValid)
            {
                item.TestStatusText = $"配置无效：{validation.ErrorMessage}";
                return;
            }
        }

        item.IsTesting = true;
        item.TestStatusText = "正在测试连通性…";
        try
        {
            var proxy = item.Enabled ? config.GetProxy() : null;
            using var handler = new SocketsHttpHandler
            {
                Proxy = proxy,
                UseProxy = proxy is not null,
                ConnectTimeout = TimeSpan.FromSeconds(5),
            };
            using var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(6),
            };
            using var request = new HttpRequestMessage(HttpMethod.Head, "https://www.kurogames.com/");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, LifetimeToken);
            sw.Stop();
            item.TestStatusText = $"连通成功 · {sw.ElapsedMilliseconds} ms (HTTP {(int)response.StatusCode})";
        }
        catch (TaskCanceledException)
        {
            item.TestStatusText = "连接超时（> 6s）";
        }
        catch (Exception ex)
        {
            item.TestStatusText = $"连接失败：{ex.InnerException?.Message ?? ex.Message}";
        }
        finally
        {
            item.IsTesting = false;
        }
    }
}
