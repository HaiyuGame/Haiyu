using System;
using System.Collections.Generic;
using System.Text;
using Haiyu.Common.Contracts;
using Haiyu.Models.Dialogs;

namespace Haiyu.ViewModel.DialogViewModels.WavesRecords;

public sealed partial class RenameRecordViewModel : DialogViewModelBase
{
    public RenameRecordViewModel(
        DialogSession dialogSession,
        Haiyu.Services.WavesRecordManager wavesRecordManager
    )
        : base(dialogSession)
    {
        WavesRecordManager = wavesRecordManager;
        if (dialogSession.Parameter is WavesRecordMergeRequest request)
        {
            InitializeCommand.Execute(request);
        }
    }

    public WavesRecordManager WavesRecordManager { get; }
    public WavesAnalysisPlayerCard? CurrentSession { get; private set; }

    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveRecordCommand))]
    public partial bool CanEdit { get; private set; }

    [ObservableProperty]
    public partial string LoadError { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task Initialize(WavesRecordMergeRequest request)
    {
        var session = await this.WavesRecordManager.GetLocalWavesRecordAsync(request.SessionId);
        if (session is null)
        {
            LoadError = "抽卡档案已失效，请关闭后重新选择。";
            return;
        }
        this.CurrentSession = session;
        this.NewName = request.RecordName;
        CanEdit = true;
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    async Task SaveRecord()
    {
        if (!CanEdit || CurrentSession is null)
            return;
        this.CurrentSession.RecordName = this.NewName;
        await this.WavesRecordManager.CacheService.SaveAsync(this.CurrentSession);
        await this.CloseAsync();
    }
}
