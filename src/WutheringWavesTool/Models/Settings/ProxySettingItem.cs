using Waves.Core.Helpers;
using Waves.Settings.Models;

namespace Haiyu.Models.Settings;

/// <summary>Editable proxy configuration, not a runtime proxy/client implementation.</summary>
public sealed partial class ProxySettingItem : ObservableObject
{
    public ProxySettingItem(string key, string title) { Key = key; Title = title; }
    public string Key { get; }
    public string Title { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    public partial bool Enabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSocks5))]
    [NotifyPropertyChangedFor(nameof(IsHttps))]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    public partial int TypeIndex { get; set; }

    public bool IsSocks5 => TypeIndex == (int)ProxyType.Sockets5;
    public bool IsHttps => TypeIndex == (int)ProxyType.Https;

    public string SummaryText => ProxyValidationHelper.FormatSummary(Enabled, Snapshot());

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTestStatusVisibility))]
    public partial string TestStatusText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTest))]
    public partial bool IsTesting { get; set; }

    public bool CanTest => !IsTesting;

    public Visibility HasTestStatusVisibility =>
        string.IsNullOrEmpty(TestStatusText) ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty]
    public partial Socks5ProxyOption Socks5 { get; set; } = new();

    [ObservableProperty]
    public partial HttpsProxyOption Https { get; set; } = new();

    public void Load(bool enabled, SystemProxyConfig? config)
    {
        Enabled = enabled;
        TypeIndex = config is not null && Enum.IsDefined(config.Type) ? (int)config.Type : 0;
        Socks5 = config?.Socks5Proxy ?? new();
        Https = config?.HttpsProxy ?? new();
        TestStatusText = string.Empty;
        OnPropertyChanged(nameof(SummaryText));
    }

    public SystemProxyConfig Snapshot() => new()
    {
        Type = (ProxyType)TypeIndex,
        Socks5Proxy = new() { Host = Socks5.Host, Port = Socks5.Port, UserName = Socks5.UserName, Password = Socks5.Password },
        HttpsProxy = new() { Host = Https.Host, Port = Https.Port, UserName = Https.UserName, Password = Https.Password },
    };
}
