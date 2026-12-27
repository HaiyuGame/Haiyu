namespace Haiyu.DynamicIsland.Models.GameTask;

/// <summary>
/// 游戏核心任务流程步骤显示项（支持就地更新，避免列表容器反复销毁重建）。
/// </summary>
public sealed partial class GameTaskStepItem : ObservableObject
{
    public GameTaskStepItem(int index, string name, bool isCompleted, bool isCurrent)
    {
        Update(index, name, isCompleted, isCurrent);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepNumberText))]
    public partial int Index { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCompleted { get; set; }

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial string Glyph { get; set; } = "\uE91F";

    [ObservableProperty]
    public partial double StatusOpacity { get; set; } = 0.45;

    public string StepNumberText => $"{Index}.";

    /// <summary>
    /// 就地更新步骤状态字段，仅在值变化时通知绑定层。
    /// </summary>
    public void Update(int index, string name, bool isCompleted, bool isCurrent)
    {
        Index = index;
        Name = name;
        IsCompleted = isCompleted;
        IsCurrent = isCurrent;
        Glyph = isCompleted
            ? "\uE73E"
            : isCurrent
                ? "\uE768"
                : "\uE91F";
        StatusOpacity = isCompleted || isCurrent ? 1.0 : 0.45;
    }
}
