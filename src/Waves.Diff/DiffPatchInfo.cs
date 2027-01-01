namespace Waves.Diff;

/// <summary>
/// 补丁头元信息，对应 HDiffPatch hpatchz -info 输出。
/// </summary>
public sealed record DiffPatchInfo
{
    public required DiffPatchFormat Format { get; init; }
    public DiffPatchFormat? NestedFormat { get; init; }
    public string CompressType { get; init; } = "";
    public string ChecksumType { get; init; } = "";
    public ulong? OldSize { get; init; }
    public ulong NewSize { get; init; }
    public bool OldPathIsDir { get; init; }
    public bool NewPathIsDir { get; init; }
    public ulong? OldPathCount { get; init; }
    public ulong? NewPathCount { get; init; }
    public ulong? OldRefFileCount { get; init; }
    public ulong? NewRefFileCount { get; init; }
    public ulong? SamePairCount { get; init; }
    public ulong? CopySize { get; init; }
    public ulong? OldRefSize { get; init; }
    public ulong? NewRefSize { get; init; }
    public ulong? StepMemSize { get; init; }
    public ulong? MaxSourceWindowSize { get; init; }
    public ulong? MaxTargetWindowSize { get; init; }
    public bool IsGoogleVcdiff { get; init; }
    public bool IsHdiffzVcdiff { get; init; }
}
