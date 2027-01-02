using Waves.Core.Helpers;
using Waves.Settings.Models;

namespace Project.Test;

[TestClass]
public sealed class ProxyValidationHelperTests
{
    [TestMethod]
    public void Validate_DisabledNullOrSystem_ReturnsValid()
    {
        Assert.IsTrue(ProxyValidationHelper.Validate(false, new SystemProxyConfig { Type = ProxyType.Sockets5 }).IsValid);
        Assert.IsTrue(ProxyValidationHelper.Validate(true, null).IsValid);
        Assert.IsTrue(ProxyValidationHelper.Validate(true, new SystemProxyConfig { Type = ProxyType.Null }).IsValid);
        Assert.IsTrue(ProxyValidationHelper.Validate(true, new SystemProxyConfig { Type = ProxyType.System }).IsValid);
    }

    [TestMethod]
    public void Validate_ValidEndpointsIncludingIpv6_ReturnsValid()
    {
        var socks = new SystemProxyConfig
        {
            Type = ProxyType.Sockets5,
            Socks5Proxy = new Socks5ProxyOption { Host = "127.0.0.1", Port = 10808 },
        };
        var https = new SystemProxyConfig
        {
            Type = ProxyType.Https,
            HttpsProxy = new HttpsProxyOption { Host = "[::1]", Port = 7890 },
        };

        Assert.IsTrue(ProxyValidationHelper.Validate(true, socks).IsValid);
        Assert.IsTrue(ProxyValidationHelper.Validate(true, https).IsValid);
    }

    [TestMethod]
    public void Validate_InvalidHostOrPort_ReturnsError()
    {
        var withScheme = new SystemProxyConfig
        {
            Type = ProxyType.Https,
            HttpsProxy = new HttpsProxyOption { Host = "http://127.0.0.1/path", Port = 7890 },
        };
        var portZero = new SystemProxyConfig
        {
            Type = ProxyType.Sockets5,
            Socks5Proxy = new Socks5ProxyOption { Host = "127.0.0.1", Port = 0 },
        };
        var portTooHigh = new SystemProxyConfig
        {
            Type = ProxyType.Sockets5,
            Socks5Proxy = new Socks5ProxyOption { Host = "127.0.0.1", Port = 65536 },
        };

        Assert.IsFalse(ProxyValidationHelper.Validate(true, withScheme).IsValid);
        Assert.IsFalse(ProxyValidationHelper.Validate(true, portZero).IsValid);
        Assert.IsFalse(ProxyValidationHelper.Validate(true, portTooHigh).IsValid);
    }

    [TestMethod]
    public void FormatSummary_FormatsAllStates()
    {
        Assert.AreEqual("未启用", ProxyValidationHelper.FormatSummary(false, null));
        Assert.AreEqual("直连（无代理）", ProxyValidationHelper.FormatSummary(true, new SystemProxyConfig { Type = ProxyType.Null }));
        Assert.AreEqual("跟随系统代理", ProxyValidationHelper.FormatSummary(true, new SystemProxyConfig { Type = ProxyType.System }));
        Assert.AreEqual(
            "SOCKS5 · 127.0.0.1:10808",
            ProxyValidationHelper.FormatSummary(true, new SystemProxyConfig
            {
                Type = ProxyType.Sockets5,
                Socks5Proxy = new Socks5ProxyOption { Host = "127.0.0.1", Port = 10808 },
            })
        );
        Assert.AreEqual(
            "HTTPS · 未配置",
            ProxyValidationHelper.FormatSummary(true, new SystemProxyConfig
            {
                Type = ProxyType.Https,
                HttpsProxy = new HttpsProxyOption { Host = "", Port = 0 },
            })
        );
    }
}
