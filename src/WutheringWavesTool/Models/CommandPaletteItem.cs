namespace Haiyu.Models;

/// <summary>
/// 全局命令面板单个可执行指令条目（全强类型，兼容 Native AOT）。
/// </summary>
public sealed class CommandPaletteItem
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string Subtitle { get; init; } = string.Empty;

    public required string Category { get; init; }

    public string IconGlyph { get; init; } = "\uE756";

    public string? ShortcutHint { get; init; }

    public string Keywords { get; init; } = string.Empty;

    public int Priority { get; init; }

    public required Func<Task> ExecuteAsync { get; init; }

    public Visibility ShortcutVisibility =>
        string.IsNullOrEmpty(ShortcutHint) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility SubtitleVisibility =>
        string.IsNullOrEmpty(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
}
