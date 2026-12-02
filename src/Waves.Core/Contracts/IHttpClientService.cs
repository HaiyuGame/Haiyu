using Waves.Core.Models.Options;
using Waves.Settings.Models;

namespace Waves.Core.Contracts;

public interface IHttpClientService
{
    public HttpClient HttpClient { get; }

    public HttpClient GameDownloadClient { get; }

    public void BuildClient(SystemProxyConfig? config=null);

    public HttpClient CreateHttpClient(SystemProxyConfig? config);
}
