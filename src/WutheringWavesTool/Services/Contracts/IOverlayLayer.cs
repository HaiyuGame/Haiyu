using Haiyu.Models.Enums;

namespace Haiyu.Services.Contracts;

/// <summary>窗口内的单层叠加视图。所有操作均在 UI 线程执行。</summary>
public interface IOverlayLayer : IDisposable
{
    Grid? OwnerControl { get; set; }

    /// <summary>当前叠加层正在展示的内容视图；未打开时返回 null。</summary>
    UIElement? CurrentContent { get; }

    event EventHandler? Changed;

    void Show(UIElement ui, OverlayDirection direction = OverlayDirection.Right);

    /// <summary>成功显示后由叠加层接管 lifetime，返回时释放。已打开时返回 false。</summary>
    bool TryShow(UIElement ui, IDisposable? lifetime, OverlayDirection direction = OverlayDirection.Right);

    /// <summary>沿入场方向退出。动画结束前仍占用当前层，重复返回无效。</summary>
    void Back();

    bool IsShow();
}
