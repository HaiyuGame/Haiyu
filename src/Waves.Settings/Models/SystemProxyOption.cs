using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Waves.Settings.Models;

public class SystemProxyConfig
{
    public ProxyType Type { get; set; }
    public Socks5ProxyOption? Socks5Proxy { get; set; }
    public HttpsProxyOption? HttpsProxy { get; set; }
}

public class Socks5ProxyOption
{
    public string Host { get; set; } = "";

    // Accept ports written as strings by earlier versions.
    [JsonConverter(typeof(ProxyPortJsonConverter))]
    public int Port { get; set; }
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
}

public static class SystemProxyExtensions
{
    public static IWebProxy? GetProxy(this SystemProxyConfig? config) =>
        config?.Type switch
        {
            null or ProxyType.Null => null,
            ProxyType.System => HttpClient.DefaultProxy,
            ProxyType.Sockets5 => CreateProxy("socks5", config.Socks5Proxy),
            ProxyType.Https => CreateProxy("https", config.HttpsProxy),
            _ => throw new ArgumentOutOfRangeException(nameof(config), "未知代理类型。"),
        };

    private static WebProxy CreateProxy(string scheme, Socks5ProxyOption? option)
    {
        if (
            option is null
            || string.IsNullOrWhiteSpace(option.Host)
            || option.Port is < 1 or > 65535
        )
            throw new ArgumentException("代理主机和端口配置无效。");
        var host = option.Host.Trim();
        if (host.StartsWith('[') && host.EndsWith(']'))
            host = host[1..^1];
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
            throw new ArgumentException("代理主机应填写域名或 IP 地址，不包含协议和路径。");
        var proxy = new WebProxy(new UriBuilder(scheme, host, option.Port).Uri)
        {
            BypassProxyOnLocal = false,
        };
        if (!string.IsNullOrEmpty(option.UserName) || !string.IsNullOrEmpty(option.Password))
            proxy.Credentials = new NetworkCredential(option.UserName, option.Password);
        return proxy;
    }
}

public class HttpsProxyOption : Socks5ProxyOption { }

[JsonSerializable(typeof(HttpsProxyOption))]
[JsonSerializable(typeof(Socks5ProxyOption))]
[JsonSerializable(typeof(SystemProxyConfig))]
public partial class ProxyConfigJsonContext : JsonSerializerContext { }

public sealed class ProxyPortJsonConverter : JsonConverter<int>
{
    public override int Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number))
            return number;
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString();
            if (string.IsNullOrWhiteSpace(value))
                return 0;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                return number;
        }
        throw new JsonException("代理端口应为整数。");
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);
}
