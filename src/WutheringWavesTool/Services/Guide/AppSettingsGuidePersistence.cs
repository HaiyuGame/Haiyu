using Haiyu.Guide.Contracts;
using Waves.Settings;

namespace Haiyu.Services.Guide;

/// <summary>
/// 基于 <see cref="AppSettings"/> 的操作指引已读状态持久化适配器。
/// </summary>
public sealed class AppSettingsGuidePersistence : IGuidePersistence
{
    private readonly AppSettings _appSettings;

    public AppSettingsGuidePersistence(AppSettings appSettings)
    {
        _appSettings = appSettings;
    }

    public async Task<IReadOnlyCollection<string>> LoadCompletedKeysAsync(
        CancellationToken ct = default
    )
    {
        return await _appSettings.GetCompletedGuideIdsAsync(ct).ConfigureAwait(false);
    }

    public Task SaveCompletedKeysAsync(
        IReadOnlyCollection<string> keys,
        CancellationToken ct = default
    )
    {
        return _appSettings.SetCompletedGuideIdsAsync(keys, ct);
    }
}
