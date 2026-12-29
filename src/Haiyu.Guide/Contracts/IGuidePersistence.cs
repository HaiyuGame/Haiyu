namespace Haiyu.Guide.Contracts;

/// <summary>
/// 指引已读/完成状态持久化接口，由宿主应用接入自身配置系统。
/// </summary>
public interface IGuidePersistence
{
    /// <summary>
    /// 读取已完成或已看过的指引键集合。
    /// </summary>
    Task<IReadOnlyCollection<string>> LoadCompletedKeysAsync(CancellationToken ct = default);

    /// <summary>
    /// 持久化已完成或已看过的指引键集合。
    /// </summary>
    Task SaveCompletedKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct = default);
}
