namespace Haiyu.KuroClient;

public sealed class KuroHttpHandler : HttpClientHandler
{

    public KuroHttpHandler(IWebProxy? webProxy)
    {
        AutomaticDecompression = DecompressionMethods.All;
        this.Proxy = webProxy;
        UseProxy = webProxy is not null;
    }

    public KuroHttpHandler() : this(null) { }
}
