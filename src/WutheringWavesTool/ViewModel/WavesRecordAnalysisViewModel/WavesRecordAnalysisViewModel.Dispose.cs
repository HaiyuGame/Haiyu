namespace Haiyu.ViewModel;

partial class WavesRecordAnalysisViewModel
{
    protected override void OnDisposing()
    {
        initializationVersion++;
        Changed = null;
        Pools = [];
        Icons = new Dictionary<int, string>();
        base.OnDisposing();
    }
}
