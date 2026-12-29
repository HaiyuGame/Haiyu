namespace Haiyu.Guide.Styles;

/// <summary>
/// 操作指引覆盖层资源字典代码后置，提供 AOT 安全的 <c>x:Bind</c> 静态辅助函数。
/// </summary>
public sealed partial class GuideOverlay : ResourceDictionary
{
    public GuideOverlay()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 布尔值转可见性（用于纯 <c>x:Bind</c> 无反射绑定）。
    /// </summary>
    public static Visibility BoolToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// 当前选中标签的不透明度映射。
    /// </summary>
    public static double SelectedTabOpacity(bool isSelected) => isSelected ? 1.0 : 0.68;

    /// <summary>
    /// 当前步骤在总览清单中的强调条可见性。
    /// </summary>
    public static Visibility CurrentIndicatorVisibility(bool isCurrent) =>
        isCurrent ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// 步骤项的文字不透明度（当前步骤全亮，已完成略淡，未到正常）。
    /// </summary>
    public static double StepItemOpacity(bool isCurrent, bool isCompleted) =>
        isCurrent ? 1.0 : (isCompleted ? 0.72 : 0.88);
}
