using Waves.Settings.Models;

namespace Waves.Settings;

public enum ProxyCategory { Default, GameDownload, AppUpdate }

/// <summary>
/// Haiyu 代理设置
/// </summary>
#region 应用更新代理
[Settings<bool>(Name = "AppUpdateProxyEnable", DefaultValue = "false")]
[Settings<SystemProxyConfig>(
    Name = "AppUpdateProxyConfig",
    Nullable = true,
    JsonTypeInfoContextType = typeof(ProxyConfigJsonContext),
    JsonTypeInfoPropertyName = nameof(ProxyConfigJsonContext.Default.SystemProxyConfig)
)]
#endregion
#region 游戏下载代理
[Settings<bool>(Name = "GameDownloadProxyEnable", DefaultValue = "false")]
[Settings<SystemProxyConfig>(
    Name = "GameDownloadProxyConfig",
    Nullable = true,
    JsonTypeInfoContextType = typeof(ProxyConfigJsonContext),
    JsonTypeInfoPropertyName = nameof(ProxyConfigJsonContext.Default.SystemProxyConfig)
)]
#endregion
#region 普通请求代理
[Settings<bool>(Name = "DefaultProxyEnable", DefaultValue = "false")]
[Settings<SystemProxyConfig>(
    Name = "DefaultProxyConfig",
    Nullable = true,
    JsonTypeInfoContextType = typeof(ProxyConfigJsonContext),
    JsonTypeInfoPropertyName = nameof(ProxyConfigJsonContext.Default.SystemProxyConfig)
)]
#endregion
public partial class SystemProxySettings : SettingBase
{
    public SystemProxySettings()
        : this(Path.Combine(AppSettings.BassFolder, "proxy.json")) { }

    public SystemProxySettings(string configPath)
        : base(configPath) { }
    /// <summary>Disabled means direct, not an implicit fallback to the system proxy.</summary>
    public async Task<SystemProxyConfig?> GetProxyConfigAsync(ProxyCategory category, CancellationToken token = default)
    {
        return category switch
        {
            ProxyCategory.Default => await GetDefaultProxyEnableAsync(token)
                ? await GetDefaultProxyConfigAsync(token) : null,
            ProxyCategory.GameDownload => await GetGameDownloadProxyEnableAsync(token)
                ? await GetGameDownloadProxyConfigAsync(token) : null,
            ProxyCategory.AppUpdate => await GetAppUpdateProxyEnableAsync(token)
                ? await GetAppUpdateProxyConfigAsync(token) : null,
            _ => throw new ArgumentOutOfRangeException(nameof(category)),
        };
    }
}
