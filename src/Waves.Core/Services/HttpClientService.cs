using Waves.Settings.Models;

namespace Waves.Core.Services;

public sealed class HttpClientService : IHttpClientService, IDisposable
{
    private readonly object _clientLock = new();
    private readonly SystemProxySettings? _settings;
    private bool _disposed;
    public HttpClientService(SystemProxySettings? settings = null) => _settings = settings;
    public HttpClient HttpClient { get; private set; } = null!;
    public HttpClient GameDownloadClient { get; private set; } = null!;

    public void BuildClient(SystemProxyConfig? config = null)
    {
        lock (_clientLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // The routing handlers read current settings per request; keep stable client identities.
            if (HttpClient is not null && GameDownloadClient is not null) return;
            var regular = _settings is null
                ? (HttpMessageHandler)new WavesGameHandler(config.GetProxy())
                : new SettingsProxyHandler(_settings, ProxyCategory.GameDownload,
                    current => new WavesGameHandler(current.GetProxy()));
            var download = _settings is null
                ? (HttpMessageHandler)new GameDownloadSocketHandler(config.GetProxy())
                : new SettingsProxyHandler(_settings, ProxyCategory.GameDownload,
                    current => new GameDownloadSocketHandler(current.GetProxy()));
            HttpClient = new HttpClient(regular);
            GameDownloadClient = new HttpClient(download) { Timeout = Timeout.InfiniteTimeSpan };
            GameDownloadClient.DefaultRequestHeaders.ConnectionClose = false;
            GameDownloadClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "identity");
        }
    }

    public HttpClient CreateHttpClient(SystemProxyConfig? config) => new(new WavesGameHandler(config.GetProxy()));

    public void Dispose()
    {
        lock (_clientLock)
        {
            if (_disposed) return;
            _disposed = true;
            HttpClient?.Dispose();
            GameDownloadClient?.Dispose();
        }
    }
}
