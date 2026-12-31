using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;
using ABI.Models;
using ABIRuntime.Abstractions;
using Waves.Core.Models.Enums;
using Waves.Core.Models.Tasks;

namespace Haiyu.ViewModel;

public sealed partial class ToolkitViewModel : ViewModelBase
{
    public ToolkitViewModel(
        IViewFactorys viewFactorys,
        ITaskManager taskManager,
        IGameLogService gameLogService,
        IOfficialLauncherRecordService officialLauncherRecordService
    )
    {
        ViewFactorys = viewFactorys;
        TaskManager = taskManager;
        GameLogService = gameLogService;
        OfficialLauncherRecordService = officialLauncherRecordService;
        ReisterMessager();
    }

    private void ReisterMessager()
    {
        WeakReferenceMessenger.Default.Register<SendTaskMessager>(this, SendTaskMethod);
    }

    public IViewFactorys ViewFactorys { get; }

    public ITaskManager TaskManager { get; }

    public IGameLogService GameLogService { get; }

    public IOfficialLauncherRecordService OfficialLauncherRecordService { get; }

    [ObservableProperty]
    public partial ObservableCollection<TaskWrapper> Tasks { get; set; }

    #region Moniter
    [ObservableProperty]
    public partial string? MoniterInvokeStr { get; set; }
    #endregion

    [RelayCommand]
    Task Loaded() => RunWhileAliveAsync(_ => RefreshTasks());

    [RelayCommand]
    async Task RefreshTasks()
    {
        this.Tasks = (await TaskManager.GetTasksAsync()).ToObservableCollection();
        this.MoniterInvokeStr =
            this.AppContext.WindowManager.IsWindowShow("MonitorTool") == false
                ? LanguageService.GetString("Display_Open")
                : LanguageService.GetString("Display_Close");
    }

    [RelayCommand]
    async Task ImportABIRuntime()
    {
        var target = AppSettings.ABIRuntimeSavePath;
        var staging = $"{target}.install-{Guid.NewGuid():N}";
        var backup = $"{target}.backup-{Guid.NewGuid():N}";
        string? archive = null;
        try
        {
            var download = await AppContext.WindowManager.ShowDownloadFileDialogAsync(
                new Haiyu.Plugin.Models.DownloadFileInfo
                {
                    DownloadUrl = PluginPackageDownloadHelper.ABIDownloadUrl,
                    LocalFileName = "Haiyu.ABI.zip",
                }
            );
            if (!download.IsSuccess || string.IsNullOrWhiteSpace(download.LocalFilePath))
                return;

            archive = download.LocalFilePath;
            await ZipFile.ExtractToDirectoryAsync(archive, staging, false, CTS.Token);
            if (!File.Exists(Path.Combine(staging, "Haiyu.ABI.dll")))
                throw new InvalidDataException(LanguageService.GetString("AbiRuntime_PackageMissing"));

            CTS.Token.ThrowIfCancellationRequested();
            var moniter = this.AppContext.WindowManager.GetWindowContext("MonitorTool");
            if (moniter != null)
            {
                moniter.Close();
            }
            if (Directory.Exists(target))
            {
                await this.AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                    LanguageService.GetString("Toolkit_WaitABIExit"),
                    Symbol.Message
                );
                await this.AppContext.ABIRuntimeService.Close();
                await Task.Delay(3000);
            }
            await this.AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("Tool_StartImport"),
                Symbol.Message
            );
            var runtime = AppContext.ABIRuntimeService;
            if (Directory.Exists(target))
                Directory.Move(target, backup);
            var installed = false;
            try
            {
                Directory.Move(staging, target);
                installed = true;
                if (!await runtime.Initialize(target))
                    throw new InvalidOperationException(LanguageService.GetString("AbiRuntime_InitializeFailed"));
            }
            catch
            {
                if (installed)
                {
                    await runtime.Close();
                    Directory.Move(target, staging);
                }
                if (Directory.Exists(backup))
                    Directory.Move(backup, target);
                throw;
            }

            CleanupDirectory(backup);
            await this.AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("Tool_ImportComplete"),
                Symbol.Message
            );
            await this.Loaded();
        }
        catch (Exception ex)
        {
            await this.AppContext.WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("Tool_ImportError") + ex.Message,
                Symbol.Message
            );
        }
        finally
        {
            CleanupDirectory(staging);
            if (archive != null)
            {
                try
                {
                    File.Delete(archive);
                    Directory.Delete(Path.GetDirectoryName(archive)!);
                }
                catch (Exception ex)
                {
                    Logger.WriteError(ex.Message);
                }
            }
        }

        void CleanupDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch (Exception ex)
            {
                Logger.WriteError(ex.Message);
            }
        }
    }

    [RelayCommand]
    void ShowAutoKuroToken()
    {
        ViewFactorys.ShowAutoKruoTokenWindow();
    }

    [RelayCommand]
    async Task ShowMonitorTool()
    {
        try
        {
            if (this.AppContext.WindowManager.IsWindowShow("MonitorTool"))
            {
                var window = this.AppContext.WindowManager.GetWindowContext("MonitorTool");
                if (window == null)
                    return;
                window.Close();
                this.MoniterInvokeStr = LanguageService.GetString("Display_Open");
            }
            else
            {
                ViewFactorys.ShowMonitorToolWindow();
                this.MoniterInvokeStr = LanguageService.GetString("Display_Close");
            }
        }
        catch (Exception) { }
        finally { }
    }

    [RelayCommand]
    async Task ShowClearMemoryTool()
    {
        await this.AppContext.WindowManager.Shell.DialogManager.ShowClearMemoryAsync();
    }

    [RelayCommand]
    void ShowMoniterSetting()
    {
        ViewFactorys.ShowMoniterSettingWindow();
    }

    /// <summary>
    /// 鸣潮日志解密工具：定位 Saved\Logs 下所有 Client*.log，
    /// 解密 ELog 加密内容（明文原样复制）输出到用户选择的目录。
    /// </summary>
    [RelayCommand]
    async Task DecryptGameLogs()
    {
        var locate = await GameLogService.LocateGameLogsAsync(this.CTS.Token);
        var tipShow = this.AppContext.WindowManager.Shell.TipShow;
        if (locate is null)
        {
            await tipShow.ShowMessageAsync(LanguageService.GetStringByText("操作失败"), Symbol.Clear);
            return;
        }
        switch (locate.State)
        {
            case GameLogLocateState.GameFolderMissing:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("LogDecrypt_SelectGameFolder"),
                    Symbol.Clear
                );
                return;
            case GameLogLocateState.LogsFolderMissing:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("LogDecrypt_LogFolderMissing"),
                    Symbol.Clear
                );
                return;
            case GameLogLocateState.NoLogFiles:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("LogDecrypt_LogFileMissing"),
                    Symbol.Clear
                );
                return;
        }

        // 让用户选择解密结果输出目录
        var outputFolder =
            await this.AppContext.WindowManager.Shell.PickersService.GetFolderPicker();
        if (outputFolder == null || string.IsNullOrWhiteSpace(outputFolder.Path))
        {
            return;
        }

        var result = await GameLogService.DecryptGameLogsAsync(
            locate.LogFiles,
            outputFolder.Path,
            this.CTS.Token
        );

        if (result.HasKeyMismatch)
        {
            // key 不匹配：解密结果不是有效明文，已拦截未导出
            await tipShow.ShowMessageAsync(
                string.Format(
                    LanguageService.GetString("LogDecrypt_VerificationFailed"),
                    result.KeyMismatchCount
                ),
                Symbol.Clear
            );
        }
        else if (result.HasFailed)
        {
            await tipShow.ShowMessageAsync(
                string.Format(
                    LanguageService.GetString("LogDecrypt_CompletedWithErrors"),
                    result.FailedCount
                ),
                Symbol.Clear
            );
        }
        else
        {
            await tipShow.ShowMessageAsync(
                string.Format(
                    LanguageService.GetString("LogDecrypt_ShowCompletion"),
                    result.DecryptedCount,
                    result.CopiedCount
                ),
                Symbol.Accept
            );
        }

        // 完成后打开输出目录（Windows 资源管理器）
        WindowExtension.ShellExecute(
            IntPtr.Zero,
            "open",
            outputFolder.Path,
            null,
            null,
            WindowExtension.SW_SHOWNORMAL
        );
    }

    /// <summary>
    /// 官方启动器安装记录工具：向游戏目录写入官方格式的安装记录，
    /// 使官方启动器"定位游戏目录"时识别为已安装，避免触发全量重下。
    /// </summary>
    [RelayCommand]
    async Task WriteOfficialInstallRecord()
    {
        var tipShow = this.AppContext.WindowManager.Shell.TipShow;
        var locate = await OfficialLauncherRecordService.LocateGameFolderAsync(this.CTS.Token);
        switch (locate.State)
        {
            case OfficialRecordLocateState.NotWavesGame:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_NotWavesGame"),
                    Symbol.Clear
                );
                return;
            case OfficialRecordLocateState.GameFolderMissing:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_SelectGameFolder"),
                    Symbol.Clear
                );
                return;
            case OfficialRecordLocateState.GameFolderEmpty:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_FolderEmpty"),
                    Symbol.Clear
                );
                return;
            case OfficialRecordLocateState.GameExeMissing:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_GameExeMissing"),
                    Symbol.Clear
                );
                return;
        }

        var record = await OfficialLauncherRecordService.BuildInstallRecordAsync(this.CTS.Token);
        if (record is null)
        {
            await tipShow.ShowMessageAsync(
                LanguageService.GetString("OfficialRecord_BuildFailed"),
                Symbol.Clear
            );
            return;
        }

        var installResult = await OfficialLauncherRecordService.WriteInstallRecordAsync(
            locate.GameFolder,
            record,
            this.CTS.Token
        );
        if (installResult.HasFailed)
        {
            await tipShow.ShowMessageAsync(
                string.Format(
                    LanguageService.GetString("OfficialRecord_WriteFailed"),
                    installResult.FailedFiles.Count
                ),
                Symbol.Clear
            );
            return;
        }

        var indexResult = await OfficialLauncherRecordService.WriteResourceIndexAsync(
            locate.GameFolder,
            record,
            this.CTS.Token
        );
        if (indexResult.HasFailed)
        {
            // 资源清单只是修复辅助信息；失败不撤销已成功写入的启动器安装记录。
            await tipShow.ShowMessageAsync(
                string.Format(
                    LanguageService.GetString("OfficialRecord_IndexWriteFailed"),
                    installResult.WrittenCount,
                    indexResult.FailedFiles.Count
                ),
                Symbol.Message
            );
            return;
        }
        await tipShow.ShowMessageAsync(
            string.Format(
                LanguageService.GetString("OfficialRecord_Completed"),
                installResult.WrittenCount + indexResult.WrittenCount
            ),
            Symbol.Accept
        );
    }

    /// <summary>
    /// 官方启动器安装记录工具：移除本工具写入的官方记录文件。
    /// </summary>
    [RelayCommand]
    async Task RemoveOfficialInstallRecord()
    {
        var tipShow = this.AppContext.WindowManager.Shell.TipShow;
        var locate = await OfficialLauncherRecordService.LocateGameFolderAsync(this.CTS.Token);
        switch (locate.State)
        {
            case OfficialRecordLocateState.NotWavesGame:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_NotWavesGame"),
                    Symbol.Clear
                );
                return;
            case OfficialRecordLocateState.GameFolderMissing:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_SelectGameFolder"),
                    Symbol.Clear
                );
                return;
            case OfficialRecordLocateState.GameFolderEmpty:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_FolderEmpty"),
                    Symbol.Clear
                );
                return;
            case OfficialRecordLocateState.GameExeMissing:
                await tipShow.ShowMessageAsync(
                    LanguageService.GetString("OfficialRecord_GameExeMissing"),
                    Symbol.Clear
                );
                return;
        }
        if (
            !await OfficialLauncherRecordService.HasAnyRecordAsync(
                locate.GameFolder,
                this.CTS.Token
            )
        )
        {
            await tipShow.ShowMessageAsync(
                LanguageService.GetString("OfficialRecord_NothingToRemove"),
                Symbol.Clear
            );
            return;
        }
        var result = await OfficialLauncherRecordService.RemoveRecordsAsync(
            locate.GameFolder,
            this.CTS.Token
        );
        if (result.HasFailed)
        {
            await tipShow.ShowMessageAsync(
                string.Format(
                    LanguageService.GetString("OfficialRecord_RemoveFailed"),
                    result.FailedFiles.Count
                ),
                Symbol.Clear
            );
            return;
        }
        await tipShow.ShowMessageAsync(
            string.Format(
                LanguageService.GetString("OfficialRecord_Removed"),
                result.RemovedEntries.Count
            ),
            Symbol.Accept
        );
    }

    [RelayCommand]
    async Task OpenWavesRecord()
    {
        ViewFactorys.ShowWavesRecordManagerWindow();
    }

    [RelayCommand]
    async Task OpenXboxMouse()
    {
        var result1 = await this.AppContext.ABIRuntimeService.Initialize(
            AppSettings.ABIRuntimeSavePath
        );
        if (!result1) return;
        var result = await this.AppContext.ABIRuntimeService.Runtime!.InvokeAsync<
            XboxExtOpenRequest,
            XboxReportProcess,
            RunResult
        >(
            ABIRuntime.Contract.XboxOpenControllerContract,
            new XboxExtOpenRequest(""),
            new Progress<IPrivilegedProgress<XboxReportProcess>>(x => { })
        );
    }

    private void SendTaskMethod(object recipient, SendTaskMessager message)
    {
        _ = RunWhileAliveAsync(async token =>
        {
            switch (message.type)
            {
                case SendTaskType.Start:
                    await TaskManager.StartTaskAsync(message.wrapper.Guid);
                    await this.RefreshTasks();
                    break;
                case SendTaskType.Stop:
                    await TaskManager.StopTaskAsync(message.wrapper.Guid);
                    await this.RefreshTasks();
                    break;
                case SendTaskType.Invoke:
                    await TaskManager.InvokeTaskAsync(message.wrapper.Guid, token);
                    break;
                case SendTaskType.Launche:
                    await AppSettings.WriteAsync(
                        message.wrapper.AutoLaunche.ToString(),
                        message.wrapper.SettingName
                    );
                    break;
                default:
                    break;
            }
        });
    }
}
