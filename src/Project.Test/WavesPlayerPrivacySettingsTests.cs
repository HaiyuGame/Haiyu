using Waves.Core.Models;

namespace Project.Test;

[TestClass]
public sealed class WavesPlayerPrivacySettingsTests
{
    private DirectoryInfo _directory = null!;
    private string SettingsPath => Path.Combine(_directory.FullName, "Settings.json");

    [TestInitialize]
    public void Initialize()
    {
        _directory = Directory.CreateTempSubdirectory("haiyu-player-privacy-test-");
    }

    [TestCleanup]
    public void Cleanup()
    {
        _directory.Delete(true);
    }

    [TestMethod]
    public async Task PlayerIdIsVisibleByDefault()
    {
        var settings = new WavesPlayerPrivacySettings(new GameLocalConfig(SettingsPath), "server-a", 100001);

        Assert.IsFalse(await settings.GetPlayerIdHiddenAsync());
        Assert.IsFalse(File.Exists(SettingsPath));
    }

    [TestMethod]
    public async Task VisibilityIsIndependentForEachPlayerAndServer()
    {
        var config = new GameLocalConfig(SettingsPath);
        var first = new WavesPlayerPrivacySettings(config, "server-a", 100001);
        var second = new WavesPlayerPrivacySettings(config, "server-a", 100002);
        var otherServer = new WavesPlayerPrivacySettings(config, "server-b", 100001);

        Assert.IsTrue(await first.SetPlayerIdHiddenAsync(true));
        Assert.IsTrue(await first.GetPlayerIdHiddenAsync());
        Assert.IsFalse(await second.GetPlayerIdHiddenAsync());
        Assert.IsFalse(await otherServer.GetPlayerIdHiddenAsync());

        Assert.IsTrue(await second.SetPlayerIdHiddenAsync(true));
        Assert.IsTrue(await first.SetPlayerIdHiddenAsync(false));
        Assert.IsFalse(await first.GetPlayerIdHiddenAsync());
        Assert.IsTrue(await second.GetPlayerIdHiddenAsync());
        Assert.IsFalse(await otherServer.GetPlayerIdHiddenAsync());
    }

    [TestMethod]
    public async Task BothHiddenAndVisibleChoicesSurviveReloadWithoutChangingOtherSettings()
    {
        var config = new GameLocalConfig(SettingsPath);
        Assert.IsTrue(await config.SaveConfigAsync(GameLocalSettingName.LocalGameVersion, "test-version"));
        var settings = new WavesPlayerPrivacySettings(config, "server-a", 100001);
        Assert.IsTrue(await settings.SetPlayerIdHiddenAsync(true));

        var reloadedConfig = new GameLocalConfig(SettingsPath);
        var reloaded = new WavesPlayerPrivacySettings(reloadedConfig, "server-a", 100001);
        Assert.IsTrue(await reloaded.GetPlayerIdHiddenAsync());
        Assert.IsTrue(await reloaded.SetPlayerIdHiddenAsync(false));

        var finalConfig = new GameLocalConfig(SettingsPath);
        var finalSettings = new WavesPlayerPrivacySettings(finalConfig, "server-a", 100001);
        Assert.IsFalse(await finalSettings.GetPlayerIdHiddenAsync());
        Assert.AreEqual("test-version", await finalConfig.GetConfigAsync(GameLocalSettingName.LocalGameVersion));
    }
}
