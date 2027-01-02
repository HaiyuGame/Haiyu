using Haiyu.Common.Contracts;
using Waves.Core.Helpers;
using Waves.Core.Models.Enums;

namespace Haiyu.ViewModel.Communitys;

public sealed partial class GamerSignViewModel : ViewModelBase
{
    private bool _isSigning;
    public GamerSignViewModel(WindowSession windowSession,IKuroClient wavesClient, IKuroAccountService accountService)
    {
        WindowSession = windowSession;
        WavesClient = wavesClient;
        AccountService = accountService;
    }

    protected override void OnDisposing()
    {
        SignImage = null;
    }

    public WindowSession WindowSession { get; }
    public IKuroClient WavesClient { get; }
    public IKuroAccountService AccountService { get; }
    public GameRoilDataItem SignRoil { get; internal set; }

    [ObservableProperty]
    public partial string UserName { get; set; }

    [ObservableProperty]
    public partial bool SignBthEnable { get; set; }

    [ObservableProperty]
    public partial bool SignBthCheck { get; set; }

    [ObservableProperty]
    public partial int SignCount { get; set; }

    [ObservableProperty]
    public partial int UnSignCount { get; set; }

    [ObservableProperty]
    public partial string SignStatus { get; set; }

    [ObservableProperty]
    public partial string SignMessage { get; set; }

    [ObservableProperty]
    public partial BitmapImage SignImage { get; set; }

    [ObservableProperty]
    public partial string SignName { get; set; }

    [RelayCommand]
    async Task Loaded()
    {
        //var roleData = AppContext.WindowManager.GetWindowContext(this.);
        this.SignRoil = this.WindowSession.GetParameter<GameRoilDataItem>();
        if (this.SignRoil is null)
        {
            return;
        }
        UserName = this.SignRoil.RoleName;
        await RefreshSignHistoryAsync();
    }

    async Task RefreshSignHistoryAsync()
    {
        var account = AccountService.CurrentAccount;
        if (account is null || SignRoil is null)
            return;
        var game = await TryInvokeAsync(async () =>
            await WavesClient.GetGamerAsync(account, this.SignRoil.GameId, this.CTS.Token)
        );
        if (game.Item1 != 0 || game.Item2?.Data is null || !game.Item2.Data.Any())
        {
            return;
        }
        var result = await WavesClient.GetSignInDataAsync(
            account,
            SignRoil
        );
        var configs = result?.Data?.SignInGoodsConfigs;
        if (result?.Data is null || configs is null)
        {
            SignStatus = LanguageService.GetStringByText("获取签到信息失败，请稍后重试");
            return;
        }

        var summary = GamerSignHelper.ComputeSummary(
            configs.Count,
            result.Data.SigInNum,
            result.Data.IsSigIn
        );
        foreach (var item in configs.Take(summary.SignedCount))
        {
            item.SignResult = LanguageService.GetStringByText("已签到");
            item.IsSign = true;
        }
        SignCount = summary.SignedCount;
        UnSignCount = summary.RemainingCount;

        var nextReward = summary.HasNextReward ? configs[summary.NextRewardIndex] : null;
        if (result.Data.IsSigIn)
        {
            SignBthEnable = false;
            SignBthCheck = true;
            if (nextReward is not null)
            {
                if (Uri.TryCreate(nextReward.GoodsUrl, UriKind.Absolute, out var iconUri))
                {
                    SignImage = new BitmapImage(iconUri);
                }
                SignName = nextReward.GoodsName + $"×{nextReward.GoodsNum}";
                SignStatus = LanguageService.GetStringByText("明日再来吧（奖励在上面写着呢）");
            }
            else
            {
                SignMessage = LanguageService.GetStringByText("本月奖励已获得");
                SignStatus = LanguageService.GetStringByText("今日已签到");
            }
        }
        else if (nextReward is not null)
        {
            SignBthEnable = true;
            SignBthCheck = false;
            SignStatus = LanguageService.GetStringByText("领取奖励");
            if (Uri.TryCreate(nextReward.GoodsUrl, UriKind.Absolute, out var iconUri))
            {
                SignImage = new BitmapImage(iconUri);
            }
            SignName = nextReward.GoodsName + $"×{nextReward.GoodsNum}";
        }
        else
        {
            SignBthEnable = false;
            SignBthCheck = false;
            SignMessage = LanguageService.GetStringByText("本月奖励已获得");
            SignStatus = LanguageService.GetStringByText("本月奖励已获得");
        }
    }

    [RelayCommand]
    async Task SignAsync()
    {
        if (_isSigning)
            return;
        var account = AccountService.CurrentAccount;
        if (account is null || SignRoil is null)
            return;

        _isSigning = true;
        try
        {
            var result = await TryInvokeAsync(async () =>
                await WavesClient.SignInAsync(
                    account,
                    SignRoil,
                    this.CTS.Token
                )
            );
            if (result.Item1 != 0)
            {
                return;
            }
            if (result.Item2 is null)
            {
                SignStatus = LanguageService.GetStringByText("签到请求失败，请稍后重试");
                return;
            }
            SignStatus = GamerSignHelper.ResolveSignResultMessage(
                result.Item2.Code,
                result.Item2.MSG
            );
            if (result.Item2.Code == 200 || result.Item2.Code == 1511)
            {
                await RefreshSignHistoryAsync();
            }
        }
        finally
        {
            _isSigning = false;
        }
    }
}
