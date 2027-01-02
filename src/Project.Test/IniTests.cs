using System.Text;
using Waves.Core.INI;

namespace Project.Test;

[TestClass]
public class IniTests
{
    [TestMethod]
    public async Task FromStreamAsync_ParsesSectionsAndKeys_WithoutLockException()
    {
        const string sample = """
            [General]
            Name=Haiyu
            Version = 1.6.1

            [Display]
            Width=1920
            """;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(sample));
        var ini = new Ini();
        await ini.FromStreamAsync(stream, Encoding.UTF8);

        Assert.AreEqual("Haiyu", await ini.GetValueAsync("General", "Name"));
        Assert.AreEqual("1.6.1", await ini.GetValueAsync("General", "Version"));
        Assert.AreEqual("1920", await ini.GetValueAsync("Display", "Width"));
        Assert.IsNull(await ini.GetValueAsync("Missing", "Key"));
    }

    [TestMethod]
    public async Task SetValueAsync_UpdatingExistingKey_PersistsToFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"haiyu_ini_{Guid.NewGuid():N}");
        var path = Path.Combine(dir, "config.ini");
        try
        {
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(path, "[General]\r\nTheme=Dark\r\n", Encoding.UTF8);

            var ini = new Ini();
            await ini.FromFileAsync(path, Encoding.UTF8);
            await ini.SetValueAsync("General", "Theme", "Light");

            var reloaded = new Ini();
            await reloaded.FromFileAsync(path, Encoding.UTF8);
            Assert.AreEqual("Light", await reloaded.GetValueAsync("General", "Theme"));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [TestMethod]
    public async Task SetValueAsync_AddingNewKey_PersistsAndCreatesMissingDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), $"haiyu_ini_new_{Guid.NewGuid():N}");
        var path = Path.Combine(root, "nested", "settings.ini");
        try
        {
            var ini = new Ini();
            await ini.SetValueAsync("App", "Language", "zh-CN");
            await ini.SaveToFileAsync(path, Encoding.UTF8);

            var reloaded = new Ini();
            await reloaded.FromFileAsync(path, Encoding.UTF8);
            Assert.AreEqual("zh-CN", await reloaded.GetValueAsync("App", "Language"));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
