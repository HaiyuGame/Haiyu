using Waves.Core.Models;

namespace Haiyu.DynamicIsland.Models;

/// <summary>
/// 灵动岛区服选择卡片中的单个区服选项显示模型。
/// </summary>
public sealed partial class ServerSelectOptionItem : ObservableObject
{
    public ServerSelectOptionItem(ServerDisplay server, string region)
    {
        Server = server;
        Region = region;
    }

    public ServerDisplay Server { get; }

    public string Display => Server.Display;

    public string Region { get; }

    [ObservableProperty]
    public partial ImageSource? Background { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentVisibility))]
    public partial bool IsCurrent { get; set; }

    public Visibility CurrentVisibility => IsCurrent ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;
}
