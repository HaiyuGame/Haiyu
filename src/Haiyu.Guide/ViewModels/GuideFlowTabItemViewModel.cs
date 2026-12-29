namespace Haiyu.Guide.ViewModels;

/// <summary>
/// 浮窗顶部“本页指引 / 全局导览”切换标签项 ViewModel。
/// </summary>
public sealed partial class GuideFlowTabItemViewModel : ObservableObject
{
    public GuideFlowTabItemViewModel(string flowId, string title)
    {
        FlowId = flowId;
        Title = title;
    }

    /// <summary>
    /// 流程唯一标识。
    /// </summary>
    public string FlowId { get; }

    /// <summary>
    /// 标签显示标题。
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 是否为当前选中标签。
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
