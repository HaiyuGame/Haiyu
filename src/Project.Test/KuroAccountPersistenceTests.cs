using Haiyu.KuroClient;
using MemoryPack;
using Waves.Core.Services;

namespace Project.Test;

[TestClass]
public class KuroAccountPersistenceTests
{
    [TestMethod]
    public async Task FailedAccountReplacementPreservesOriginalCredentials()
    {
        var directory = Directory.CreateTempSubdirectory("haiyu-account-fixture-");
        var path = Path.Combine(directory.FullName, "fixture.dat");
        byte[] old = [1, 2, 3, 4];
        await File.WriteAllBytesAsync(path, old);
        try
        {
            // 锁住实际要替换的文件（不共享删除），验证失败时原凭据逐字节保留。
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() => KuroAccountService.SaveAccountFileAsync(path,
                    new() { TokenId = "fixture-user", Token = "fixture-token", TokenDid = "fixture-device" }));
                CollectionAssert.AreEqual(old, await File.ReadAllBytesAsync(path));
                Assert.AreEqual(0, Directory.GetFiles(directory.FullName, "*.tmp").Length);
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    [TestMethod]
    public async Task SuccessfulAccountReplacementRoundTripsAndExcludesMenuText()
    {
        var directory = Directory.CreateTempSubdirectory("haiyu-account-fixture-");
        var path = Path.Combine(directory.FullName, "fixture.dat");
        try
        {
            var account = new LocalAccount
            {
                TokenId = "fixture-user", Token = "fixture-token", TokenDid = "fixture-device", ChooseText = "fixture-label",
            };
            await KuroAccountService.SaveAccountFileAsync(path, account);
            var bytes = await File.ReadAllBytesAsync(path);
            var copy = MemoryPackSerializer.Deserialize<LocalAccount>(bytes,
                new MemoryPackSerializerOptions { StringEncoding = StringEncoding.Utf8 });
            Assert.AreEqual(account.Token, copy!.Token);
            Assert.AreEqual(account.TokenId, copy.TokenId);
            Assert.AreEqual(string.Empty, copy.ChooseText);
            account.ChooseText = "different-label";
            await KuroAccountService.SaveAccountFileAsync(path, account);
            CollectionAssert.AreEqual(bytes, await File.ReadAllBytesAsync(path));
            Assert.AreEqual(0, Directory.GetFiles(directory.FullName, "*.tmp").Length);
        }
        finally { directory.Delete(recursive: true); }
    }
}
