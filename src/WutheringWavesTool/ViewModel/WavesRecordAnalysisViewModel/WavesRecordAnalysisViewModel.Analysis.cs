namespace Haiyu.ViewModel;

partial class WavesRecordAnalysisViewModel
{
    private static async Task<List<T>> Optional<T>(Task<List<T>?> request)
    {
        try { return await request ?? []; }
        catch (ArgumentException) { return []; } // RecordHelper wraps HTTP / JSON errors.
        catch (OperationCanceledException) { return []; }
    }
}
