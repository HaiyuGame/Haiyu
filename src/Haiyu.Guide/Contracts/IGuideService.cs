using Haiyu.Guide.Models;

namespace Haiyu.Guide.Contracts;

/// <summary>
/// 操作指引核心调度服务接口，不持有任何 UI 控件对象。
/// </summary>
public interface IGuideService : INotifyPropertyChanged
{
    /// <summary>
    /// 当前是否正在展示聚光灯指引覆盖层。
    /// </summary>
    bool IsOpen { get; }

    /// <summary>
    /// 浮窗内步骤总览目录是否展开。
    /// </summary>
    bool IsOverviewExpanded { get; }

    /// <summary>
    /// 当前活跃页面作用域键。
    /// </summary>
    string CurrentScopeKey { get; }

    /// <summary>
    /// 当前正在播放的指引流程。
    /// </summary>
    GuideFlowDescriptor? CurrentFlow { get; }

    /// <summary>
    /// 当前正在展示的指引步骤。
    /// </summary>
    GuideStepDescriptor? CurrentStep { get; }

    /// <summary>
    /// 当前步骤索引（从 0 开始，未打开时为 -1）。
    /// </summary>
    int CurrentStepIndex { get; }

    /// <summary>
    /// 当前流程总步骤数。
    /// </summary>
    int TotalSteps { get; }

    /// <summary>
    /// 是否允许回到上一步。
    /// </summary>
    bool CanGoPrevious { get; }

    /// <summary>
    /// 是否允许前往下一步。
    /// </summary>
    bool CanGoNext { get; }

    /// <summary>
    /// 当前是否为最后一步。
    /// </summary>
    bool IsLastStep { get; }

    /// <summary>
    /// 当前页面作用域下是否存在尚未查看过的指引流程（用于 `?` 按钮提示红点）。
    /// </summary>
    bool HasUnseenGuideForCurrentScope { get; }

    /// <summary>
    /// 当前作用域下可供切换的全部流程（页面专属排前，全局导览排后）。
    /// </summary>
    IReadOnlyList<GuideFlowDescriptor> AvailableFlowsForCurrentScope { get; }

    /// <summary>
    /// 异步加载持久化已读记录并初始化状态。
    /// </summary>
    Task InitializeAsync(CancellationToken ct = default);

    /// <summary>
    /// 动态注册或覆盖一个指引流程。
    /// </summary>
    void RegisterFlow(GuideFlowDescriptor flow);

    /// <summary>
    /// 更新当前页面作用域。
    /// </summary>
    void SetCurrentScope(string scopeKey);

    /// <summary>
    /// 启动当前页面作用域对应的首选指引流程。
    /// </summary>
    void StartForCurrentScope(bool expandOverview = false);

    /// <summary>
    /// 启动指定 ID 的指引流程。
    /// </summary>
    void StartFlow(string flowId, int startStepIndex = 0, bool expandOverview = false);

    /// <summary>
    /// 在当前浮窗内平滑切换到另一个可用流程。
    /// </summary>
    void SwitchFlow(string flowId);

    /// <summary>
    /// 前往下一步；若已在最后一步则自动完成并关闭。
    /// </summary>
    void NextStep();

    /// <summary>
    /// 返回上一步。
    /// </summary>
    void PreviousStep();

    /// <summary>
    /// 直接跳转至指定索引步骤。
    /// </summary>
    void JumpToStep(int index);

    /// <summary>
    /// 切换浮窗内步骤总览目录的展开状态。
    /// </summary>
    void ToggleOverview();

    /// <summary>
    /// 标记当前流程完成并关闭覆盖层。
    /// </summary>
    void Complete();

    /// <summary>
    /// 关闭覆盖层，可选择是否将当前流程记为已读。
    /// </summary>
    void Dismiss(bool markAsSeen = true);

    /// <summary>
    /// 判断指定流程当前版本是否已被查看或完成。
    /// </summary>
    bool IsFlowSeen(GuideFlowDescriptor flow);
}
