using Haiyu.Models.Enums;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Waves.Core.GameContext.ContextsV2.Punish;
using Waves.Core.GameContext.ContextsV2.Waves;
using Waves.Core.Models.Enums;
using Waves.Core.Models.Options;
using Waves.Core.Services.GameResourceProvider;

namespace Haiyu.ViewModel.GameViewModels;

partial class KuroGameContextViewModelV2
{
    [RelayCommand]
    async Task UpdateGameAsync()
    {
        if (_buttonAction == ButtonActionType.StartGame)
        {
            if ((await GameContext.StartGameAsync()))
            {
                this.WallpaperService.PauseVideo();
            }
            if ((await AppSettings.GetStartGameAllowCloseMainAsync()) == true)
            {
                this.AppContext.WindowManager.Shell.Hide();
            }
        }
        if (_buttonAction == ButtonActionType.PrepareUpdate)
        {
            var localVersion = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.LocalGameVersion
            );
            var result = await WindowManager.Shell.DialogManager.ShowUpdateGameDialogAsyncV2(
                this.GameContext.ContextName,
                UpdateGameType.UpdateGame,
                ResourceParameter
            );

            if (result == null)
                return;
            if (result.IsOk == false)
            {
                return;
            }
            _ = Task.Run(async () =>
                await GameContext.UpdateGameResourceAsync(result.DiffSavePath, result.Parameter)
            );
        }
        if (_buttonAction == ButtonActionType.InstallPreDownload)
        {
            var diffDone = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.ProdDownloadFolderDone
            );
            var diffPath = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.ProdDownloadPath
            );
            if (bool.TryParse(diffDone, out var done) && done)
            {
                if (
                    GameContext.GameResourceProvider is BundleGameResourceProvider provider
                    && provider.SupportsPackageType
                )
                {
                    var parameter = await provider.ReadPredownloadParameterAsync(
                        ResourceParameter,
                        CTS.Token
                    );
                    var plan = await GameContext.GetUpdateGameResourceAsync(parameter, CTS.Token);
                    if (plan.NeedsPackageTypeConfirmation)
                    {
                        var confirmation =
                            await WindowManager.Shell.DialogManager.ShowMessageDialog(
                                new ShowDialogOption
                                {
                                    Context = LanguageService.GetString(
                                        "ResourceQuantityUpdateTipMessage"
                                    ),
                                    ShowPrimaryButton = true,
                                    PrimaryText = LanguageService.GetString(
                                        "Code_5b232e2ec655bd5b"
                                    ),
                                    CloseText = LanguageService.GetString("Display_SDecline"),
                                }
                            );
                        if (confirmation != ContentDialogResult.Primary)
                            return;
                    }
                }
                this.PauseIcon = "\uE769";
                _ = Task.Run(async () =>
                    await GameContext.StartInstallGameResource(
                        InstallOption.CreateProdownlad(),
                        ResourceParameter
                    )
                );
            }
            else
            {
                _buttonAction = ButtonActionType.PrepareUpdate;
                _ = Task.Run(async () => await UpdateGameAsync());
            }
        }
    }

    [RelayCommand]
    async Task ForceStopGameAsync()
    {
        var context = GameContext;
        var confirmation = await WindowManager.Shell.DialogManager.ShowMessageDialog(
            new ShowDialogOption
            {
                Context = LanguageService.GetStringByText(
                    "强制退出可能导致未保存的游戏进度丢失，确定要退出游戏吗？"
                ),
                ShowPrimaryButton = true,
                PrimaryText = LanguageService.GetStringByText("强制退出游戏"),
                CloseText = LanguageService.GetString("Display_SDecline"),
            }
        );
        if (confirmation != ContentDialogResult.Primary)
            return;

        try
        {
            var stopped = await context.StopGameAsync();
            SystemEventMessager.Publish(
                new SystemMessagerModel()
                {
                    Delay = 3,
                    Level = SystemMessageLevel.Success,
                    Message = LanguageService.GetStringByText(
                        stopped ? "游戏已退出" : "未检测到正在运行的游戏"
                    ),
                }
            );
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            SystemEventMessager.Publish(
                new SystemMessagerModel()
                {
                    Delay = 3,
                    Level = SystemMessageLevel.Success,
                    Message = LanguageService.GetStringByText("已取消强制退出游戏"),
                }
            );
        }
        catch (Exception ex)
        {
            Logger.WriteError($"强制退出游戏失败：{ex.Message}");
            SystemEventMessager.Publish(
                new SystemMessagerModel()
                {
                    Delay = 3,
                    Level = SystemMessageLevel.Success,
                    Message = LanguageService.GetStringByText(
                        "强制退出游戏失败，请重试或检查权限。"
                    ),
                }
            );
        }
    }

    [RelayCommand]
    async Task StartDownloadProdGameResource()
    {
        var status = await this.GameContext.GetGameContextStatusAsync(this.CTS.Token);
        if (status == null)
            return;
        if (GameContext.ProdDownloadState == null)
        {
            this.PreDownloadIcon = "\uEBD3";
            await StartPreDownloadGame();
            return;
        }
        if (status.IsPause || GameContext.ProdDownloadState.IsPaused)
        {
            await this.GameContext.ResumeDownloadAsync();
            this.PreDownloadIcon = "\uE768";
        }
        else
        {
            await this.GameContext.PauseDownloadAsync();
            this.PreDownloadIcon = "\uE768";
        }
    }

    [RelayCommand]
    async Task ShowGameLocalTokenWindow()
    {
        if (
            !(
                GameContext.ContextName == nameof(WavesMainGameContextV2)
                || GameContext.ContextName == nameof(PunishMainGameContextV2)
            )
        )
        {
            await WindowManager.Shell.DialogManager.ShowMessageDialog(
                new ShowDialogOption()
                {
                    Context = LanguageService.GetStringByText("不支持的游戏类型"),
                }
            );
            return;
        }
        await WindowManager.Shell.DialogManager.ShowGameLocalTokenAsync(
            this.GameContext.ContextName
        );
    }
}
