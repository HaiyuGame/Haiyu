using Waves.Settings;
using Waves.Settings.Models;

var folder = Path.Combine(Path.GetTempPath(), "Haiyu.ProxyTests", Guid.NewGuid().ToString("N"));
var file = Path.Combine(folder, "proxy.json");
var settings = new SystemProxySettings(file);
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS: {name}");
}
try
{
    Check(!await settings.GetAppUpdateProxyEnableAsync(), "update disabled by default");
    Check(!await settings.GetGameDownloadProxyEnableAsync(), "game disabled by default");
    Check(!await settings.GetDefaultProxyEnableAsync(), "requests disabled by default");
    Check(await settings.GetAppUpdateProxyConfigAsync() is null, "missing update config is null");
    Check(await settings.GetGameDownloadProxyConfigAsync() is null, "missing game config is null");
    Check(await settings.GetDefaultProxyConfigAsync() is null, "missing request config is null");
    var config = new SystemProxyConfig
    {
        Type = ProxyType.Sockets5,
        Socks5Proxy = new() { Host = "localhost", Port = 1080, UserName = "test-user", Password = "test-password" },
        HttpsProxy = new() { Host = "proxy.example", Port = 8443, UserName = "https-user", Password = "https-password" },
    };
    await settings.SetAppUpdateProxyConfigAsync(config);
    await settings.SetAppUpdateProxyEnableAsync(true);
    config.Type = ProxyType.Https;
    await settings.SetGameDownloadProxyConfigAsync(config);
    await settings.SetGameDownloadProxyEnableAsync(false);
    config.Type = ProxyType.System;
    await settings.SetDefaultProxyConfigAsync(config);
    await settings.SetDefaultProxyEnableAsync(true);
    var reloaded = new SystemProxySettings(file);
    var update = await reloaded.GetAppUpdateProxyConfigAsync();
    var game = await reloaded.GetGameDownloadProxyConfigAsync();
    var request = await reloaded.GetDefaultProxyConfigAsync();
    Check(update?.Type == ProxyType.Sockets5 && await reloaded.GetAppUpdateProxyEnableAsync(), "update round-trip");
    Check(game?.Type == ProxyType.Https && !await reloaded.GetGameDownloadProxyEnableAsync(), "game round-trip retains disabled config");
    Check(request?.Type == ProxyType.System && await reloaded.GetDefaultProxyEnableAsync(), "request round-trip");
    Check(update?.Socks5Proxy is { Host: "localhost", Port: 1080, UserName: "test-user", Password: "test-password" }, "SOCKS5 fields round-trip");
    Check(game?.HttpsProxy is { Host: "proxy.example", Port: 8443, UserName: "https-user", Password: "https-password" }, "HTTPS fields round-trip");
    await reloaded.SetDefaultProxyConfigAsync(null);
    Check(await new SystemProxySettings(file).GetDefaultProxyConfigAsync() is null, "clear config");
    await reloaded.SetDefaultProxyConfigAsync(new() { Type = ProxyType.Null });
    Check((await new SystemProxySettings(file).GetDefaultProxyConfigAsync())?.Type == ProxyType.Null, "no-proxy round-trip");
    await ProxyRoutingTests.RunAsync(settings, Check);
    using var cts = new CancellationTokenSource();
    cts.Cancel();
    try
    {
        await reloaded.SetDefaultProxyEnableAsync(false, cts.Token);
        throw new Exception("expected cancellation");
    }
    catch (OperationCanceledException) { Console.WriteLine("PASS: canceled write"); }
}
finally
{
    // Only remove files created by this test; no recursive directory deletion.
    if (File.Exists(file)) File.Delete(file);
    if (Directory.Exists(folder)) Directory.Delete(folder);
}
