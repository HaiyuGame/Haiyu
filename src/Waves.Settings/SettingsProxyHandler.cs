using System.Text.Json;
using Waves.Settings.Models;

namespace Waves.Settings;

/// <summary>
/// Resolve the category on each request, so saving settings affects the next request.
/// Pools belonging to earlier configurations remain owned until disposal: changing settings
/// never disposes a transport whose response body may still be downloading.
/// </summary>
public sealed class SettingsProxyHandler : HttpMessageHandler
{
    private readonly SystemProxySettings _settings;
    private readonly ProxyCategory _category;
    private readonly Func<SystemProxyConfig?, HttpMessageHandler> _factory;
    private readonly Dictionary<string, HttpMessageInvoker> _transports = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private bool _disposed;

    public SettingsProxyHandler(SystemProxySettings settings, ProxyCategory category,
        Func<SystemProxyConfig?, HttpMessageHandler>? factory = null)
    {
        _settings = settings;
        _category = category;
        _factory = factory ?? CreateDefaultHandler;
    }

    private static HttpMessageHandler CreateDefaultHandler(SystemProxyConfig? config)
    {
        var proxy = config.GetProxy();
        return new SocketsHttpHandler
        {
            Proxy = proxy,
            UseProxy = proxy is not null,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var config = await _settings.GetProxyConfigAsync(_category, token).ConfigureAwait(false);
        var key = JsonSerializer.Serialize(config, ProxyConfigJsonContext.Default.SystemProxyConfig);
        HttpMessageInvoker transport;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_transports.TryGetValue(key, out transport!))
            {
                transport = new HttpMessageInvoker(_factory(config), disposeHandler: true);
                _transports.Add(key, transport);
            }
        }
        return await transport.SendAsync(request, token).ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_gate)
            {
                if (!_disposed)
                {
                    _disposed = true;
                    foreach (var transport in _transports.Values) transport.Dispose();
                    _transports.Clear();
                }
            }
        }
        base.Dispose(disposing);
    }
}
