using Haiyu.Plugin.Common;
using Haiyu.Plugin.Contracts;
using Haiyu.Plugin.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Waves.Settings;

namespace Haiyu.Plugin.Services;

public class MirrorUpdateService : IMirrorUpdateService, IUpdateService
{
    public SystemProxySettings SystemProxySettings { get; }
    public MirrorUpdateService(SystemProxySettings systemProxySettings) => SystemProxySettings = systemProxySettings;

    private HttpClient CreateUpdateClient() => new(new SettingsProxyHandler(SystemProxySettings, ProxyCategory.AppUpdate));

    private string? _key;
    Tuple<MirrorReponseModel?, DateTime> _cacheInfo;

    private async Task<MirrorReponseModel?> GetInfoAsync(CancellationToken token = default)
    {
        var resourceUrl = $"https://mirrorchyan.com/api/resources/Haiyu/latest";
        try
        {
            using (var client = CreateUpdateClient())
            {
                client.DefaultRequestHeaders.Add(
                    "User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0"
                );
                if (_key != null)
                {
                    List<string> param = new List<string>()
                    {
                        $"cdk={Uri.EscapeDataString(_key)}"
                    };
                    resourceUrl += "?" + string.Join("&", param);
                }
                var response = await client.GetAsync(resourceUrl, token);
                var str = await response.Content.ReadAsStringAsync();
                var results = await response.Content.ReadFromJsonAsync(
                    JsonContext.Default.MirrorReponseModel,
                    cancellationToken: token
                );
                return results;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    async Task RefreshDownloadInfo(CancellationToken token = default)
    {
        var info = await GetInfoAsync(token);
        this._cacheInfo = new Tuple<MirrorReponseModel?, DateTime>(info, DateTime.Now);
    }

    public async Task<bool> CheckProgramUpdateAsync(string currentVersion, CancellationToken token = default)
    {
        await RefreshDownloadInfo(token);
        if (currentVersion == null)
        {
            return false;
        }
        if (
            _cacheInfo == null
            || _cacheInfo.Item1 == null
            || _cacheInfo.Item1.Code != 0
            || _cacheInfo.Item1.Data == null
            || string.IsNullOrWhiteSpace(_cacheInfo.Item1.Data.VersionName)
        )
        {
            return false;
        }
        var currentV = currentVersion.ParseVerision();
        var serverV = _cacheInfo.Item1.Data.VersionName.ParseVerision();
        if (currentV < serverV)
        {
            return true;
        }
        else
        {
            return false;
        }
    }

    public async Task<string?> DownloadProgramInfoAsync(IProgress<double> progress, CancellationToken token = default)
    {
        try
        {
            if (_cacheInfo == null || DateTime.Now - _cacheInfo.Item2 > TimeSpan.FromMinutes(5))
            {
                await RefreshDownloadInfo(token);
            }

            if (_cacheInfo == null || _cacheInfo.Item1 == null || _cacheInfo.Item1.Code != 0)
            {
                return null;
            }
            var data = _cacheInfo.Item1.Data;
            if (data == null || string.IsNullOrWhiteSpace(data.Url)) return null;
            var url = data.Url;
            var size = data.Filesize;
            var hash = ParallelFileDownloader.ParseHash(data.Sha256);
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

    public async Task<DisplayVersionInfo?> GetLasterProgramInfoAsync(CancellationToken token = default)
    {
        if (_cacheInfo == null)
        {
            var info = await GetInfoAsync(token);

            if (info?.Data == null || info.Code != 0)
            {
                return null;
            }
            return new DisplayVersionInfo()
            {
                Changelog = info.Data.ReleaseNote,
                DownloadLink = info.Data.Url,
                Version = info.Data.VersionName.ParseVerision().ToString(),
                HelpLink = "https://github.com/HaiyuGame/Haiyu/releases/",
                Size = info.Data.Filesize,
            };
        }
        else
        {
            if (
                (
                    _cacheInfo.Item1 == null
                    || _cacheInfo.Item1.Data == null
                )
            )
            {
                return null;
            }
            if (DateTime.Now - _cacheInfo.Item2 > TimeSpan.FromMinutes(5))
            {
                await RefreshDownloadInfo(token);
            }
            return new DisplayVersionInfo()
            {
                Changelog = _cacheInfo.Item1.Data.ReleaseNote,
                DownloadLink = _cacheInfo.Item1.Data.Url,
                Version = _cacheInfo.Item1.Data.VersionName.ParseVerision().ToString(),
                HelpLink = "https://github.com/HaiyuGame/Haiyu/releases/",
                Size = _cacheInfo.Item1.Data.Filesize,
            };
        }
    }

    public void SetMirrorKey(string? key)
    {
        _key = key;
    }

    public Task StartInstallProgramAsync()
    {
        throw new NotImplementedException();
    }
}
