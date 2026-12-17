using System.Net;
using System.Text;
using Waves.Core.Contracts;
using Waves.Core.GameContext;
using Waves.Core.Models;
using Waves.Core.Models.CoreApi;
using Waves.Core.Services.GameResourceProvider;
using Waves.Settings.Models;

namespace Project.Test;

[TestClass]
public sealed class PunishBundleProviderTests
{
    [TestMethod]
    [DataRow("official", "G148", "10012", "10003")]
    [DataRow("bilibili", "G148", "10011", "10011")]
    [DataRow("en", "G143", "50015", "50004")]
    [DataRow("tw", "G279", "50016", "50004")]
    public async Task SinglePackUsesTheRegionalBundleRouteAndMigratesLegacyVersion(
        string channel, string gameId, string resId, string launcherId)
    {
        using var handler = new ManifestHandler();
        using var client = new HttpClient(handler);
        await CheckPlanAsync(client, channel, gameId, resId, launcherId, "4.9.0");
        Assert.IsTrue(handler.Requests.Any(uri => uri.AbsolutePath == "/patch-index"));
        Assert.IsTrue(handler.Requests.Any(uri => uri.AbsolutePath == "/full-index"));
    }

    [TestMethod]
    public async Task LivePunishProvidersReadUpgradeAndVerificationIndexes()
    {
        if (Environment.GetEnvironmentVariable("HAIYU_LIVE_PUNISH_PROVIDER_TEST") != "1")
            Assert.Inconclusive("Set HAIYU_LIVE_PUNISH_PROVIDER_TEST=1 to query public patch metadata.");

        using var client = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
        }) { Timeout = TimeSpan.FromSeconds(30) };
        await Task.WhenAll(
            CheckPlanAsync(client, "official", "G148", "10012", "10003", "4.9.0"),
            CheckPlanAsync(client, "bilibili", "G148", "10011", "10011", "4.9.0"),
            CheckPlanAsync(client, "en", "G143", "50015", "50004", "4.9.0"),
            CheckPlanAsync(client, "tw", "G279", "50016", "50004", "4.9.1"));
    }

    private static async Task CheckPlanAsync(
        HttpClient client, string channel, string gameId, string resId, string launcherId, string localVersion)
    {
        var breaker = new Breaker();
        var gray = new GrayExtension.GrayOpenService();
        KuroGameContextBaseV2 context = channel switch
        {
            "official" => GameContextFactory.GetMainPunishGameContextV2(breaker, gray),
            "bilibili" => GameContextFactory.GetBiliBiliPunishGameContextV2(breaker, gray),
            "en" => GameContextFactory.GetGlobalPunishGameContextV2(breaker, gray),
            "tw" => GameContextFactory.GetTwPunishGameContextV2(breaker, gray),
            _ => throw new ArgumentOutOfRangeException(nameof(channel)),
        };
        var config = context.Config;
        Assert.AreEqual(resId, config.AppId);
        Assert.AreEqual(launcherId, config.BunleLauncherAppId);
        Assert.AreEqual(gameId, config.GameID);
        Assert.AreEqual(channel, config.BunleServerCode);
        var path = $"/launcher/game/{launcherId}_{config.BunleAppKey}/{gameId}/{channel}/index.json";
        Assert.AreEqual(path, new Uri(config.BunleConfigUrl!).AbsolutePath);
        Assert.AreEqual(path, new Uri(config.BunleBackUpConfigUrl!).AbsolutePath);
        Assert.IsTrue(context.IsBunle);
        Assert.IsFalse(context.SupportsPackageType);
        Assert.IsTrue(string.IsNullOrEmpty(config.PackageStatePath));

        var root = Path.Combine(Path.GetTempPath(), "haiyu-punish-plan-" + Guid.NewGuid().ToString("N"));
        context.GamerConfigPath = root;
        context.HttpClientService = new Service(client);
        try
        {
            await context.InitAsync();
            var provider = (BundleGameResourceProvider)context.GameResourceProvider;
            Assert.IsTrue(await context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.LocalGameVersion, localVersion));
            var bundle = (await provider.GetBunlesAsync()).Single();
            Assert.AreEqual("default", bundle.BunleName);
            Assert.AreEqual("default", bundle.ResourceCommand);
            Assert.IsTrue(bundle.Install);
            var summary = await context.GetResourceSummaryAsync();
            Assert.AreEqual("default", summary.BundleName);
            Assert.AreEqual(localVersion, summary.LocalVersion);

            var update = await context.GetUpdateGameResourceAsync();
            Assert.AreEqual("2", update.ResourceVersion);
            Assert.AreEqual(GameResourceAvailability.Ready, update.Availability);
            Assert.AreEqual(localVersion, update.OldGameVersion);
            Assert.AreEqual(summary.OfficialVersion, update.NewGameVersion);
            Assert.AreEqual(GameResourcePackKind.Patch, update.ResourcePacks.Single().Kind);
            Assert.IsNull(update.PackageType);
            Assert.IsTrue(update.DefaultResource.Count + update.ZipResources.Count + update.PatchResources.Count > 0, channel);

            var verification = await context.GetVerificationResourceAsync(update.NewGameVersion);
            Assert.IsTrue(verification.DefaultResource.Count > 0, channel);
            Assert.AreEqual(0, verification.ZipResources.Count + verification.PatchResources.Count);
            Assert.AreEqual(localVersion, await context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameVersion));
            Console.WriteLine($"{channel}: {localVersion} -> {update.NewGameVersion}, patch plan and {verification.DefaultResource.Count} verification files");
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"战双 {channel} 更新计划验证失败：{exception.Message}", exception);
        }
        finally
        {
            context.CDNSpeedTester?.Dispose();
            (context.Logger.ILogger as IDisposable)?.Dispose();
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private sealed class ManifestHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Requests.Add(uri);
            // Simulate the primary metadata endpoint being temporarily unavailable.
            if (uri.AbsolutePath.EndsWith("/index.json") && uri.Host.StartsWith("prod-") && !uri.Host.Contains("volcdn"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

            var json = uri.AbsolutePath.EndsWith("/index.json")
                ? """
                {"cdnList":[{"url":"https://payload.example","p":1}],"bundles":{"default":{"resourcePacks":["default"]}},"resourcePacks":{"default":{"version":"7.0.0","size":100,"unCompressSize":250,"baseUrl":"/full","indexFile":"/full-index","patchConfig":[{"version":"4.9.0","size":20,"unCompressSize":50,"baseUrl":"/patch","indexFile":"/patch-index"}]}}}
                """
                : """{"resource":[{"dest":"PGR.exe","size":20,"md5":"fixture"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class Breaker : IIoCircuitBreaker
    {
        public bool TryAcquire() => true;
        public void Release() { }
    }

    private sealed class Service(HttpClient client) : IHttpClientService
    {
        public HttpClient HttpClient => client;
        public HttpClient GameDownloadClient => client;
        public HttpClient CreateHttpClient(SystemProxyConfig? config) => client;
        public void BuildClient(SystemProxyConfig? config = null) { }
    }
}
