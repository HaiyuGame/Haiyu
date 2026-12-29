namespace Haiyu.Guide.ViewModels;

/// <summary>
/// 浮窗步骤总览清单中的单条展示项 ViewModel。
/// </summary>
public sealed partial class GuideStepItemViewModel : ObservableObject
{
    public GuideStepItemViewModel(int index, string title, string iconGlyph)
    {
        Index = index;
        DisplayNumber = (index + 1).ToString("00");
        Title = title;
        IconGlyph = iconGlyph;
    }

    /// <summary>
    /// 步骤在流程中的索引（从 0 开始）。
    /// </summary>
    public int Index { get; }

    /// <summary>
    /// 补零后的两位显示序号（如 <c>01</c>）。
    /// </summary>
    public string DisplayNumber { get; }

    /// <summary>
    /// 步骤标题。
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 图标字形。
    /// </summary>
    public string IconGlyph { get; }

    /// <summary>
    /// 是否为当前激活步骤。
    /// </summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>
    /// 是否为当前步骤之前已浏览的步骤。
    /// </summary>
    [ObservableProperty]
    public partial bool IsCompleted { get; set; }
}
