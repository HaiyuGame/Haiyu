namespace Haiyu.ViewModel;

public sealed partial class WavesRecordAnalysisViewModel : ViewModelBase
{
    private int initializationVersion;
    internal ConvenePool[] Pools { get; private set; } = [];
    internal string AccountLabel { get; private set; } = string.Empty;
    internal IReadOnlyDictionary<int, string> Icons { get; private set; } = new Dictionary<int, string>();
    internal event Action? Changed;

    public async Task InitializeAsync(WavesAnalysisPlayerCard cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        if (IsDisposed) return;
        int version = ++initializationVersion;
        var token = LifetimeToken;
        AccountLabel = !string.IsNullOrWhiteSpace(cards.RecordName)
            ? cards.RecordName.Trim()
            : (cards.SessionId ?? string.Empty);
        Pools = ConvenePool.From(cards, includeEmpty: true);
        Changed?.Invoke();

        // Icon metadata is optional. Statistics remain available offline.
        if (!Pools.Any(p => p.Count > 0) || Icons.Count > 0) return;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        var roles = Optional(RecordHelper.GetAllRoleAsync(deadline.Token));
        var weapons = Optional(RecordHelper.GetAllWeaponAsync(deadline.Token));
        var map = new Dictionary<int, string>();
        foreach (var item in await roles)
            map[item.Id] = $"https://mc.appfeng.com/ui/avatar/{item.Icon}.png";
        foreach (var item in await weapons)
            map[item.Id] = $"https://mc.appfeng.com/ui/weapon/{item.Icon}.png";
        if (IsDisposed || token.IsCancellationRequested || version != initializationVersion) return;
        Icons = map;
        Changed?.Invoke();
    }
}
