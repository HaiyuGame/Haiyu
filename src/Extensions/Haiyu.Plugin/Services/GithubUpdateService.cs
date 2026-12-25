using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Haiyu.Plugin.Common;
using Haiyu.Plugin.Contracts;
using Haiyu.Plugin.Models;
using Waves.Settings;

namespace Haiyu.Plugin.Services;

/// <summary>
/// Github更新源
/// </summary>
public class GithubUpdateService : IUpdateService
{
    private HttpClient CreateUpdateClient() => new(new SettingsProxyHandler(SystemProxySettings, ProxyCategory.AppUpdate));

    private const string Owner = "HaiyuGame";
    private const string Repo = "Haiyu";
    private Tuple<GithubResponseModel?, DateTime>? _cacheInfo;

    public SystemProxySettings SystemProxySettings { get; }
    public GithubUpdateService(SystemProxySettings systemProxySettings) => SystemProxySettings = systemProxySettings;

    private async Task<GithubResponseModel?> GetInfoAsync(CancellationToken token = default)
    {
        var resourceUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases";
        try
        {
            using (var client = CreateUpdateClient())
            {
                client.DefaultRequestHeaders.Add(
                    "User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0"
                );
                var response = await client.GetAsync(resourceUrl, token);
                var results = await response.Content.ReadFromJsonAsync(
                    JsonContext.Default.ListGithubResponseModel,
                    cancellationToken: token
                );
                if (results.Count > 0)
                {
                    return results.FirstOrDefault();
                }
                else
                {
                    return null;
                }
            }
        }
        catch (OperationCanceledException cancel)
        {
            throw cancel;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async Task<bool> CheckProgramUpdateAsync(
        string currentVersion,
        CancellationToken token = default
    )
    {
        await RefreshDownloadInfo(token);
        if (currentVersion == null)
        {
            //刷新版本，但不提示更新
            return false;
        }
        if (
            _cacheInfo == null
            || _cacheInfo.Item1 == null
            || _cacheInfo.Item1.Assets == null
            || _cacheInfo.Item1.Assets.Count == 0
        )
        {
            return false;
        }
        var currentV = currentVersion.ParseVerision();
        var serverV = _cacheInfo.Item1?.TagName.ParseVerision();
        if (currentV < serverV)
        {
            return true;
        }
        else
        {
            return false;
        }
    }

    async Task RefreshDownloadInfo(CancellationToken token = default)
    {
        var info = await GetInfoAsync(token);
        this._cacheInfo = new Tuple<GithubResponseModel?, DateTime>(info, DateTime.Now);
    }

    public async Task<string?> DownloadProgramInfoAsync(
        IProgress<double> progress,
        CancellationToken token = default
    )
    {
        try
        {
            if (_cacheInfo == null || DateTime.Now - _cacheInfo.Item2 > TimeSpan.FromMinutes(5))
            {
                await RefreshDownloadInfo(token);
            }

            if (
                _cacheInfo == null
                || _cacheInfo.Item1 == null
                || _cacheInfo.Item1.Assets == null
                || _cacheInfo.Item1.Assets.Count == 0
            )
            {
                return null;
            }
            var asset = _cacheInfo?.Item1?.Assets.FirstOrDefault(x => x.Name?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true);
            if (asset == null || string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl)) return null;
            var url = asset.BrowserDownloadUrl;
            var size = asset.Size;
            var hash = ParallelFileDownloader.ParseHash(asset.Digest);
            using (var client = CreateUpdateClient())
            {
                client.DefaultRequestHeaders.Add(
                    "User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0"
                );
                return await new ParallelFileDownloader(client, progress)
                    .DownloadAsync(url, "Haiyu.exe", size, hash, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async Task<DisplayVersionInfo?> GetLasterProgramInfoAsync(
        CancellationToken token = default
    )
    {
        if (_cacheInfo == null)
        {
            var info = await GetInfoAsync(token);

            if (info == null || info.Assets == null || info.Assets.Count == 0)
            {
                return null;
            }
            var installer = info.Assets.FirstOrDefault(x => x.Name?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true);
            if (installer == null) return null;
            return new DisplayVersionInfo()
            {
                Changelog = info.Body,
                DownloadLink = installer.BrowserDownloadUrl,
                Version = info.TagName.ParseVerision().ToString(),
                HelpLink = "https://github.com/HaiyuGame/Haiyu/releases/",
                Size = installer.Size,
                UpdateAt = info.PublishedAt.ToString("yyyy-MM-dd HH:mm:ss"),
            };
        }
        else
        {
            if (
                (
                    _cacheInfo.Item1 == null
                    || _cacheInfo.Item1.Assets == null
                    || _cacheInfo.Item1.Assets.Count == 0
                )
            )
            {
                return null;
            }
            if (DateTime.Now - _cacheInfo.Item2 > TimeSpan.FromMinutes(5))
            {
                await RefreshDownloadInfo(token);
            }
            var installer = _cacheInfo.Item1.Assets.FirstOrDefault(x => x.Name?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true);
            if (installer == null) return null;
            return new DisplayVersionInfo()
            {
                Changelog = _cacheInfo.Item1.Body,
                DownloadLink = installer.BrowserDownloadUrl,
                Version = _cacheInfo.Item1.TagName.ParseVerision().ToString(),
                HelpLink = "https://github.com/HaiyuGame/Haiyu/releases/",
                Size = installer.Size,
                UpdateAt = _cacheInfo.Item1.PublishedAt.ToString("yyyy-MM-dd HH:mm:ss"),
            };
        }
    }

    public Task StartInstallProgramAsync()
    {
        throw new NotImplementedException();
    }
}
