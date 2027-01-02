using Haiyu.Common.Contracts;
using Waves.Core.Models.Enums;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class DeleteFileViewModel : DialogViewModelBase
{
    public DeleteFileViewModel(DialogSession dialogManager, IWindowManager windowManager)
        : base(dialogManager)
    {
        this.ContextName = null;
        _windowManager = windowManager;

        if (dialogManager.Parameter is string contextName)
        {
            SetDeleteFileArgs(contextName);
        }
    }

    public string? ContextName { get; private set; }

    private IGameContextV2 _gameContext;

    private bool bthEnable = true;
    private readonly IWindowManager _windowManager;

    [ObservableProperty]
    public partial double Current { get; set; }

    [ObservableProperty]
    public partial double MaxTotal { get; set; }

    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; set; } = true;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    public void SetDeleteFileArgs(string folder)
    {
        this.ContextName = folder;
        this._gameContext = Instance.Host.Services.GetRequiredKeyedService<IGameContextV2>(
            ContextName
        );
    }

    bool GetCanInvoke() => bthEnable;

    [RelayCommand(CanExecute = nameof(GetCanInvoke))]
    public async Task CancelClose()
    {
        await this.Close();
    }

    [RelayCommand(CanExecute = nameof(GetCanInvoke))]
    public async Task DeleteResourceAsync()
    {
        if (this.ContextName is null || this._gameContext is null)
        {
            await this.Close();
            return;
        }
        var state = await this._gameContext.GetGameContextStatusAsync(this.CTS.Token);
        if (state.IsPredownloaded && state.PredownloaAcion)
        {
            await _windowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetString("GameDelete_BlockDuringPredownload"),
                Symbol.Clear
            );
            return;
        }
        IsProgressIndeterminate = true;
        Current = 0;
        MaxTotal = 1;
        StatusText = "正在准备删除…";
        IProgress<(double deletedCount, double totalCount)> progress = new Progress<(
            double deletedCount,
            double count
        )>(
            (s) =>
            {
                IsProgressIndeterminate = s.count <= 0;
                Current = s.deletedCount;
                MaxTotal = Math.Max(1, s.count);
                StatusText = s.count > 0
                    ? $"正在删除文件 ({(int)s.deletedCount}/{(int)s.count})…"
                    : "正在准备删除…";
            }
        );
        this.bthEnable = false;
        this.CancelCloseCommand.NotifyCanExecuteChanged();
        this.DeleteResourceCommand.NotifyCanExecuteChanged();
        try
        {
            await _gameContext.DeleteResourceAsync(progress);
            await this.Close();
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消删除";
        }
        catch (Exception ex)
        {
            StatusText = $"删除失败：{ex.Message}";
        }
        finally
        {
            this.bthEnable = true;
            this.CancelCloseCommand.NotifyCanExecuteChanged();
            this.DeleteResourceCommand.NotifyCanExecuteChanged();
        }
    }
}
