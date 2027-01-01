namespace Waves.Diff;

/// <summary>目录校验项选择；Default 与 Haiyu 的 hpatchz 调用参数一致。</summary>
[Flags]
public enum DiffChecksumValidation
{
    None = 0,
    Old = 1,
    New = 2,
    Copy = 4,
    Diff = 8,
    Default = New | Copy,
    All = Old | New | Copy | Diff,
}

public readonly record struct DiffPatchOptions
{
    private readonly DiffChecksumValidation? _checksums;
    private readonly bool? _overwrite;
    private readonly int? _maxOpenOldFiles;

    public DiffChecksumValidation Checksums
    {
        get => _checksums ?? DiffChecksumValidation.Default;
        init => _checksums = value;
    }

    public bool Overwrite
    {
        get => _overwrite ?? true;
        init => _overwrite = value;
    }

    public bool ResumePartialOutputs { get; init; }

    public bool SkipMissingSamePairSources { get; init; }

    public bool AllowMissingOldRefFiles { get; init; }

    public bool ContinueOnPerFileHashMismatch { get; init; }

    public bool DeleteObsoleteOldFiles { get; init; }

    public int MaxOpenOldFiles
    {
        get => _maxOpenOldFiles ?? 16;
        init => _maxOpenOldFiles = value;
    }

    public static DiffPatchOptions Default { get; } = new();
    public static DiffPatchOptions Strict { get; } = new() { Checksums = DiffChecksumValidation.All };

    public static DiffPatchOptions KuroCompat { get; } = new()
    {
        Checksums = DiffChecksumValidation.Default,
        Overwrite = true,
        ResumePartialOutputs = true,
        SkipMissingSamePairSources = true,
        AllowMissingOldRefFiles = true,
        ContinueOnPerFileHashMismatch = true,
        MaxOpenOldFiles = 24,
    };

    internal void Validate()
    {
        if ((Checksums & ~DiffChecksumValidation.All) != 0)
            throw new ArgumentOutOfRangeException(nameof(Checksums));
        if (MaxOpenOldFiles < 8)
            throw new ArgumentOutOfRangeException(nameof(MaxOpenOldFiles), "MaxOpenOldFiles must be at least 8.");
    }
}

public enum DiffPatchStage
{
    Patching,
    Committing,
    Completed,
}
