using System;
using Waves.Settings.Models;

namespace Waves.Core.Helpers;

public readonly record struct ProxyValidationResult(bool IsValid, string? ErrorMessage);

public static class ProxyValidationHelper
{
    public static ProxyValidationResult Validate(bool enabled, SystemProxyConfig? config)
    {
        if (!enabled || config is null || config.Type is ProxyType.Null or ProxyType.System)
            return new ProxyValidationResult(true, null);

        if (config.Type is ProxyType.Sockets5 or ProxyType.Https)
        {
            Socks5ProxyOption? option = config.Type == ProxyType.Sockets5
                ? config.Socks5Proxy
                : config.HttpsProxy;

            if (option is null || string.IsNullOrWhiteSpace(option.Host))
                return new ProxyValidationResult(false, "代理主机应填写域名或 IP 地址，不包含协议和路径");

            string host = option.Host.Trim();
            if (host.StartsWith('[') && host.EndsWith(']') && host.Length >= 2)
                host = host[1..^1];

            if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                return new ProxyValidationResult(false, "代理主机应填写域名或 IP 地址，不包含协议和路径");

            if (option.Port is < 1 or > 65535)
                return new ProxyValidationResult(false, "代理端口必须在 1-65535 之间");

            return new ProxyValidationResult(true, null);
        }

        return new ProxyValidationResult(false, "未知代理类型");
    }

    public static string FormatSummary(bool enabled, SystemProxyConfig? config)
    {
        if (!enabled)
            return "未启用";

        if (config is null || config.Type == ProxyType.Null)
            return "直连（无代理）";

        return config.Type switch
        {
            ProxyType.System => "跟随系统代理",
            ProxyType.Sockets5 => FormatEndpoint("SOCKS5", config.Socks5Proxy),
            ProxyType.Https => FormatEndpoint("HTTPS", config.HttpsProxy),
            _ => "未知代理类型",
        };
    }

    private static string FormatEndpoint(string scheme, Socks5ProxyOption? option)
    {
        if (option is null || string.IsNullOrWhiteSpace(option.Host) || option.Port is < 1 or > 65535)
            return $"{scheme} · 未配置";

        return $"{scheme} · {option.Host.Trim()}:{option.Port}";
    }
}
