using System.Text;
using System.Net.Sockets;
using System.Net.WebSockets;
using ChromeCDPSharp.Common;
using ChromeCDPSharp.Models;
using ChromeCDPSharp.Serialization;
using Haiyu.Common.Contracts;
using Waves.Core.Common;
using Waves.Core.Helpers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Security.Credentials.UI;
using ZXing.Aztec.Internal;

namespace Haiyu.ViewModel.ToolkitsViewModel;

public partial class AutoKuroTokenViewModel : ViewModelBase
{
    private const string RoleListApi = "https://api.kurobbs.com/aki/widget/getData";

    private readonly AdbClient _adbClient = new();
    private readonly List<IDisposable> _networkSubscriptions = [];
    private readonly HashSet<string> _trackedRequestIds = [];
    private readonly Lock _trackedRequestGate = new();
    private readonly Queue<string> _logLines = [];

    private CDPClient? _cdpClient;
    private string? _webSocketDebuggerUrl;
    private string? _lastReadableResponseRequestId;
    private readonly Dictionary<string, (string? Did, string? Token)> _requestCredentials = [];

    public AutoKuroTokenViewModel(
        WindowSession windowSession,
        IWindowManager windowManager,
        IKuroClient kuroClient,
        IKuroAccountService kuroAccountService
    )
    {
        WindowSession = windowSession;
        WindowManager = windowManager;
        KuroClient = kuroClient;
        KuroAccountService = kuroAccountService;
    }

    public WindowSession WindowSession { get; }
    public IWindowManager WindowManager { get; }
    public IKuroClient KuroClient { get; }
    public IKuroAccountService KuroAccountService { get; }

    [ObservableProperty]
    public partial string AdbPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int Port { get; set; } = 9222;

    [ObservableProperty]
    public partial ObservableCollection<AdbDeviceInfo> Devices { get; private set; } = [];

    [ObservableProperty]
    public partial AdbDeviceInfo? SelectDevice { get; set; }

    [ObservableProperty]
    public partial WebSocketState WebSocketState { get; set; }

    [ObservableProperty]
    public partial CdpConnectionState CdpState { get; set; }

    [ObservableProperty]
    public partial string LogText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Did { get; set; }

    [ObservableProperty]
    public partial string Token { get; set; }

    [ObservableProperty]
    public partial string PlayerId { get; set; }

    [RelayCommand]
    public async Task SelectAdbPathAsync()
    {
        var openFile = await WindowSession.Context.PickersService.GetFileOpenPicker((string[])[".exe"]);
        if (
            openFile is null
            || !openFile.Path.Contains("adb.exe", StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        AdbPath = openFile.Path;
        _adbClient.InitAdbServer(AdbPath);
    }

    [RelayCommand]
    public void AutoDetectAdb()
    {
        string? found = AdbPathDiscoveryHelper.FindFirstExistingAdb();
        if (found is null)
        {
            AppendLog("未在常见路径及 PATH 中检测到 adb.exe，请手动浏览选择。");
            return;
        }

        AdbPath = found;
        _adbClient.InitAdbServer(found);
        AppendLog($"已自动定位 ADB: {found}");
    }

    [RelayCommand]
    public void ClearLog()
    {
        _logLines.Clear();
        LogText = string.Empty;
    }

    [RelayCommand]
    public async Task RefreshDeviceAsync()
    {
        try
        {
            Devices = (await _adbClient.GetDevicesAsync(CTS.Token)).ToObservableCollection();
            AppendLog($"已刷新设备列表，发现 {Devices.Count} 台设备。");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog($"刷新设备失败: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task AutoConnectAsync()
    {
        if (SelectDevice is null)
        {
            AppendLog(LanguageService.GetStringByText("请先选择一个安卓设备。"));
            return;
        }

        try
        {
            var sockets = await _adbClient.GetWebViewSocketsAsync(SelectDevice.Serial);
            if (sockets.Count == 0)
            {
                AppendLog(LanguageService.GetStringByText("未找到 WebView 调试 Socket。"));
                return;
            }

            (WebViewSocketInfo Socket, DevToolsTargetInfo Target)? selectedTarget = null;
            foreach (var socket in sockets)
            {
                IReadOnlyList<DevToolsTargetInfo> targets;
                try
                {
                    targets = await _adbClient.GetDevToolsTargetsAsync(
                        SelectDevice.Serial,
                        socket.SocketName,
                        Port,
                        CTS.Token
                    );
                }
                catch (Exception ex)
                {
                    AppendLog(
                        LanguageService.FormatByText(
                            LanguageService.GetStringByText("跳过 Socket {0}: {1}"),
                            socket.SocketName,
                            ex.Message
                        )
                    );
                    continue;
                }

                foreach (var target in targets.Where(static target => target.IsPageLike))
                {
                    AppendLog(
                        LanguageService.FormatByText(
                            LanguageService.GetStringByText("发现页面: [{0}] {1} {2}"),
                            socket.SocketName,
                            target.Title,
                            target.Url
                        )
                    );
                }

                var candidate = targets
                    .Where(static target => target.IsPageLike)
                    .Where(static target =>
                        !string.Equals(target.Url, "about:blank", StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(target => (Socket: socket, Target: target))
                    .FirstOrDefault();
                if (selectedTarget is null && candidate.Target is not null)
                {
                    selectedTarget = candidate;
                }
            }

            if (selectedTarget is null)
            {
                AppendLog(LanguageService.GetStringByText("未找到可监控的非空白 WebView 页面。"));
                return;
            }

            AppendLog(
                LanguageService.FormatByText(
                    LanguageService.GetStringByText("选中页面: {0} {1}"),
                    selectedTarget.Value.Target.Title,
                    selectedTarget.Value.Target.Url
                )
            );
            _webSocketDebuggerUrl = selectedTarget.Value.Target.WebSocketDebuggerUrl;
            await ConnectCdpClientAsync(_webSocketDebuggerUrl);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog($"自动连接失败: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task ManualReconnectAsync()
    {
        try
        {
            if (_cdpClient is null)
            {
                if (string.IsNullOrWhiteSpace(_webSocketDebuggerUrl))
                {
                    AppendLog(LanguageService.GetStringByText("请先连接一次 CDP。"));
                    return;
                }

                await ConnectCdpClientAsync(_webSocketDebuggerUrl);
                return;
            }

            AppendLog(LanguageService.GetStringByText("正在重连 CDP..."));
            await _cdpClient.ReconnectAsync(CTS.Token);
            ResetTrackedRequests();
            AppendLog(LanguageService.GetStringByText("CDP 已重连。"));
            await StartTrafficMonitorAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog($"手动重连失败: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task StartTrafficMonitorAsync()
    {
        try
        {
            if (!IsCdpConnected())
            {
                AppendLog(LanguageService.GetStringByText("CDP 未连接，请先连接或手动重连。"));
                return;
            }

            ClearNetworkSubscriptions();
            ResetTrackedRequests();

            _networkSubscriptions.Add(
                _cdpClient!.Subscribe<RequestWillBeSentEvent>(
                    "Network.requestWillBeSent",
                    CdpJsonContext.Default.RequestWillBeSentEvent,
                    e =>
                    {
                        if (IsTargetUrl(e.Request.Url))
                        {
                            TryGetHeader(e.Request.Headers, "did", out var did);
                            TryGetHeader(e.Request.Headers, "token", out var token);
                            lock (_trackedRequestGate)
                            {
                                // 按请求关联响应中的账号 ID，避免并发请求把三元组拼成不同账号。
                                if (_requestCredentials.Count >= 256)
                                    _requestCredentials.Remove(_requestCredentials.Keys.First());
                                _requestCredentials[e.RequestId] = (did?.ToString(), token?.ToString());
                            }
                            AppendLog(
                                LanguageService.FormatByText(
                                    LanguageService.GetStringByText("捕获请求: {0} {1}"),
                                    e.Request.Method,
                                    e.Request.Url
                                )
                            );
                        }

                        return ValueTask.CompletedTask;
                    }
                )
            );
            _networkSubscriptions.Add(
                _cdpClient.Subscribe<ResponseReceivedEvent>(
                    "Network.responseReceived",
                    CdpJsonContext.Default.ResponseReceivedEvent,
                    e =>
                    {
                        if (IsTargetUrl(e.Response.Url))
                        {
                            lock (_trackedRequestGate)
                            {
                                _trackedRequestIds.Add(e.RequestId);
                            }

                            AppendLog(
                                LanguageService.FormatByText(
                                    LanguageService.GetStringByText("响应头已到达: {0} {1}"),
                                    e.Response.Status,
                                    e.Response.Url
                                )
                            );
                        }

                        return ValueTask.CompletedTask;
                    }
                )
            );
            _networkSubscriptions.Add(
                _cdpClient.Subscribe<LoadingFinishedEvent>(
                    "Network.loadingFinished",
                    CdpJsonContext.Default.LoadingFinishedEvent,
                    async e =>
                    {
                        if (RemoveTrackedRequest(e.RequestId, out var credentials))
                        {
                            _lastReadableResponseRequestId = e.RequestId;
                            try
                            {
                                var result = await _cdpClient!.SendCommandAsync(
                                    "Network.getResponseBody",
                                    new GetResponseBodyParams(e.RequestId),
                                    CdpJsonContext.Default.GetResponseBodyParams,
                                    CdpJsonContext.Default.CdpCommandResponseGetResponseBodyResult,
                                    CTS.Token
                                );
                                var body = result.Base64Encoded
                                    ? Encoding.UTF8.GetString(Convert.FromBase64String(result.Body))
                                    : result.Body;
                                var jsonO = JsonObject.Parse(body);
                                var playerId = jsonO?["data"]?["userId"];
                                this.WindowSession.Context.GetWindow()
                                    .DispatcherQueue.TryEnqueue(() =>
                                    {
                                        this.Did = credentials.Did;
                                        this.Token = credentials.Token;
                                        this.PlayerId = playerId?.ToString();
                                    });
                                AppendLog(
                                    LanguageService.FormatByText(
                                        LanguageService.GetStringByText("已读取目标响应 Body: {0}"),
                                        e.RequestId
                                    )
                                );
                            }
                            catch (Exception ex)
                            {
                                AppendLog(
                                    LanguageService.FormatByText(
                                        LanguageService.GetStringByText("读取响应 Body 失败: {0}"),
                                        ex.Message
                                    )
                                );
                            }
                        }
                    }
                )
            );
            _networkSubscriptions.Add(
                _cdpClient.Subscribe<LoadingFailedEvent>(
                    "Network.loadingFailed",
                    CdpJsonContext.Default.LoadingFailedEvent,
                    e =>
                    {
                        if (RemoveTrackedRequest(e.RequestId, out _))
                        {
                            AppendLog(
                                LanguageService.FormatByText(
                                    LanguageService.GetStringByText("响应失败，无法读取 Body: {0}"),
                                    e.ErrorText
                                )
                            );
                        }

                        return ValueTask.CompletedTask;
                    }
                )
            );

            await _cdpClient.SendCommandAsync(
                "Network.enable",
                new NetworkEnableParams(
                    MaxTotalBufferSize: 100 * 1024 * 1024,
                    MaxResourceBufferSize: 10 * 1024 * 1024,
                    MaxPostDataSize: 1024 * 1024
                ),
                CdpJsonContext.Default.NetworkEnableParams,
                CdpJsonContext.Default.CdpCommandResponseEmptyResult,
                CTS.Token
            );

            AppendLog(LanguageService.GetStringByText("已开始监控 Network 流量。"));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog($"启动流量监控失败: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task ReadResponseBodyAsync()
    {
        if (!IsCdpConnected())
        {
            AppendLog(LanguageService.GetStringByText("CDP 未连接，请先连接或手动重连。"));
            return;
        }

        if (string.IsNullOrWhiteSpace(_lastReadableResponseRequestId))
        {
            AppendLog(
                LanguageService.GetString("KuroToken_WaitForResponse")
            );
            return;
        }

        var result = await _cdpClient!.SendCommandAsync(
            "Network.getResponseBody",
            new GetResponseBodyParams(_lastReadableResponseRequestId),
            CdpJsonContext.Default.GetResponseBodyParams,
            CdpJsonContext.Default.CdpCommandResponseGetResponseBodyResult,
            CTS.Token
        );

        var body = result.Base64Encoded ? $"[Base64]{result.Body}" : result.Body;
        AppendLog($"Body({body.Length}): {body}");
    }

    private async Task ConnectCdpClientAsync(string webSocketDebuggerUrl)
    {
        ClearNetworkSubscriptions();
        if (_cdpClient is not null)
        {
            _cdpClient.ConnectionStateChanged -= OnCdpClientConnectionStateChanged;
            _cdpClient.EventHandlerException -= OnCdpClientEventHandlerException;
            await _cdpClient.DisposeAsync();
        }

        ResetTrackedRequests();
        _cdpClient = new CDPClient(webSocketDebuggerUrl);
        _cdpClient.ConnectionStateChanged += OnCdpClientConnectionStateChanged;
        _cdpClient.EventHandlerException += OnCdpClientEventHandlerException;
        await _cdpClient.ConnectAsync(CTS.Token);
        AppendLog(
            LanguageService.FormatByText(
                LanguageService.GetStringByText("CDP 已连接: {0}"),
                webSocketDebuggerUrl
            )
        );
        await StartTrafficMonitorAsync();
    }

    private void OnCdpClientConnectionStateChanged(
        object? sender,
        CdpConnectionStateChangedEventArgs e
    )
    {
        this.WindowSession.Context.GetWindow()
            .DispatcherQueue.TryEnqueue(() =>
            {
                WebSocketState = e.WebSocketState;
                CdpState = e.CurrentState;
            });
    }

    private void OnCdpClientEventHandlerException(object? sender, Exception e)
    {
        AppendLog(
            LanguageService.FormatByText(
                LanguageService.GetStringByText("CDP 事件处理异常: {0}"),
                e.Message
            )
        );
    }

    private static bool IsTargetUrl(string url)
    {
        return url.Contains(RoleListApi, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsCdpConnected()
    {
        return _cdpClient is not null && _cdpClient.ConnectionState == CdpConnectionState.Connected;
    }

    private void ResetTrackedRequests()
    {
        lock (_trackedRequestGate)
        {
            _trackedRequestIds.Clear();
            _requestCredentials.Clear();
        }

        _lastReadableResponseRequestId = null;
    }

    private bool RemoveTrackedRequest(string requestId, out (string? Did, string? Token) credentials)
    {
        lock (_trackedRequestGate)
        {
            var tracked = _trackedRequestIds.Remove(requestId);
            return _requestCredentials.Remove(requestId, out credentials) && tracked;
        }
    }

    private static bool TryGetHeader(
        IReadOnlyDictionary<string, object?> headers,
        string name,
        out object? value
    )
    {
        foreach (var header in headers)
        {
            if (string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                value = header.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    private void AppendLog(string message)
    {
        this.WindowSession.Context.GetWindow()
            .DispatcherQueue.TryEnqueue(() =>
            {
                _logLines.Enqueue($"{DateTime.Now:HH:mm:ss} {message}");
                while (_logLines.Count > 200)
                {
                    _logLines.Dequeue();
                }

                LogText = string.Join(Environment.NewLine, _logLines.Reverse());
            });
    }

    private void ClearNetworkSubscriptions()
    {
        foreach (var subscription in _networkSubscriptions)
        {
            subscription.Dispose();
        }

        _networkSubscriptions.Clear();
    }

    [RelayCommand]
    async Task CopySession()
    {
        var tipShow = WindowSession.Context.TipShow;
        if (
            string.IsNullOrWhiteSpace(this.Did)
            && string.IsNullOrWhiteSpace(this.Token)
            && string.IsNullOrWhiteSpace(this.PlayerId)
        )
        {
            await tipShow.ShowMessageAsync("尚未捕获到可复制的账号信息", Symbol.Important);
            return;
        }

        var package = new DataPackage();
        package.SetText(
            $"""
            Did:{this.Did}
            Token:{this.Token}
            PlayerId:{this.PlayerId}
            """
        );
        Clipboard.SetContent(package);
        await tipShow.ShowMessageAsync("已复制账号凭据", Symbol.Accept);
    }

    [RelayCommand]
    async Task AddSessionAsAccount()
    {
        var tipShow = WindowSession.Context.TipShow;
        // 捕获仍在持续更新界面；校验与入库必须始终使用点击时的同一组凭据。
        var did = Did;
        var token = Token;
        var playerId = PlayerId;
        var cancellationToken = LifetimeToken;
        if (
            string.IsNullOrWhiteSpace(did)
            || string.IsNullOrWhiteSpace(token)
            || string.IsNullOrWhiteSpace(playerId)
        )
        {
            await tipShow.ShowMessageAsync(
                LanguageService.GetStringByText("尚未捕获到完整的账号信息"),
                Symbol.Clear
            );
            return;
        }

        if (!long.TryParse(playerId, out var tokenId))
        {
            await tipShow.ShowMessageAsync(
                LanguageService.GetStringByText("TokenId格式错误！"),
                Symbol.Clear
            );
            return;
        }

        var account = KuroAccount.Create(playerId, token, did);
        var (code, mine, message) = await TryInvokeAsync(() =>
            KuroClient.GetWavesMineAsync(account, tokenId, cancellationToken)
        );
        if (!IsAlive || cancellationToken.IsCancellationRequested)
            return;
        if (code != 0 || mine is null)
        {
            await tipShow.ShowMessageAsync(
                message ?? LanguageService.GetStringByText("检查一下你的网络"),
                Symbol.Clear
            );
            return;
        }

        if (!mine.Success || mine.Data?.Mine is null)
        {
            await tipShow.ShowMessageAsync(
                mine.Msg ?? LanguageService.GetStringByText("操作失败"),
                Symbol.Clear
            );
            return;
        }

        var localAccount = new LocalAccount() { Token = token, TokenId = playerId, TokenDid = did };
        if (!await KuroAccountService.SaveUserAsync(localAccount))
        {
            await tipShow.ShowMessageAsync(
                LanguageService.GetStringByText("操作失败"),
                Symbol.Clear
            );
            return;
        }
        if (!IsAlive || cancellationToken.IsCancellationRequested)
            return;
        KuroAccountService.SetCurrentUser(localAccount);
        WeakReferenceMessenger.Default.Send(new SelectUserMessanger(true));
        var addedTip = LanguageService.FormatByText(
            LanguageService.GetStringByText("账号{0}添加成功"),
            mine.Data.Mine.UserName
        );
        await tipShow.ShowMessageAsync(addedTip, Symbol.Accept);
        AppendLog(addedTip);
    }

    protected override void OnDisposing()
    {
        ClearNetworkSubscriptions();
        if (_cdpClient is not null)
        {
            _cdpClient.ConnectionStateChanged -= OnCdpClientConnectionStateChanged;
            _cdpClient.EventHandlerException -= OnCdpClientEventHandlerException;
            _cdpClient.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _cdpClient = null;
        }

        _adbClient.Dispose();
        base.OnDisposing();
    }
}
