using System.Text.RegularExpressions;
using Haiyu.Common.Contracts;
using Haiyu.KuroClient.Helper;
using Haiyu.Plugin.Services;
using Waves.Core.Helpers;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class LoginGameViewModel : DialogViewModelBase
{
    private string? _loginType;

    public LoginGameViewModel(
        IAppContext<App> appContext,
        IViewFactorys viewFactorys,
        IKuroClient wavesClient,
        DialogSession dialogSession,
        IKuroAccountService kuroAccountService
    )
        : base(dialogSession)
    {
        AppContext = appContext;
        ViewFactorys = viewFactorys;
        WavesClient = wavesClient;
        KuroAccountService = kuroAccountService;
        this.IdV2 = HardwareIdGenerator.GenerateUniqueId();
        RegisterMessanger();
    }

    private void RegisterMessanger()
    {
        this.Messenger.Register<GeeSuccessMessanger>(this, GeeSuccessMethod);
    }

    public string IdV2 { get; private set; }

    [ObservableProperty]
    public partial Visibility PhoneVisibility { get; set; }

    [ObservableProperty]
    public partial Visibility TokenVisibility { get; set; }


    [ObservableProperty]
    public partial string Phone { get; set; }

    [ObservableProperty]
    public partial string Code { get; set; }

    [ObservableProperty]
    public partial string Token { get; set; }

    [ObservableProperty]
    public partial string TokenId { get; set; }

    [ObservableProperty]
    public partial string TokenDid { get; set; }

    [ObservableProperty]
    public partial string TipMessage { get; set; }
    public string GeetValue { get; set; }

    DispatcherTimer _timer { get; set; }

    [ObservableProperty]
    public partial int TimeCount { get; set; } = 60;

    [ObservableProperty]
    public partial bool SendCodeEnable { get; set; } = true;


    [ObservableProperty]
    public partial string SendCodeText { get; set; } = LanguageService.GetString("Display_Item4");

    public IAppContext<App> AppContext { get; }
    public IViewFactorys ViewFactorys { get; }
    public IKuroClient WavesClient { get; }

    public IKuroAccountService KuroAccountService { get; }

    private async void GeeSuccessMethod(object recipient, GeeSuccessMessanger message)
    {
        if (message.Type == GeetType.Login)
        {
            this.GeetValue = message.Result;
            if (string.IsNullOrWhiteSpace(GeetValue) || !Phone.IsMobile())
                return;
            var sendSMS = await WavesClient.SendSMSAsync(Phone, GeetValue, IdV2);
            if (sendSMS == null)
            {
                TipMessage = LanguageService.GetStringByText("验证失败！");
                return;
            }
            if (sendSMS.Code == 242)
            {
                TipMessage = LanguageService.GetStringByText("短信验证码发送频繁！");
                return;
            }
            if (sendSMS.Data.GeeTest == false)
            {
                TipMessage = LanguageService.GetStringByText("验证码发送成功！");
                SetDispatcherTimer();
            }
            else
            {
                TipMessage = "";
            }
        }
    }

    private void SetDispatcherTimer()
    {
        if (_timer == null)
        {
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += _timer_Tick;
        }
        _timer.Start();
    }

    protected override void OnDisposing()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= _timer_Tick;
            _timer = null!;
        }
        base.OnDisposing();
    }

    private void _timer_Tick(object? sender, object e)
    {
        SendCodeEnable = false;
        TimeCount--;
        this.SendCodeText = $"{TimeCount}S";
        if (TimeCount == 0)
        {
            SendCodeEnable = true;
            TimeCount = 60;
            this.SendCodeText = LanguageService.GetString("Display_Item4");
            _timer.Stop();
        }
    }

    internal void SwitchView(string? v)
    {
        if (v == "Phone")
        {
            this.PhoneVisibility = Visibility.Visible;
            TokenVisibility = Visibility.Collapsed;
        }
        else
        {
            this.PhoneVisibility = Visibility.Collapsed;
            TokenVisibility = Visibility.Visible;
        }
        this._loginType = v;
    }

    [RelayCommand]
    void ShowGetGeet()
    {
        if (string.IsNullOrWhiteSpace(Phone) || this.TimeCount != 60)
            return;
        var view = ViewFactorys.CreateGeetWindow(
            AppContext.WindowManager.Shell.GetWindow().GetWindowHandle(),
            GeetType.Login
        );
        view.AppWindowApp.Show();
    }

    [RelayCommand]
    async Task Login()
    {
        if (_loginType == "Phone")
        {
            var login = await WavesClient.LoginAsync(mobile: Phone, code: Code, IdV2);
            if (login == null || !login.Success)
            {
                TipMessage =
                    login == null ? LanguageService.GetString("Dialog_ShowError") : login.Msg;
                await Task.Delay(2000);
                return;
            }
            // 多账号代码
            LocalAccount account = new LocalAccount();
            account.Token = login.Data.Token;
            account.TokenId = login.Data.UserId;
            account.TokenDid = IdV2;
            await KuroAccountService.SaveUserAsync(account);

            this.KuroAccountService.SetCurrentUser(account);
            WeakReferenceMessenger.Default.Send(new SelectUserMessanger(true));
            this.CloseAsync();
        }
        else
        {
            if (long.TryParse(TokenId, out var _tokenID))
            {
                var requestAccount = new KuroAccount
                {
                    UserId = TokenId,
                    Token = Token,
                    DeviceId = TokenDid,
                };
                var mine = await WavesClient.GetWavesMineAsync(requestAccount, _tokenID);
                if (mine != null && mine.Code == 200)
                {
                    LocalAccount account = new LocalAccount();
                    account.Token = Token;
                    account.TokenId = TokenId;
                    account.TokenDid = TokenDid;
                    await KuroAccountService.SaveUserAsync(account);
                    this.KuroAccountService.SetCurrentUser(account);
                    WeakReferenceMessenger.Default.Send(new SelectUserMessanger(true));
                    this.CloseAsync();
                }
                else if (mine != null)
                {
                    TipMessage = mine.Msg;
                }
                else
                {
                    TipMessage = LanguageService.GetStringByText("错误！请反馈开发者");
                }
            }
            else
            {
                TipMessage = LanguageService.GetStringByText("TokenId格式错误！");
                return;
            }
        }
    }
}
