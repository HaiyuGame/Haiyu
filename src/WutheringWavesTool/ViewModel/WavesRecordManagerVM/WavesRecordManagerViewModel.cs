using Haiyu.Common.Contracts;
using Waves.Core.Helpers;

namespace Haiyu.ViewModel.WavesRecordManagerVM;

public partial class WavesRecordManagerViewModel : WindowViewModelBase
{
    public WavesRecordManagerViewModel(
        Haiyu.Services.WavesRecordManager wavesRecordManager
    )
    {
        WavesRecordManager = wavesRecordManager;
    }

    private Haiyu.Common.WindowContext.ShellWindowContext Shell => AppContext.WindowManager.Shell;
    public Services.WavesRecordManager WavesRecordManager { get; }

    [ObservableProperty]
    public partial ObservableCollection<WavesRecordDisplayWrapper> LocalFiles { get; set; }

    [ObservableProperty]
    public partial WavesRecordDisplayWrapper SelectFile { get; set; }

    internal string? InitialSessionId { get; set; }

    private List<WavesAnalysisPlayerCard> playerCards = new();

    /// <summary>
    /// 利用老的分析面板展示
    /// </summary>
    [ObservableProperty]
    public partial WavesRecordAnalysisViewModel AnalysisViewModel { get; set; } = new();

    async partial void OnSelectFileChanged(WavesRecordDisplayWrapper value)
    {
        if (value == null)
            return;
        try
        {
            await RefreshViewModelAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            await this.Shell.TipShow.ShowMessageAsync(ex.Message, Symbol.Clear);
        }
    }

    private async Task RefreshViewModelAsync()
    {
        var card = playerCards.FirstOrDefault(x => x.SessionId == SelectFile?.SessionId);
        if (card != null)
            await AnalysisViewModel.InitializeAsync(card);
    }

    protected override void OnDisposing()
    {
        AnalysisViewModel.Dispose();
        base.OnDisposing();
    }

    [RelayCommand]
    Task ImportLegacyRecordAsync() => ImportIntoSelectedRecordAsync(false);

    [RelayCommand]
    Task ImportWutheringWavesToolAsync() => ImportIntoSelectedRecordAsync(true);

    [RelayCommand]
    private async Task ExportAllRecordsAsync()
    {
        try
        {
            var cards = await WavesRecordManager.GetLocalWavesRecordsAsync(CTS.Token);
            if (cards.Count == 0)
            {
                await this.Shell.TipShow.ShowMessageAsync(
                    "暂无本地档案可导出",
                    Symbol.Clear
                );
                return;
            }

            var file = await Shell.PickersService.GetFileSavePicker(
                (string[])[".xlsx"],
                $"Haiyu-全部抽卡记录-{DateTime.Now:yyyyMMdd-HHmmss}.xlsx"
            );
            if (file == null)
                return;

            await this.Shell.TipShow.ShowMessageAsync(
                "正在导出全部抽卡记录",
                Symbol.Message
            );
            var result = await WavesRecordManager.ExportAllRecordsAsync(file.Path, CTS.Token);

            await this.Shell.TipShow.ShowMessageAsync(
                $"已导出 {result.Archives} 个档案、{result.Records} 条抽卡记录至：{file.Path}",
                Symbol.Message
            );
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            await this.Shell.TipShow.ShowMessageAsync(
                $"导出失败：{ex.Message}",
                Symbol.Clear
            );
        }
    }

    [RelayCommand]
    private async Task ExportCurrentRecordCsvAsync()
    {
        var card = playerCards.FirstOrDefault(x => x.SessionId == SelectFile?.SessionId);
        if (card is null)
        {
            await this.Shell.TipShow.ShowMessageAsync("请先选择要导出的档案", Symbol.Clear);
            return;
        }

        try
        {
            string rawName = string.IsNullOrWhiteSpace(card.RecordName)
                ? (card.SessionId ?? "gacha-record")
                : card.RecordName.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            string safeName = new string(rawName.Select(c => invalid.Contains(c) ? '_' : c).ToArray());

            var file = await Shell.PickersService.GetFileSavePicker(
                (string[])[".csv"],
                $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
            );
            if (file is null)
                return;

            var rows = new List<GachaCsvRow>();
            foreach (var pool in (card.Items ?? []).OrderBy(p => p.PoolType))
            {
                string poolName = pool.GetRecordNavItem().DisplayName;
                foreach (var record in (pool.Resource ?? []).OrderByDescending(r => r.RecordTime))
                {
                    rows.Add(
                        new GachaCsvRow(
                            PoolName: poolName,
                            PoolType: pool.PoolType,
                            Time: record.Time ?? string.Empty,
                            Name: record.Name ?? string.Empty,
                            QualityLevel: record.QualityLevel,
                            ResourceType: record.ResourceType ?? string.Empty,
                            Count: record.Count,
                            ResourceId: record.ResourceId
                        )
                    );
                }
            }

            int exportedCount = await Task.Run(() => GachaCsvExporter.WriteCsvFile(file.Path, rows), CTS.Token);
            await this.Shell.TipShow.ShowMessageAsync(
                $"已导出 {exportedCount} 条抽卡记录至：{file.Path}",
                Symbol.Accept
            );
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            await this.Shell.TipShow.ShowMessageAsync($"导出 CSV 失败：{ex.Message}", Symbol.Clear);
        }
    }

    private async Task ImportIntoSelectedRecordAsync(bool isExcel)
    {
        var selected = SelectFile;
        var targetSessionId = selected?.SessionId;
        if (string.IsNullOrWhiteSpace(targetSessionId))
        {
            await this.Shell.TipShow.ShowMessageAsync(
                $"请先在顶部选择要合并到的目标档案。",
                Symbol.Clear
            );
            return;
        }
        try
        {
            var request = new Haiyu.Models.Dialogs.WavesRecordMergeRequest(
                targetSessionId,
                selected!.DisplayName,
                Shell.GetWindow().GetWindowHandle()
            );
            var merged = isExcel
                ? await Shell.DialogManager.ShowWutheringWavesToolImportAsync(request)
                : await Shell.DialogManager.ShowWavesRecordMergeAsync(request);
            if (!merged)
                return;
            playerCards = await WavesRecordManager.GetLocalWavesRecordsAsync();
            await RefreshViewModelAsync();
            await this.Shell.TipShow.ShowMessageAsync(
                $"抽卡记录已合并，原文件已保留。",
                Symbol.Accept
            );
        }
        catch (Exception ex)
        {
            await this.Shell.TipShow.ShowMessageAsync(
                $"合并抽卡记录失败：{ex.Message}",
                Symbol.Clear
            );
        }
    }

    [RelayCommand]
    async Task Loaded()
    {
        if (!IsAlive) return;
        var selectedId = SelectFile?.SessionId ?? InitialSessionId;
        try
        {
            playerCards = await WavesRecordManager.GetLocalWavesRecordsAsync(LifetimeToken);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            if (IsAlive) await Shell.TipShow.ShowMessageAsync(ex.Message, Symbol.Clear);
            return;
        }
        if (!IsAlive) return;
        LocalFiles = playerCards
            .Select(x => new WavesRecordDisplayWrapper()
            {
                DisplayName = string.IsNullOrWhiteSpace(x.RecordName) ? "未命名档案" : x.RecordName,
                SessionId = x.SessionId,
            })
            .ToObservableCollection();
        SelectFile = LocalFiles.FirstOrDefault(x => x.SessionId == selectedId) ?? LocalFiles.FirstOrDefault();
    }
}

public class WavesRecordDisplayWrapper
{
    public string DisplayName { get; set; }

    public string SessionId { get; set; }
}
