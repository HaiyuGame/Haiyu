using Waves.Settings;
using Waves.Settings.Models;

namespace Haiyu.KuroClient;

public sealed partial class KuroClient : IKuroClient, IDisposable
{
    public HttpClient HttpClient { get; private set; }
    public string Ip { get; private set; } = string.Empty;
    public SystemProxySettings SystemProxySettings { get; }

    public KuroClient(SystemProxySettings systemProxySettings)
    {
        SystemProxySettings = systemProxySettings;
        HttpClient = new HttpClient(new SettingsProxyHandler(systemProxySettings, ProxyCategory.Default,
            config => new KuroHttpHandler(config.GetProxy())));
    }

    public void SetSockets5Proxy(string host, int port, string userName, string password)
    {
        SystemProxySettings.SetDefaultProxyConfigAsync(new SystemProxyConfig
        {
            Type = ProxyType.Sockets5,
            Socks5Proxy = new() { Host = host, Port = port, UserName = userName, Password = password },
        }).GetAwaiter().GetResult();
        SystemProxySettings.SetDefaultProxyEnableAsync(true).GetAwaiter().GetResult();
    }

    private Dictionary<string, string> GetDeviceHeader(
        KuroAccount? account = null,
        string? accessToken = null
    )
    {
        var dict = new Dictionary<string, string>()
        {
            { "ip", this.Ip },
            { "Accept", "application/json, text/plain, */*" },
            { "Accept-Encoding", "gzip, deflate" },
            { "Accept-Language", "zh-CN,zh;q=0.9,en-US;q=0.8,en;q=0.7" },
            { "source", "android" },
            { "devCode", account?.DeviceId ?? "" },
            { "version", "3.1.2" },
            { "versionCode", "30102" },
            { "lang", "zh-Hans" },
            { "countryCode", "CN" },
            { "channelId", "8" },
            { "User-Agent", "okhttp/3.11.0" },
            {
                "Cookie",
                "user_token=eyJhbGciOiJIUzI1NiJ9.eyJjcmVhdGVkIjoxNzg0NjQ5OTczOTI1LCJ1c2VySWQiOjE3MzAxNDg0fQ.wm9nBDf92iHarfezDcPYJml3wt3-kEptS1fiurFyBtI; acw_tc=69285024-8dc9-4b1f-b0ae-067472c01ef259f5bb25288cea29f688b42560d2ea06"
            },
        };
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            dict.Add("b-at", accessToken);
        }
        if (account is not null)
        {
            dict.Add("token", account.Token);
        }
        return dict;
    }

    private Dictionary<string, string> GetWebHeader(
        KuroAccount? account = null,
        string? accessToken = null
    )
    {
        const string userAgent =
            "Mozilla/5.0 (Linux; Android 9; 2509FPN0BC Build/PQ3B.190801.07131748; wv) "
            + "AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 "
            + "Chrome/91.0.4472.114 Safari/537.36 Kuro/3.1.2 KuroGameBox/3.1.2";
        var dict = new Dictionary<string, string>()
        {
            { "Accept", "application/json, text/plain, */*" },
            { "Accept-Encoding", "gzip, deflate" },
            { "Accept-Language", "zh-CN,zh;q=0.9,en-US;q=0.8,en;q=0.7" },
            { "User-Agent", userAgent },
            { "did", account?.DeviceId ?? "" },
            { "source", "android" },
            { "devCode", $"{this.Ip}, {userAgent}" },
            { "Origin", "https://web-static.kurobbs.com" },
            { "X-Requested-With", "com.kurogame.kjq" },
        };
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            dict.Add("b-at", accessToken);
        }
        return dict;
    }

    private async Task<HttpRequestMessage> BuildLoginRequest(
        string url,
        Dictionary<string, string> headers,
        MediaTypeHeaderValue mediatype,
        Dictionary<string, string> queryValues,
        CancellationToken token = default
    )
    {
        var request = new HttpRequestMessage();
        request.Method = HttpMethod.Post;
        foreach (var item in headers)
        {
            request.Headers.Add(item.Key, item.Value);
        }
        request.RequestUri = new Uri(url);

        var endcod = new FormUrlEncodedContent(queryValues);
        var query = await endcod.ReadAsStringAsync(token);
        request.Content = new StringContent(query, mediatype);
        return request;
    }

    private async Task<HttpRequestMessage> BuildRequestAsync(
        string url,
        HttpMethod method,
        Dictionary<string, string> headers,
        MediaTypeHeaderValue mediatype,
        Dictionary<string, string> queryValues,
        bool IsNeedToken = false,
        CancellationToken token = default
    )
    {
        var request = new HttpRequestMessage();
        request.Method = method;
        foreach (var item in headers)
        {
            request.Headers.Add(item.Key, item.Value);
        }

        request.RequestUri = new Uri(url);
        var endcod = new FormUrlEncodedContent(queryValues);
        var query = await endcod.ReadAsStringAsync(token);
        request.Content = new StringContent(query, mediatype);
        return request;
    }

    public async Task<SignIn?> GetSignInDataAsync(KuroAccount account, GameRoilDataItem item)
    {
        var queryData = new Dictionary<string, string>()
        {
            { "gameId", item.GameId.ToString() },
            { "serverId", item.ServerId },
            { "roleId", item.RoleId },
            { "userId", item.UserId },
        };
        var header = GetDeviceHeader(account);
        var request = await BuildRequestAsync(
            "https://api.kurobbs.com/encourage/signIn/initSignInV2",
            HttpMethod.Post,
            header,
            new("application/x-www-form-urlencoded"),
            queryData,
            true
        );
        var result = await HttpClient.SendAsync(request);
        var jsonStr = await result.Content.ReadAsStringAsync();
        var sign = JsonSerializer.Deserialize(jsonStr, CommunityContext.Default.SignIn);
        return sign;
    }

    public async Task<SignRecord?> GetSignRecordAsync(KuroAccount account, GameRoilDataItem item)
    {
        var header = GetDeviceHeader(account);
        var queryData = new Dictionary<string, string>()
        {
            { "gameId", item.GameId.ToString() },
            { "serverId", item.ServerId },
            { "roleId", item.RoleId },
            { "userId", item.UserId },
            { "reqMonth", DateTime.Now.Month.ToString("D2") },
        };
        var request = await BuildRequestAsync(
            "https://api.kurobbs.com/encourage/signIn/queryRecordV2",
            HttpMethod.Post,
            header,
            new("application/x-www-form-urlencoded"),
            queryData,
            true
        );
        var result = await HttpClient.SendAsync(request);
        string jsonStr = await result.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize(jsonStr, CommunityContext.Default.SignRecord);
    }

    public async Task<SignInResult?> SignInAsync(
        KuroAccount account,
        GameRoilDataItem item,
        CancellationToken token = default
    )
    {
        var header = GetDeviceHeader(account);
        var queryData = new Dictionary<string, string>()
        {
            { "gameId", item.GameId.ToString() },
            { "serverId", item.ServerId },
            { "roleId", item.RoleId },
            { "userId", item.UserId },
            { "reqMonth", DateTime.Now.Month.ToString("D2") },
        };
        var request = await BuildRequestAsync(
            "https://api.kurobbs.com/encourage/signIn/v2",
            HttpMethod.Post,
            header,
            new("application/x-www-form-urlencoded"),
            queryData,
            true
        );
        var result = await HttpClient.SendAsync(request);
        result.EnsureSuccessStatusCode();
        string jsonStr = await result.Content.ReadAsStringAsync();
        var jsonObj = JsonObject.Parse(jsonStr);
        if (jsonObj["code"]!.GetValue<int>() != 200) { }
        return JsonSerializer.Deserialize(jsonStr, CommunityContext.Default.SignInResult);
    }

    public async Task<AccountMine?> GetWavesMineAsync(
        KuroAccount account,
        long id,
        CancellationToken token = default
    )
    {
        var header = GetDeviceHeader(account);
        var content = new Dictionary<string, string>() { { "otherUserId", id.ToString() } };
        var request = await BuildRequestAsync(
            "https://api.kurobbs.com/user/mineV2",
            HttpMethod.Post,
            header,
            new MediaTypeHeaderValue("application/x-www-form-urlencoded", "utf-8"),
            content,
            true,
            token
        );
        var result = await HttpClient.SendAsync(request);
        var jsonStr = await result.Content.ReadAsStringAsync();
        return (AccountMine?)
            JsonSerializer.Deserialize(jsonStr, typeof(AccountMine), CommunityContext.Default);
    }

    public async Task<bool> IsLoginAsync(KuroAccount account, CancellationToken token = default)
    {
        if (long.TryParse(account.UserId, out var result))
        {
            var mine = await GetWavesMineAsync(account, result, token);
            if (mine != null)
            {
                if (mine.Code == 200)
                    return true;
            }
        }
        return false;
    }

    public async Task<RefreshToken?> UpdateRefreshToken(
        KuroAccount account,
        GameRoilDataItem item,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/aki/roleBox/requestToken";
        var header = new Dictionary<string, string>()
        {
            { "Accept", "application/json, text/plain, */*" },
            { "Accept-Encoding", "gzip, deflate" },
            { "Accept-Language", "zh-CN,zh;q=0.9,en-US;q=0.8,en;q=0.7" },
            {
                "devCode",
                "Mozilla/5.0 (Linux; Android 12; 23117RK66C Build/V417IR; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/101.0.4951.61 Safari/537.36 Kuro/3.1.2 KuroGameBox/3.1.2"
            },
            { "did", account.DeviceId },
            { "source", "android" },
            { "token", account.Token },
            { "Connection", "keep-alive" },
        };
        var request = await BuildRequestAsync(
            url,
            HttpMethod.Post,
            header,
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            new Dictionary<string, string>()
            {
                { "roleId", item.RoleId.ToString() },
                { "serverId", item.ServerId },
                { "userId", item.UserId.ToString() },
            },
            true,
            token
        );
        var result = await HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);

        var resultCode = JsonSerializer.Deserialize(
            jsonStr,
            CommunityContext.Default.GamerBassString
        );
        if (resultCode == null || resultCode.Data == null)
        {
            return null;
        }

        var bassData = JsonSerializer.Deserialize(
            resultCode.Data,
            AccessTokenContext.Default.RefreshToken
        );
        return bassData;
    }

    public async Task<ScanScreenModel?> PostQrValueAsync(
        KuroAccount account,
        string qrText,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/user/auth/roleInfos";
        var request = await BuildRequestAsync(
            url,
            HttpMethod.Post,
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            new Dictionary<string, string>() { { "qrCode", qrText } },
            true
        );
        var result = await HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return JsonSerializer.Deserialize<ScanScreenModel>(
            jsonStr,
            QRContext.Default.ScanScreenModel
        );
    }

    public async Task<QRLoginResult?> QRLoginAsync(
        KuroAccount account,
        string qrText,
        string verifyCode,
        string id,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/user/auth/scanLogin";
        var request = await BuildRequestAsync(
            url,
            HttpMethod.Post,
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            new Dictionary<string, string>()
            {
                { "autoLogin", "true" },
                { "qrCode", qrText },
                { "id", id },
                { "verifyCode", verifyCode },
            },
            true
        );
        var result = await HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return JsonSerializer.Deserialize<QRLoginResult>(jsonStr, QRContext.Default.QRLoginResult);
    }

    public async Task<SMSModel?> GetQrCodeAsync(
        KuroAccount account,
        string qrCode,
        CancellationToken token = default
    )
    {
        var query = new Dictionary<string, string>() { { "geeTestData", "" } };
        var request = await BuildLoginRequest(
            "https://api.kurobbs.com/user/sms/scanSms",
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            query
        );
        var result = await this.HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return (SMSModel?)JsonSerializer.Deserialize(jsonStr, QRContext.Default.SMSModel);
    }

    public async Task<DeviceInfo?> GetDeviceInfosAsync(
        KuroAccount account,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/user/auth/device/list";
        var request = await BuildLoginRequest(
            url,
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            []
        );
        var result = await this.HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return (DeviceInfo?)JsonSerializer.Deserialize(jsonStr, QRContext.Default.DeviceInfo);
    }

    public async Task<SendGameVerifyCode?> SendVerifyGameCode(
        KuroAccount account,
        string gameId,
        string serverId,
        string roleId,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/user/role/sendVerifyCode";
        var request = await BuildLoginRequest(
            url,
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            new Dictionary<string, string>()
            {
                { "gameId", gameId },
                { "roleId", roleId },
                { "serverId", serverId },
            }
        );
        var result = await this.HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return JsonSerializer.Deserialize(jsonStr, BindGameContext.Default.SendGameVerifyCode);
    }

    public async Task<AddUserGameServer?> GetBindServerAsync(
        KuroAccount account,
        int gameId,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/config/findGameServerList";
        var request = await BuildLoginRequest(
            url,
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            new Dictionary<string, string>() { { "gameId", gameId.ToString() } }
        );
        var result = await this.HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return JsonSerializer.Deserialize(jsonStr, BindGameContext.Default.AddUserGameServer);
    }

    public async Task<BindGameVerifyCode?> BindGamer(
        KuroAccount account,
        string gameId,
        string serverId,
        string roleId,
        string verifyCode,
        CancellationToken token = default
    )
    {
        var url = "https://api.kurobbs.com/user/role/bindUserRole";
        var request = await BuildLoginRequest(
            url,
            GetDeviceHeader(account),
            new MediaTypeHeaderValue("application/x-www-form-urlencoded"),
            new Dictionary<string, string>()
            {
                { "gameId", gameId },
                { "roleId", roleId },
                { "verifyCode", verifyCode },
                { "serverId", serverId },
            }
        );
        var result = await this.HttpClient.SendAsync(request, token);
        var jsonStr = await result.Content.ReadAsStringAsync(token);
        return JsonSerializer.Deserialize(jsonStr, BindGameContext.Default.BindGameVerifyCode);
    }

    public async Task InitAsync()
    {
        Ip = await HttpClient.GetStringAsync("https://event.kurobbs.com/event/ip");
    }

    public void Dispose() => HttpClient.Dispose();
}
