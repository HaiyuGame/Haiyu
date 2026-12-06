namespace Waves.Core.Models;

public sealed class WavesPlayerPrivacySettings(
    GameLocalConfig config,
    string serverName,
    int playerId
)
{
    private readonly string _playerIdHiddenKey = $"WavesPlayerIdHidden:{serverName}:{playerId}";

    public async Task<bool> GetPlayerIdHiddenAsync(CancellationToken token = default)
    {
        var value = await config.GetConfigAsync(_playerIdHiddenKey, token);
        return bool.TryParse(value, out var hidden) && hidden;
    }

    public Task<bool> SetPlayerIdHiddenAsync(bool hidden, CancellationToken token = default)
    {
        return config.SaveConfigAsync(_playerIdHiddenKey, hidden.ToString(), token);
    }
}
