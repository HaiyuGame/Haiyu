using Haiyu.Common.Contracts;
using Haiyu.Models.Dialogs;
using Waves.Api.Models.Launcher;
using Waves.Core.Common;
using Windows.ApplicationModel.DataTransfer;
using Windows.Security.Credentials.UI;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class GameLauncherCacheViewModel : DialogViewModelBase
{
    private GameLauncherCacheArgs _args;

    public IGameContextV2 GameContext { get; private set; }

    [ObservableProperty]
    public partial ObservableCollection<KRSDKLauncherCacheWrapper> Items { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SetSelectCommand))]
    public partial bool IsLoading { get; set; }

    public bool IsOk() => !IsLoading && Items.Count > 0;

    public GameLauncherCacheViewModel(DialogSession dialogSession)
        : base(dialogSession)
    {
        RegisterMessager();
        if (dialogSession.Parameter is GameLauncherCacheArgs args)
        {
            LoadCommand.Execute(args);
        }
    }

    private void RegisterMessager()
    {
        this.Messenger.Register<GameLauncheCacheMessager>(this, GameLauncheCacheMethod);
    }

    private async void GameLauncheCacheMethod(object recipient, GameLauncheCacheMessager message)
    {
        if (message.isVerify)
        {
            await VerifySystem(message.cache.OauthCode);
        }
    }

    public override void BeforeClose()
    {
        this.Messenger.UnregisterAll(this);
        Items.Clear();
    }

    async Task VerifySystem(string oauthCode)
    {
        //var result = await UserConsentVerifier.RequestVerificationAsync(
        //    LanguageService.GetStringByText("复制游戏登陆码需要系统用户进行验证")
        //);
        //if (result == UserConsentVerificationResult.Verified)
        //{

        //}
        if (string.IsNullOrWhiteSpace(oauthCode))
        {
            return;
        }
        var oAuth = KrKeyHelper.Xor(oauthCode, 5);
        var package = new DataPackage();
        package.SetText(oAuth);
        Clipboard.SetContent(package);
    }

    [RelayCommand]
    private async Task LoadAsync(GameLauncherCacheArgs args)
    {
        IsLoading = true;
        Items.Clear();
        this._args = args;
        try
        {
            var gameContext = Instance.Host.Services.GetRequiredKeyedService<IGameContextV2>(
                args.GameContextName
            );
            this.GameContext = gameContext;
            var localSelect = await gameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.LasterSelectLocalUser
            );
            var result = await gameContext.GetLocalGameOAuthAsync(this.CTS.Token);
            if (result == null)
            {
                return;
            }
            foreach (var item in result)
            {
                var code = KrKeyHelper.Xor(item.OauthCode, 5);
                var userPlayers = await gameContext.QueryPlayerInfoAsync(code);

                if (Session?.IsClosed == true)
                    return;

                if (userPlayers == null || userPlayers.Code != 0)
                {
                    continue;
                }
                foreach (var player in userPlayers.Items)
                {
                    var info = new KRSDKLauncherCacheWrapper(item, player);
                    if (info.GetKey == localSelect)
                    {
                        info.IsSelect = true;
                    }
                    Items.Add(info);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsOk))]
    public async Task SetSelect()
    {
        var item = Items.Where(x => x.IsSelect).FirstOrDefault();
        if (item == null)
        {
            return;
        }
        await GameContext.GameLocalConfig.SaveConfigAsync(
            GameLocalSettingName.LasterSelectLocalUser,
            item.GetKey
        );
        WeakReferenceMessenger.Default.Send<LocalGameRefreshBindUser>(
            new LocalGameRefreshBindUser(item)
        );
        await this.Close();
    }

}
