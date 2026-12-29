namespace Haiyu.Guide.Models;

/// <summary>
/// 一组完整的操作指引流程描述（可绑定到指定页面作用域或作为全局导览）。
/// </summary>
public sealed record GuideFlowDescriptor
{
    /// <summary>
    /// 流程全局唯一标识。
    /// </summary>
    public required string FlowId { get; init; }

    /// <summary>
    /// 绑定的页面作用域键（如 <c>page.home</c> 或 <c>global.shell</c>）。
    /// </summary>
    public required string ScopeKey { get; init; }

    /// <summary>
    /// 流程标题（用于浮窗顶部标签与总览栏展示）。
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// 流程副标题。
    /// </summary>
    public string Subtitle { get; init; } = string.Empty;

    /// <summary>
    /// 流程版本号；版本递增后会重新视为未读指引，便于新版本功能提醒。
    /// </summary>
    public int Version { get; init; } = 1;

    /// <summary>
    /// 是否为全局导览（在所有页面中均作为备选标签展示）。
    /// </summary>
    public bool IsGlobal { get; init; }

    /// <summary>
    /// 有序步骤集合。
    /// </summary>
    public required IReadOnlyList<GuideStepDescriptor> Steps { get; init; }

    /// <summary>
    /// 用于持久化已读状态的复合键。
    /// </summary>
    public string CompletionKey => $"{FlowId}@{Version}";
}
