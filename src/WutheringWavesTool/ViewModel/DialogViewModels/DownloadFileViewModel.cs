using Haiyu.Common.Contracts;
using Haiyu.Plugin.Models;

namespace Haiyu.ViewModel.DialogViewModels;

public sealed partial class DownloadFileViewModel : ViewModelBase
{
    private readonly WindowSession _session;
    private readonly DownloadFileInfo _info;
    private readonly SystemProxySettings _systemProxySettings;

    public DownloadFileViewModel(WindowSession session, SystemProxySettings systemProxySettings)
    {
        _session = session;
        _systemProxySettings = systemProxySettings;
        _info = session.GetParameter<DownloadFileInfo>();
    }

    public string FileName => _info.LocalFileName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText))]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial bool IsIndeterminate { get; private set; } = true;

    public string ProgressText => Progress > 0 ? $"{Progress:0}%" : string.Empty;

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task Loaded(CancellationToken token)
    {
        DownloadFileDoneInfo result = new();
        try
        {
            using var client = new HttpClient(
                new SettingsProxyHandler(_systemProxySettings, ProxyCategory.Default)
            );
            var progress = new Progress<double>(value =>
            {
                Progress = value;
                IsIndeterminate = value <= 0;
            });
            var downloader = new ParallelFileDownloader(client, progress);
            var path = await downloader.DownloadAsync(_info.DownloadUrl, _info.LocalFileName, token);
            result = new DownloadFileDoneInfo { IsSuccess = true, LocalFilePath = path };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            result = new DownloadFileDoneInfo { IsSuccess = false };
        }
        catch (Exception ex)
        {
            Logger.WriteError($"下载文件失败 {FileName}：{ex.Message}");
        }

        _session.Close(result);
    }
}
