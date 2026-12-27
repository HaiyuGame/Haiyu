using Haiyu.DynamicIsland.Contracts;

namespace Haiyu.DynamicIsland.Selectors;

/// <summary>
/// AOT 安全的 <see cref="DataTemplateSelector"/>，按 <see cref="IDynamicIslandItem.Kind"/>
/// 无反射地分发灵动岛内容模板。
/// 后续新增自定义胶囊可直接扩展属性或注册到 <see cref="Templates"/> 字典中。
/// </summary>
public partial class DynamicIslandSlotTemplateSelector : DataTemplateSelector
{
    public DataTemplate? MusicTemplate { get; set; }

    public DataTemplate? GameTaskTemplate { get; set; }

    public DataTemplate? ServerSelectTemplate { get; set; }

    public DataTemplate? NotificationTemplate { get; set; }

    public DataTemplate? FallbackTemplate { get; set; }

    /// <summary>
    /// 可扩展的 Kind -&gt; DataTemplate 映射字典，用于注册更多自定义胶囊。
    /// </summary>
    public Dictionary<string, DataTemplate> Templates { get; } = new(StringComparer.Ordinal);

    protected override DataTemplate? SelectTemplateCore(object item)
    {
        return ResolveTemplate(item);
    }

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container)
    {
        return ResolveTemplate(item);
    }

    private DataTemplate? ResolveTemplate(object? item)
    {
        if (item is not IDynamicIslandItem islandItem)
        {
            return FallbackTemplate;
        }

        if (Templates.TryGetValue(islandItem.Kind, out var mapped))
        {
            return mapped;
        }

        return islandItem.Kind switch
        {
            "music" => MusicTemplate ?? FallbackTemplate,
            "game-task" => GameTaskTemplate ?? FallbackTemplate,
            "server-select" => ServerSelectTemplate ?? FallbackTemplate,
            "notification" => NotificationTemplate ?? FallbackTemplate,
            _ => FallbackTemplate,
        };
    }
}
