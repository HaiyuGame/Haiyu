namespace Waves.Core.Models.Handlers;

public class WavesGameHandler : HttpClientHandler
{
    public WavesGameHandler(IWebProxy? webProxy)
    {
        AutomaticDecompression = DecompressionMethods.All;
        this.Proxy = webProxy;
        UseProxy = webProxy is not null;
    }
}
