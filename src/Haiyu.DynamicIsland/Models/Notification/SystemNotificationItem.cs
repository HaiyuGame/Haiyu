using Haiyu.DynamicIsland.Messages;
using Waves.Api.Models;

namespace Haiyu.DynamicIsland.Models.Notification;

/// <summary>
/// 灵动岛应用消息通知列表项，封装 <see cref="SystemMessagerModel"/> 并提供级别配色与无强引用关闭命令。
/// </summary>
public sealed partial class SystemNotificationItem : ObservableObject
{
    public static readonly Color InfoAccent = Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8);
    public static readonly Color SuccessAccent = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81);
    public static readonly Color WarningAccent = Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B);
    public static readonly Color ErrorAccent = Color.FromArgb(0xFF, 0xEF, 0x44, 0x44);

    public SystemNotificationItem(SystemMessagerModel sourceModel)
    {
        SourceModel = sourceModel ?? throw new ArgumentNullException(nameof(sourceModel));
        Level = sourceModel.Level;
        AccentColor = GetAccentColor(Level);
        Glyph = GetGlyph(Level);
        LevelLabel = GetDefaultTitle(Level);
        Title = string.IsNullOrWhiteSpace(sourceModel.Title)
            ? LevelLabel
            : sourceModel.Title.Trim();
        Message = string.IsNullOrWhiteSpace(sourceModel.Message)
            ? Title
            : sourceModel.Message.Trim();
        TimeString = string.IsNullOrWhiteSpace(sourceModel.TimeString)
            ? sourceModel.Time.ToString("HH:mm:ss")
            : sourceModel.TimeString;
        DelaySeconds = sourceModel.Delay > 0 && double.IsFinite(sourceModel.Delay)
            ? sourceModel.Delay
            : 0.0;
        RemainingSeconds = DelaySeconds;
    }

    public SystemMessagerModel SourceModel { get; }

    public SystemMessageLevel Level { get; }

    public string LevelLabel { get; }

    public string Title { get; }

    public string Message { get; }

    public string TimeString { get; }

    public Color AccentColor { get; }

    public string Glyph { get; }

    public double DelaySeconds { get; }

    public bool IsPersistent => DelaySeconds <= 0.0;

    /// <summary>
    /// 当前剩余自动关闭秒数（由胶囊 ViewModel 计时器维护）。
    /// </summary>
    public double RemainingSeconds { get; set; }

    /// <summary>
    /// 根据消息级别获取对应的主题强调色。
    /// </summary>
    public static Color GetAccentColor(SystemMessageLevel level) =>
        level switch
        {
            SystemMessageLevel.Success => SuccessAccent,
            SystemMessageLevel.Warning => WarningAccent,
            SystemMessageLevel.Error => ErrorAccent,
            _ => InfoAccent,
        };

    /// <summary>
    /// 根据消息级别获取对应的 Fluent 图标字形。
    /// </summary>
    public static string GetGlyph(SystemMessageLevel level) =>
        level switch
        {
            SystemMessageLevel.Success => "\uE73E",
            SystemMessageLevel.Warning => "\uE7BA",
            SystemMessageLevel.Error => "\uEA39",
            _ => "\uEA8F",
        };

    /// <summary>
    /// 根据消息级别获取默认中文标题。
    /// </summary>
    public static string GetDefaultTitle(SystemMessageLevel level) =>
        level switch
        {
            SystemMessageLevel.Success => "操作成功",
            SystemMessageLevel.Warning => "警告提醒",
            SystemMessageLevel.Error => "异常提醒",
            _ => "系统通知",
        };

    [RelayCommand]
    private void Dismiss()
    {
        WeakReferenceMessenger.Default.Send(new DismissSystemNotificationItemMessage(this));
    }
}
