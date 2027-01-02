using Haiyu.Common.Contracts;
using Waves.Api.Models.QRLogin;

namespace Haiyu.ViewModel;

public class DeviceInfoDisplayHeader
{
    public string? DisplayName { get; set; }
    public string? Tag { get; set; }

    public DeviceInfoDisplayHeader(string? displayName, string? tag)
    {
        DisplayName = displayName;
        Tag = tag;
    }
}

public class GamerId
{
    public string DisplayName { get; set; }

    public int Id { get; set; }

    public static ObservableCollection<GamerId> Gamers() =>
        new ObservableCollection<GamerId>()
        {
            new() { DisplayName = LanguageService.GetString("WutheringName")!, Id = 3 },
            new() { DisplayName = LanguageService.GetString("PunishName")!, Id = 2 },
        };
}

public partial class DeviceInfoViewModel : WindowViewModelBase, IDisposable
{
    private bool disposedValue;

    public DeviceInfoViewModel(
        WindowSession winSession,
        IKuroClient wavesClient,
        IKuroAccountService accountService
    )
    {
        WinSession = winSession;
        WavesClient = wavesClient;
        AccountService = accountService;
    }

    [ObservableProperty]
    public partial ObservableCollection<DeviceInfoDisplayHeader> Displays { get; set; } =
        new()
        {
            new DeviceInfoDisplayHeader(
                LanguageService.GetString("ViewModel_PCAuthorization"),
                "PC"
            ),
            new DeviceInfoDisplayHeader(
                LanguageService.GetString("ViewModel_AccountAuthorization"),
                "User"
            ),
        };

    [ObservableProperty]
    public partial ObservableCollection<GamerId> Gamers { get; set; } = GamerId.Gamers();

    [ObservableProperty]
    public partial GamerId SelectGamer { get; set; }

    [ObservableProperty]
    public partial DeviceInfoDisplayHeader SelectHeader { get; set; }

    [ObservableProperty]
    public partial Visibility DeviceInfosVisibility { get; set; }

    [ObservableProperty]
    public partial Visibility GamerRoleVisibility { get; set; }
    public WindowSession WinSession { get; }
    public IKuroClient WavesClient { get; }
    public IKuroAccountService AccountService { get; }

    [ObservableProperty]
    public partial string VerifyCode { get; set; }

    [ObservableProperty]
    public partial string BindRoleId { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DeviceDatum> Devices { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<AddUserDatum> UserServers { get; set; }

    [ObservableProperty]
    public partial bool? BindCheck { get; set; }

    [ObservableProperty]
    public partial AddUserDatum SelectUserServer { get; set; }

    [ObservableProperty]
    public partial string TipMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string DeviceStatusText { get; set; } = string.Empty;

    [RelayCommand]
    async Task Loaded()
    {
        SelectHeader = Displays[0];
        await RefreshAsync();
    }

    [RelayCommand]
    async Task RefreshAsync()
    {
        if (IsLoading)
            return;

        var account = AccountService.CurrentAccount;
        if (account is null)
        {
            DeviceStatusText = "当前未登录账号";
            return;
        }

        IsLoading = true;
        try
        {
            var devices = await WavesClient.GetDeviceInfosAsync(account, this.CTS.Token);
            if (devices?.Data != null)
            {
                this.Devices = devices.Data.Where(x => x != null).ToObservableCollection();
                DeviceStatusText = $"共 {this.Devices.Count} 台已授权设备";
            }
            else
            {
                DeviceStatusText = "未获取到设备列表";
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DeviceStatusText = $"刷新失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectHeaderChanged(DeviceInfoDisplayHeader value)
    {
        if (value == null)
            return;
        if (value.Tag == "PC")
        {
            DeviceInfosVisibility = Visibility.Visible;
            GamerRoleVisibility = Visibility.Collapsed;
        }
        else
        {
            DeviceInfosVisibility = Visibility.Collapsed;
            GamerRoleVisibility = Visibility.Visible;
        }
    }

    async partial void OnSelectGamerChanged(GamerId value)
    {
        if (value == null)
            return;
        var account = AccountService.CurrentAccount;
        if (account is null)
        {
            TipMessage = "当前未登录账号";
            return;
        }
        try
        {
            var gameServer = await WavesClient.GetBindServerAsync(account, value.Id, this.CTS.Token);
            if (gameServer?.Code == 200 && gameServer.Data != null)
                this.UserServers = gameServer.Data.ToObservableCollection();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            TipMessage = $"获取区服失败：{ex.Message}";
        }
    }

    [RelayCommand]
    async Task SendVerifyCode()
    {
        if (SelectUserServer == null || SelectGamer == null)
            return;
        var account = AccountService.CurrentAccount;
        if (account is null)
        {
            TipMessage = LanguageService.GetStringByText("当前未选择账号。");
            return;
        }
        if (string.IsNullOrWhiteSpace(BindRoleId))
        {
            TipMessage = "请输入游戏 UID";
            return;
        }
        try
        {
            var result = await WavesClient.SendVerifyGameCode(
                account,
                SelectGamer.Id.ToString(),
                SelectUserServer.ServerId,
                this.BindRoleId.Trim(),
                this.CTS.Token
            );
            if (result == null)
            {
                TipMessage = LanguageService.GetString("ViewModel_VerificationRejected")!;
                return;
            }
            TipMessage = result.Code == 200
                ? LanguageService.GetString("ViewModel_VerificationCodeSent")!
                : result.Msg;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            TipMessage = $"请求失败：{ex.Message}";
        }
    }

    [RelayCommand]
    async Task BindGameCode()
    {
        if (
            SelectUserServer == null
            || SelectGamer == null
            || string.IsNullOrWhiteSpace(VerifyCode)
        )
            return;
        var account = AccountService.CurrentAccount;
        if (account is null)
        {
            TipMessage = LanguageService.GetStringByText("当前未选择账号。");
            return;
        }
        if (string.IsNullOrWhiteSpace(BindRoleId))
        {
            TipMessage = "请输入游戏 UID";
            return;
        }
        try
        {
            var result = await WavesClient.BindGamer(
                account,
                SelectGamer.Id.ToString(),
                SelectUserServer.ServerId,
                this.BindRoleId.Trim(),
                this.VerifyCode.Trim(),
                this.CTS.Token
            );
            if (result == null)
            {
                TipMessage = LanguageService.GetStringByText("验证失败!，库洛拒绝回答");
                return;
            }
            if (result.Code == 200)
            {
                if (result.Data != null && !string.IsNullOrWhiteSpace(result.Data.Token))
                {
                    TipMessage = LanguageService.GetString("ViewModel_AccountAlreadyBound")!;
                    this.VerifyCode = "";
                    return;
                }
                TipMessage = LanguageService.GetString("ViewModel_BindingSuccessful")!;
                this.VerifyCode = "";
            }
            else
            {
                TipMessage = result.Msg;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            TipMessage = $"请求失败：{ex.Message}";
        }
    }

    protected override void OnDisposing()
    {
        this.Displays.RemoveAll();
        this.Gamers.RemoveAll();
        base.OnDisposing();
    }
}
