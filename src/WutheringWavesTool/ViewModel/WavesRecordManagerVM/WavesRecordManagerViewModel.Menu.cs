using System;
using System.Collections.Generic;
using System.Text;

namespace Haiyu.ViewModel.WavesRecordManagerVM
{
    partial class WavesRecordManagerViewModel
    {
        [RelayCommand]
        async Task ShowRenameDialog()
        {
            if (SelectFile == null)
            {
                await Shell.TipShow.ShowMessageAsync("请先选择档案。", Symbol.Clear);
                return;
            }
            await Shell.DialogManager.ShowWavesRenameAsync(
                new Models.Dialogs.WavesRecordMergeRequest(
                    this.SelectFile.SessionId,
                    this.SelectFile.DisplayName
                )
            );
            await this.Loaded();
        }

        [RelayCommand]
        async Task ShowAddGameContextLog()
        {
            await Shell.DialogManager.ShowWavesRecordCreateForGameAsync(null);
            await this.Loaded();
        }
    }
}
