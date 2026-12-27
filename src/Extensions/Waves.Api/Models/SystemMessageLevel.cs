namespace Waves.Api.Models;

/// <summary>
/// 系统应用消息严重级别枚举，用于在灵动岛与通知面板中区分图标和配色。
/// </summary>
public enum SystemMessageLevel
{
    /// <summary>
    /// 普通提示信息。
    /// </summary>
    Info = 0,

    /// <summary>
    /// 操作成功通知。
    /// </summary>
    Success = 1,

    /// <summary>
    /// 警告提醒。
    /// </summary>
    Warning = 2,

    /// <summary>
    /// 错误或异常提醒。
    /// </summary>
    Error = 3,
}
