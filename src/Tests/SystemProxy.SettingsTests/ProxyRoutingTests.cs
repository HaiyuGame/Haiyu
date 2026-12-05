using System.Net;
using System.Text.Json;
using Waves.Settings;
using Waves.Settings.Models;

internal static class ProxyRoutingTests
{
    public static async Task RunAsync(SystemProxySettings settings, Action<bool, string> check)
    {
        check(((SystemProxyConfig?)null).GetProxy() is null, "disabled is direct");
        check(new SystemProxyConfig { Type = ProxyType.Null }.GetProxy() is null, "Null is direct");
        check(ReferenceEquals(new SystemProxyConfig { Type = ProxyType.System }.GetProxy(), HttpClient.DefaultProxy), "system proxy explicitly selected");
        var config = new SystemProxyConfig
        {
            Type = ProxyType.Sockets5,
            Socks5Proxy = new() { Host = "[::1]", Port = 1080, UserName = "user", Password = "password" },
            HttpsProxy = new() { Host = "localhost", Port = 8443, UserName = "tls-user", Password = "tls-password" },
        };
        var socks = (WebProxy)config.GetProxy()!;
        check(socks.Address is { Scheme: "socks5", Port: 1080 } && socks.Address.Host.Contains("::1"), "SOCKS5 IPv6 address");
        check(socks.Credentials?.GetCredential(socks.Address!, "Basic") is { UserName: "user", Password: "password" }, "SOCKS5 credentials");
        config.Type = ProxyType.Https;
        var https = (WebProxy)config.GetProxy()!;
        check(https.Address is { Scheme: "https", Port: 8443 }, "HTTPS proxy scheme");
        check(https.Credentials?.GetCredential(https.Address!, "Basic") is { UserName: "tls-user", Password: "tls-password" }, "HTTPS credentials");
        var legacy = JsonSerializer.Deserialize("""{"Type":2,"Socks5Proxy":{"Host":"localhost","Port":"1080"},"HttpsProxy":{"Host":"","Port":""}}""", ProxyConfigJsonContext.Default.SystemProxyConfig);
        check(legacy?.Socks5Proxy?.Port == 1080 && legacy.HttpsProxy?.Port == 0, "legacy numeric and empty string ports");
        var invalid = false;
        try { new SystemProxyConfig { Type = ProxyType.Https }.GetProxy(); }
        catch (ArgumentException) { invalid = true; }
        check(invalid, "missing proxy endpoint rejected");

        await settings.SetDefaultProxyConfigAsync(config);
        await settings.SetDefaultProxyEnableAsync(false);
        var transports = new List<RecordingHandler>();
        var router = new SettingsProxyHandler(settings, ProxyCategory.Default, current =>
        {
            var handler = new RecordingHandler(current?.Type ?? ProxyType.Null);
            transports.Add(handler);
            return handler;
        });
        using var client = new HttpClient(router);
        check(await client.GetStringAsync("https://fixture.example/first") == "Null", "disabled configuration not used");
        await settings.SetDefaultProxyEnableAsync(true);
        check(await client.GetStringAsync("https://fixture.example/second") == "Https", "saved configuration affects next request");
        check(!transports[0].Disposed, "configuration switch preserves earlier transport");
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.GetStringAsync("https://fixture.example/concurrent")));
        check(transports.Count == 2, "same configuration reuses pool under concurrency");
        await settings.SetDefaultProxyEnableAsync(false);
        check(await client.GetStringAsync("https://fixture.example/third") == "Null", "disable takes effect without replacing client");
        client.Dispose();
        check(transports.All(t => t.Disposed), "owner disposes every retained transport");

        await settings.SetAppUpdateProxyConfigAsync(config);
        await settings.SetAppUpdateProxyEnableAsync(true);
        await settings.SetGameDownloadProxyConfigAsync(new() { Type = ProxyType.System });
        await settings.SetGameDownloadProxyEnableAsync(true);
        check((await settings.GetProxyConfigAsync(ProxyCategory.AppUpdate))?.Type == ProxyType.Https, "update category isolated");
        check((await settings.GetProxyConfigAsync(ProxyCategory.GameDownload))?.Type == ProxyType.System, "download category isolated");
        check(await settings.GetProxyConfigAsync(ProxyCategory.Default) is null, "ordinary category isolated");
    }

    private sealed class RecordingHandler(ProxyType type) : HttpMessageHandler
    {
        public bool Disposed { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(type.ToString()) });
        }
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
}
