using Haiyu.Common.Contracts;
using Haiyu.Models.Dialogs;
using Haiyu.Pages.Dialogs.WavesRecords;
using Haiyu.Plugin.Models;
using Haiyu.Plugin.Services;
using Waves.Api.Models.CloudGame;
using Waves.Core.Models.CloudGame;
using Waves.Core.Models.Enums;
using Waves.Core.Models.Options;

namespace Haiyu.Services;

public sealed class DialogManager : IDialogManager
{
    public DialogManager(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    ContentDialog? _dialog = null;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public XamlRoot Root { get; private set; }

    public void RegisterRoot(XamlRoot root)
    {
        this.Root = root;
    }

    public void SetDialog(ContentDialog contentDialog)
    {
        this._dialog = contentDialog;
    }

    public async Task ShowLoginDialogAsync() => await ShowDialogAsync<LoginDialog>();

    public async Task ShowGameResourceV2DialogAsync(string contextName)
    {
        await this.ShowDialogAsync<GameResourceDialogV2>(contextName);
    }

    public async Task<object?> ShowDialogAsync<T>(object data = null)
        where T : ContentDialog, IDialog
    {
        var root = Root;

        await using var dialogScope = this._serviceScopeFactory.CreateAsyncScope();

        var provider = dialogScope.ServiceProvider;

        var session = provider.GetRequiredService<DialogSession>();

        var dialog = provider.GetRequiredService<T>();

        dialog.XamlRoot = root;

        if (data is not null)
        {
            dialog.SetData(data);
        }

        session.Attach(dialog);

        _dialog = dialog;

        try
        {
            var winuiResult = await dialog.ShowAsync();
            if (!session.IsClosed)
            {
                session.Complete(winuiResult);
            }

            return session.Result;
        }
        finally
        {
            session.Detach();

            if (ReferenceEquals(_dialog, dialog))
            {
                _dialog = null;
            }
        }
    }

    public async Task ShowUpdateDialog(DisplayVersionInfo info)
    {
        await ShowDialogAsync<UpdateAppDialog>(info);
    }

    public void CloseDialog()
    {
        var dialog = _dialog;
        _dialog = null;

        if (dialog == null)
            return;
        dialog.Hide();
        //if (context is ViewModelBase viewModel)
        //{
        //    if (!viewModel.IsDisposed)
        //        viewModel.Dispose();
        //}
        //else if (context is IDisposable disposable)
        //{
        //    disposable.Dispose();
        //}
    }

    public async Task<Result?> GetDialogResultAsync<T, Result>(object? data)
        where T : ContentDialog, IDialog
    {
        var t = await this.ShowDialogAsync<T>(data);
        if (t is Result r)
        {
            return r;
        }
        return default;
    }

    public async Task<SelectDownloadFolderResult> ShowSelectGameFolderV2Async(
        Type type,
        GameResourceParameter? parameter = null
    ) =>
        await GetDialogResultAsync<SelectGameFolderDialogV2, SelectDownloadFolderResult>(
            new GameFolderDialogRequest(type, parameter)
        );

    public async Task<UpdateGameResult?> ShowUpdateGameDialogAsyncV2(
        string contextName,
        UpdateGameType type,
        GameResourceParameter? parameter = null
    ) =>
        await GetDialogResultAsync<UpdateGameDialogV2, UpdateGameResult>(
            new UpdateGameDialogRequest(contextName, type, parameter)
        );

    public async Task<BunleResourceSize?> ShowBunleGameDialogAsync(string contextName) =>
        await GetDialogResultAsync<SelectGameBunleDialog, BunleResourceSize>(
            new SelectGameBunleRequest(contextName)
        );

    public async Task<LauncheNodeConfig?> ShowSelectGameNodeAsync(string id) =>
        await GetDialogResultAsync<CloudSelectNodeDialog, LauncheNodeConfig>(id);

    public async Task ShowDeleteGameResource(string contentName) =>
        await ShowDialogAsync<DeleteFileDialog>(contentName);

    public async Task<SelectDownloadFolderResult?> ShowSelectDownloadFolderV2Async(
        Type type,
        GameResourceParameter? parameter = null
    ) =>
        await GetDialogResultAsync<SelectDownloadGameDialogV2, SelectDownloadFolderResult>(
            new GameFolderDialogRequest(type, parameter)
        );

    public async Task<CloseWindowResult?> ShowCloseWindowResult() =>
        await GetDialogResultAsync<CloseDialog, CloseWindowResult>(null);

    public async Task ShowLocalUserManagerAsync() =>
        await ShowDialogAsync<LocalUserManagerDialog>();

    public async Task<QRScanResult> GetQRLoginResultAsync() =>
        await GetDialogResultAsync<QRLoginDialog, QRScanResult>(null);

    public async Task<ContentDialogResult> ShowMessageDialog(ShowDialogOption option)
    {
        if (_dialog != null)
        {
            _dialog.Hide();
            _dialog = null;
        }
        var dialog = new ContentDialog();
        dialog.XamlRoot = this.Root;
        dialog.Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style;
        if (option.ShowPrimaryButton)
        {
            dialog.PrimaryButtonText = option.PrimaryText;
        }
        else
        {
            dialog.IsPrimaryButtonEnabled = false;
        }
        dialog.CloseButtonText = option.CloseText;
        dialog.RequestedTheme = Instance
            .Host.Services.GetRequiredService<IThemeService>()
            .CurrentTheme;
        dialog.IsSecondaryButtonEnabled = false;
        dialog.DefaultButton = ContentDialogButton.Close;
        dialog.Content = new TextBlock()
        {
            Text = option.Context,
            TextWrapping = TextWrapping.Wrap,
        };
        var result = await dialog.ShowAsync();
        this._dialog = null;
        return result;
    }

    public async Task ShowGameSettingAsync(string contextName,string selectServer) =>
        await ShowDialogAsync<KuroGameSettingDialog>(new GameSettingDialogConfig(contextName,selectServer));

    public async Task ShowWebGameDialogAsync() => await ShowDialogAsync<WebGameLogin>();

    public async Task ShowCloudUserManagerDialogAsync() =>
        await ShowDialogAsync<WavesCloudUserDialog>();

    public async Task ShowGameLauncherChacheDialogAsync(GameLauncherCacheArgs args) =>
        await ShowDialogAsync<GameLauncherCacheManager>(args);

    public async Task<ContentDialogResult> ShowOKDialogAsync(string header, string content)
    {
        ContentDialog dialog = new ContentDialog();
        dialog.XamlRoot = this.Root;
        dialog.Title = header;
        dialog.PrimaryButtonText = LanguageService.GetStringByText("确定");
        dialog.DefaultButton = ContentDialogButton.None;
        dialog.Content = content;
        var result = await dialog.ShowAsync();
        return result;
    }

    public async Task ShowWebViewCabManangerAsync() =>
        await ShowDialogAsync<WebViewCabManagerDialog>();

    public async Task ShowWavesCloudSettingAsync(GameType type) =>
        await ShowDialogAsync<CloudGameSettingDialog>(type);

    public async Task ShowGameLocalTokenAsync(string contextName)
    {
        await this.ShowDialogAsync<LocalGameTokenDialog>(contextName);
    }

    public async Task ShowClearMemoryAsync()
    {
        await this.ShowDialogAsync<ClearMemoryDialog>();
    }

    public async Task ShowGrayConfigAsync()
    {
        await this.ShowDialogAsync<GrayMenuDialog>();
    }

    public async Task ShowWavesRecordCreateForGameAsync(string contextName) =>
        await this.ShowDialogAsync<CreateForGameContextDialog>(contextName);

    public async Task<bool> ShowWavesRecordMergeAsync(WavesRecordMergeRequest request) =>
        await ShowDialogAsync<MergeRecordDialog>(request) is true;

    public async Task<bool> ShowWutheringWavesToolImportAsync(WavesRecordMergeRequest request) =>
        await ShowDialogAsync<WutheringWavesToolImportDialog>(request) is true;

    public void UnRegisterRoot()
    {
        this.Root = null;
    }

    public async Task ShowWavesRenameAsync(WavesRecordMergeRequest request) =>
        await ShowDialogAsync<RenameRecordDialog>(request);
}
