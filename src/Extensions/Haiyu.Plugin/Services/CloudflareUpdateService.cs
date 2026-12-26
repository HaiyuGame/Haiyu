using System.Diagnostics;
using System.Text.Json;
using Haiyu.Plugin.Contracts;
using Haiyu.Plugin.Models;
using Waves.Settings;

namespace Haiyu.Plugin.Services;

public sealed class CloudflareUpdateService : IUpdateService
{
    //"cdn.haiyu.party"
    private static readonly string[] Hosts = ["fast.haiyu.party"];
    private readonly Func<HttpClient> _client;
    private Release? _release;
    private string? _verified;

    public CloudflareUpdateService(SystemProxySettings settings)
        : this(() => new HttpClient(new SettingsProxyHandler(settings, ProxyCategory.AppUpdate)))
    { }

    internal CloudflareUpdateService(Func<HttpClient> client) => _client = client;

    private sealed record Release(Version Version, long Size, byte[] Hash, string? Changelog)
    {
        public string Url(string host) => $"https://{host}/version/Haiyu{Version}.exe";
    }

    private static Release Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (
            !Version.TryParse(root.GetProperty("version").GetString(), out var v)
            || v.Build < 0
            || root.GetProperty("fileName").GetString() != $"Haiyu{v}.exe"
            || !root.GetProperty("size").TryGetInt64(out long size)
            || size <= 0
            || root.GetProperty("sha256").GetString() is not { Length: 64 } hash
        )
            throw new InvalidDataException();
        var notes = root.TryGetProperty("changelog", out var text) && text.ValueKind == JsonValueKind.String
            ? text.GetString() : null;
        return new Release(v, size, Convert.FromHexString(hash), notes);
    }

    private async Task<Release> FetchAsync(CancellationToken token)
    {
        using var client = _client();
        client.Timeout = TimeSpan.FromSeconds(15);
        client.MaxResponseContentBufferSize = 65536;
        foreach (var host in Hosts)
        {
            try
            {
                return Parse(
                    await client.GetStringAsync($"https://{host}/version/latest.json", token)
                );
            }
            catch (Exception ex)
                when (ex
                        is HttpRequestException
                            or OperationCanceledException
                            or InvalidDataException
                            or JsonException
                            or FormatException
                            or InvalidOperationException
                            or KeyNotFoundException
                )
            {
                token.ThrowIfCancellationRequested();
            }
        }
        throw new InvalidDataException("无法获取 Haiyu 更新清单");
    }

    public async Task<bool> CheckProgramUpdateAsync(
        string currentVersion,
        CancellationToken token = default
    )
    {
        _verified = null;
        _release = await FetchAsync(token);
        return _release.Version > Version.Parse(currentVersion);
    }

    public async Task<DisplayVersionInfo?> GetLasterProgramInfoAsync(
        CancellationToken token = default
    )
    {
        var release = _release ??= await FetchAsync(token);
        return new DisplayVersionInfo
        {
            Version = release.Version.ToString(),
            Size = release.Size,
            UpdateAt = "",
            DownloadLink = release.Url(Hosts[0]),
            HelpLink = "https://github.com/HaiyuGame/Haiyu/releases/",
            Changelog = release.Changelog, UpdateSource = this,
        };
    }

    public async Task<string?> DownloadProgramInfoAsync(
        IProgress<double> progress,
        CancellationToken token = default
    )
    {
        _verified = null;
        var release = _release ??= await FetchAsync(token);
        using var client = _client();
        client.Timeout = TimeSpan.FromSeconds(30);
        foreach (var host in Hosts)
        {
            try
            {
                var downloader = new ParallelFileDownloader(client, progress);
                return _verified = await downloader.DownloadAsync(release.Url(host),
                    $"Haiyu{release.Version}.exe", release.Size, release.Hash, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
            }
        }
        return null;
    }

    public Task StartInstallProgramAsync()
    {
        var path = _verified ?? throw new InvalidOperationException("请先下载安装包");
        Process.Start("explorer.exe", $"/select, \"{path}\"");
        return Task.CompletedTask;
    }
}
