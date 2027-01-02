

using Haiyu.Common.Contracts;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class LocalUserManagerViewModel : DialogViewModelBase
{
    public LocalUserManagerViewModel(
        DialogSession dialogSession,
        IKuroAccountService kuroAccountService,
        IKuroClient kruoClient
    )
        : base(dialogSession)
    {
        KuroAccountService = kuroAccountService;
        KuroClient = kruoClient;
        RegisterMessager();
    }

    public IKuroClient KuroClient { get; }

    public IKuroAccountService KuroAccountService { get; }

    [ObservableProperty]
    public partial ObservableCollection<LocalAccount> Accounts { get; set; }

    private void RegisterMessager()
    {
        WeakReferenceMessenger.Default.Register<SetCurrentAccount>(this, SetCurrentAccountMethod);
        WeakReferenceMessenger.Default.Register<DeleteLocalAccount>(this, DeleteAccountMethod);
    }

    private async void DeleteAccountMethod(object recipient, DeleteLocalAccount message)
    {
        await RefreshAsync();
    }

    private async void SetCurrentAccountMethod(object recipient, SetCurrentAccount message)
    {
        this.KuroAccountService.SetCurrentUser(message.userId, true);
        await RefreshAsync();
    }

    [RelayCommand]
    async Task Loaded()
    {
        await RefreshAsync();
    }

    async Task RefreshAsync()
    {
        try
        {
            var accounts = await KuroAccountService.GetUsersAsync();
            if (!IsAlive) return;
            foreach (var account in accounts)
            {
                account.CopyTokenText = LanguageService.GetString("Display_CopyToken")!;
                account.CopyDeviceDidText = LanguageService.GetString("Display_DuplicateDid")!;
                account.CopyUserIdText = LanguageService.GetString("Display_DuplicateAccountId")!;
                account.ChooseText = LanguageService.GetString("Display_Choose")!;
            }

            Accounts = accounts.ToObservableCollection();
            var expired = new List<LocalAccount>();
            foreach (var item in Accounts)
            {
                if (!IsAlive) return;
                if (long.TryParse(item.TokenId, out var id))
                {
                    var value = await KuroClient.GetWavesMineAsync(
                        item.ToKuroAccount(),
                        id,
                        this.CTS.Token
                    );
                    if (!IsAlive) return;
                    if (value == null)
                        continue;
                    if (value.Success == false)
                    {
                        await KuroAccountService.DeleteUserAsync(item.TokenId);
                        if (!IsAlive) return;
                        expired.Add(item);
                        continue;
                    }
                    item.Cover = value.Data.Mine.HeadUrl;
                    item.DisplayName = value.Data.Mine.UserName;
                    item.Phone = value.Data.Mine.Mobile;
                }
            }

            foreach (var stale in expired)
            {
                Accounts.Remove(stale);
            }
        }
        catch (OperationCanceledException) { }
    }

    protected override void OnDisposing()
    {
        WeakReferenceMessenger.Default.UnregisterAll(this);
        base.OnDisposing();
    }
}
