namespace Waves.Core.Common;

/// <summary>
/// 进程监控与扫描
/// </summary>
public static class ProcessScan
{
    private static readonly object SnapshotLock = new();
    private static readonly object PathQueryLock = new();
    private static readonly int ProcessHeaderLength = Marshal.SizeOf<SystemProcessInformationHeader>();
    private static readonly uint ProcessIdHeaderLength = (uint)Marshal.SizeOf<SystemProcessIdInformationHeader>();
    private static byte[]? _snapshotBuffer;
    private static char[]? _pathBuffer;
    private const int MaxSnapshotBufferLength = 64 * 1024 * 1024;
    private const int MaxPathBufferLength = ushort.MaxValue / sizeof(char);

    public enum CREATE_TOOLHELP_SNAPSHOT_FLAGS : uint
    {
        TH32CS_SNAPPROCESS = 0x00000002
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(CREATE_TOOLHELP_SNAPSHOT_FLAGS dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static bool CheckGameAliveWithWin32(string exeName, uint pid, out bool contained, out uint ppid,out string filePath)
    {
        contained = false;
        ppid = 0u;
        filePath = "";
        IntPtr hSnapshot = IntPtr.Zero;
        try
        {
            hSnapshot = CreateToolhelp32Snapshot(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
            if (hSnapshot == IntPtr.Zero || hSnapshot == new IntPtr(-1))
                return false;

            PROCESSENTRY32W lppe = new PROCESSENTRY32W
            {
                dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W))
            };

            if (!Process32FirstW(hSnapshot, ref lppe))
                return false;

            do
            {
                if (pid == lppe.th32ProcessID
                    && string.Equals(lppe.szExeFile, exeName, StringComparison.OrdinalIgnoreCase))
                {
                    contained = true;
                    ppid = lppe.th32ParentProcessID;
                    filePath = TryGetProcessPath(lppe.th32ProcessID) ?? "";
                    return true;
                }
            }
            while (Process32NextW(hSnapshot, ref lppe));

            return true;
        }
        finally
        {
            if (hSnapshot != IntPtr.Zero && hSnapshot != new IntPtr(-1))
                CloseHandle(hSnapshot);
        }
    }

    public static string GetProcessPath(uint processId) => TryGetProcessPath(processId)!;

    /// <summary>
    /// 按 PID 查询完整进程路径，不打开目标进程句柄；保留 DOS 路径返回格式。
    /// 无法查询时返回 null，调用方不得退回仅按进程名匹配。
    /// </summary>
    public static string? TryGetProcessPath(uint processId) =>
        TryGetProcessImagePathById(processId) is { } path ? TryGetDosPath(path) : null;

    internal static string? TryGetDosPath(string path)
    {
        // 对照 System Informer phlib/native.c: PhGetFileName / PhResolveDevicePrefix。
        if (path.StartsWith(@"\??\", StringComparison.Ordinal)
            || path.StartsWith(@"\\?\", StringComparison.Ordinal))
            path = path[4..];
        if (path.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[4..];
        if (path.Length >= 3 && path[1] == ':' && path[2] == '\\')
            return path;

        var drives = GetLogicalDrives();
        for (var index = 0; index < 26; index++)
        {
            if ((drives & (1u << index)) == 0)
                continue;
            var drive = $"{(char)('A' + index)}:\\";
            // 使用带分隔符的前缀，避免把 HarddiskVolume10 匹配成 HarddiskVolume1。
            if (TryGetNativePath(drive) is { } prefix
                && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return drive + path[prefix.Length..];
        }
        const string mupPrefix = @"\Device\Mup\";
        if (path.StartsWith(mupPrefix, StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[mupPrefix.Length..];
        return null;
    }

    /// <summary>使用系统进程快照读取创建时间（UTC），不打开目标进程句柄。</summary>
    public static IReadOnlyDictionary<uint, DateTime> TryGetProcessStartTimes(
        IReadOnlyCollection<uint> processIds
    )
    {
        var result = new Dictionary<uint, DateTime>();
        if (processIds.Count == 0 || !TryGetProcessSnapshot(out var processes))
            return result;
        var targetIds = processIds.ToHashSet();
        foreach (var process in processes)
        {
            if (targetIds.Contains(process.Id) && process.StartTimeUtc is { } startTime)
                result[process.Id] = startTime;
        }
        return result;
    }

    internal readonly record struct ProcessSnapshot(uint Id, string ImageName, DateTime? StartTimeUtc);

    internal static bool TryGetProcessSnapshot(out ProcessSnapshot[] processes,
        ReadOnlySpan<string> executablePaths = default)
    {
        // 快照与解析共用固定缓冲区；不让指向该缓冲区的 span 逃出锁的生命周期。
        lock (SnapshotLock)
        {
            processes = [];
            _snapshotBuffer ??= GC.AllocateUninitializedArray<byte>(1024 * 1024, pinned: true);
            // 对照 System Informer phlib/native.c: PhEnumProcessesEx，处理两种缓冲区不足状态。
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var buffer = _snapshotBuffer;
                var address = Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0);
                var status = NtQuerySystemInformation(SystemProcessInformation, address, (uint)buffer.Length, out var requiredLength);
                if (IsBufferTooSmall(status))
                {
                    var nextLength = Math.Max((long)buffer.Length * 2, requiredLength);
                    if (nextLength > MaxSnapshotBufferLength)
                        return false;
                    // 不复制旧数据：下次查询会重新填充整个快照。
                    _snapshotBuffer = GC.AllocateUninitializedArray<byte>((int)nextLength, pinned: true);
                    continue;
                }
                if (status < 0 || requiredLength > buffer.Length)
                    return false;
                return TryReadProcessSnapshot(buffer, address,
                    requiredLength == 0 ? buffer.Length : (int)requiredLength, out processes, executablePaths);
            }
            return false;
        }
    }

    internal static bool TryReadProcessSnapshot(byte[] buffer, IntPtr bufferAddress, int length,
        out ProcessSnapshot[] processes, ReadOnlySpan<string> executablePaths = default)
    {
        processes = [];
        if (bufferAddress == IntPtr.Zero || length < ProcessHeaderLength || length > buffer.Length)
            return false;
        ReadOnlySpan<byte> data = buffer.AsSpan(0, length);
        List<ProcessSnapshot>? result = null;
        var offset = 0;
        while (offset <= length - ProcessHeaderLength)
        {
            ref readonly var entry = ref MemoryMarshal.AsRef<SystemProcessInformationHeader>(data[offset..]);
            var processId = entry.UniqueProcessId.ToInt64();
            if (!TryReadUnicodeString(entry.ImageName, data, bufferAddress, out var imageName))
                return false;
            // 先在原始快照上匹配，避免为系统中所有无关进程创建字符串和记录。
            // 游戏必须有执行线程；快照克隆等零线程对象同样有 PID/映像路径，不能算作正在运行。
            // 不带游戏筛选条件的通用快照仍保留这些对象。
            if (processId > 0 && processId <= uint.MaxValue
                && (executablePaths.IsEmpty || entry.NumberOfThreads > 0)
                && MatchesExecutableName(imageName, executablePaths))
            {
                DateTime? startTime = null;
                if (entry.CreateTime > 0)
                {
                    try
                    {
                        startTime = DateTime.FromFileTimeUtc(entry.CreateTime);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        // 保留进程存在信息，不用无效创建时间计时，也不回退到打开进程句柄。
                    }
                }
                (result ??= []).Add(new((uint)processId, imageName.ToString(), startTime));
            }
            if (entry.NextEntryOffset == 0)
            {
                processes = result?.ToArray() ?? [];
                return true;
            }
            if (entry.NextEntryOffset < ProcessHeaderLength
                || entry.NextEntryOffset > length - offset - ProcessHeaderLength)
                return false;
            offset += (int)entry.NextEntryOffset;
        }
        return false;
    }

    private static bool MatchesExecutableName(ReadOnlySpan<char> imageName, ReadOnlySpan<string> executablePaths)
    {
        if (executablePaths.IsEmpty)
            return true;
        foreach (var path in executablePaths)
        {
            if (imageName.Equals(Path.GetFileName(path.AsSpan()), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>按 PID 查询 NT 完整路径；ProcessId 字段是 PID 值，不是进程句柄。</summary>
    internal static string? TryGetProcessImagePathById(uint processId)
    {
        lock (PathQueryLock)
            return TryQueryProcessImagePath(processId, out var path) ? path.ToString() : null;
    }

    internal static bool ProcessImagePathMatches(uint processId, ReadOnlySpan<string> paths)
    {
        lock (PathQueryLock)
        {
            if (!TryQueryProcessImagePath(processId, out var path))
                return false;
            foreach (var expected in paths)
            {
                if (path.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    // 调用方须持有 PathQueryLock，返回的 span 仅可在锁内使用。
    private static bool TryQueryProcessImagePath(uint processId, out ReadOnlySpan<char> path)
    {
        path = default;
        _pathBuffer ??= GC.AllocateUninitializedArray<char>(256, pinned: true);
        // 对照 System Informer phlib/nativeprocess.c: PhGetProcessImageFileNameByProcessId。
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var buffer = _pathBuffer;
            var address = Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0);
            var information = new SystemProcessIdInformationHeader
            {
                ProcessId = (IntPtr)processId,
                ImageName = new NativeUnicodeString { MaximumLength = (ushort)(buffer.Length * sizeof(char)), Buffer = address },
            };
            var status = NtQuerySystemInformation(SystemProcessIdInformation, ref information, ProcessIdHeaderLength, out _);
            if (IsBufferTooSmall(status))
            {
                // 此信息类通过 UNICODE_STRING.MaximumLength 返回所需字节数。
                var nextLength = Math.Max(buffer.Length * 2, (information.ImageName.MaximumLength + 1) / sizeof(char));
                if (buffer.Length == MaxPathBufferLength)
                    return false;
                _pathBuffer = GC.AllocateUninitializedArray<char>(Math.Min(nextLength, MaxPathBufferLength), pinned: true);
                continue;
            }
            return status >= 0 && TryReadUnicodeString(information.ImageName,
                MemoryMarshal.AsBytes(buffer.AsSpan()), address, out path) && !path.IsEmpty;
        }
        return false;
    }

    /// <summary>把配置的 DOS 路径映射为 NT 路径以便完整匹配，不打开游戏文件或进程。</summary>
    internal static string? TryGetNativePath(string path)
    {
        lock (PathQueryLock)
        {
            for (var attempt = 0; attempt < 8; attempt++)
            {
                if (path.StartsWith(@"\??\", StringComparison.Ordinal)
                    || path.StartsWith(@"\\?\", StringComparison.Ordinal))
                    path = path[4..];
                if (path.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
                    path = @"\\" + path[4..];
                if (path.StartsWith(@"\\", StringComparison.Ordinal))
                    return @"\Device\Mup" + path[1..];
                if (path.Length < 3 || path[1] != ':' || path[2] != '\\')
                    return null;
                if (!TryQueryDosDevice(path[..2], out var target))
                    return null;
                var devicePath = string.Concat(target, path.AsSpan(2));
                if (devicePath.StartsWith(@"\??\", StringComparison.Ordinal))
                {
                    // SUBST 盘符可指向另一盘符下的目录，继续解析并限制循环次数。
                    path = devicePath;
                    continue;
                }
                return devicePath;
            }
            return null;
        }
    }

    // 调用方须持有 PathQueryLock；映射每次重新查询，不缓存可能变化的盘符关系。
    private static bool TryQueryDosDevice(string drive, out ReadOnlySpan<char> target)
    {
        target = default;
        _pathBuffer ??= GC.AllocateUninitializedArray<char>(256, pinned: true);
        while (true)
        {
            var buffer = _pathBuffer;
            var result = QueryDosDevice(drive, Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0), buffer.Length);
            if (result != 0)
            {
                if (result > buffer.Length)
                    return false;
                var characters = buffer.AsSpan(0, (int)result);
                var terminator = characters.IndexOf('\0');
                if (terminator <= 0)
                    return false;
                target = characters[..terminator];
                return true;
            }
            if (Marshal.GetLastWin32Error() != 122 || buffer.Length == MaxPathBufferLength)
                return false;
            _pathBuffer = GC.AllocateUninitializedArray<char>(Math.Min(buffer.Length * 2, MaxPathBufferLength), pinned: true);
        }
    }

    private static bool TryReadUnicodeString(NativeUnicodeString value, ReadOnlySpan<byte> buffer,
        IntPtr bufferAddress, out ReadOnlySpan<char> text)
    {
        text = default;
        if (value.Length == 0)
            return true;
        var offset = value.Buffer.ToInt64() - bufferAddress.ToInt64();
        if ((value.Length & 1) != 0 || value.Length > value.MaximumLength
            || offset < 0 || offset > buffer.Length - value.Length)
            return false;
        text = MemoryMarshal.Cast<byte, char>(buffer.Slice((int)offset, value.Length));
        return true;
    }

    private static bool IsBufferTooSmall(int status) =>
        status is unchecked((int)0xC0000004) or unchecked((int)0xC0000023);

    private const int SystemProcessInformation = 5;
    private const int SystemProcessIdInformation = 88;

    // Windows 10/11：对照本地 System Informer aed25f60 的 phnt/include/ntexapi.h。
    // 只读取至 UniqueProcessId 的固定前缀，使用 NextEntryOffset 跳过线程数组/后续字段。
    // CreateTime 偏移 32，ImageName 偏移 56；UNICODE_STRING/HANDLE 使用调用方指针宽度。
    [StructLayout(LayoutKind.Sequential)]
    internal struct SystemProcessInformationHeader
    {
        public uint NextEntryOffset;
        public uint NumberOfThreads;
        public ulong WorkingSetPrivateSize;
        public uint HardFaultCount;
        public uint NumberOfThreadsHighWatermark;
        public ulong CycleTime;
        public long CreateTime;
        public long UserTime;
        public long KernelTime;
        public NativeUnicodeString ImageName;
        public int BasePriority;
        public IntPtr UniqueProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeUnicodeString
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SystemProcessIdInformationHeader
    {
        public IntPtr ProcessId;
        public NativeUnicodeString ImageName;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int systemInformationClass,
        IntPtr systemInformation,
        uint systemInformationLength,
        out uint returnLength
    );

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int systemInformationClass,
        ref SystemProcessIdInformationHeader systemInformation,
        uint systemInformationLength,
        out uint returnLength
    );

    [DllImport("kernel32.dll")]
    private static extern uint GetLogicalDrives();

    [DllImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, IntPtr targetPath, int maximumLength);

    [Flags]
    public enum ProcessAccessFlags : uint
    {
        QueryLimitedInformation = 0x00001000
    }

    [DllImport("psapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern uint GetModuleFileNameEx(IntPtr hProcess, IntPtr hModule, StringBuilder lpFilename, int nSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(ProcessAccessFlags dwDesiredAccess, bool bInheritHandle, uint dwProcessId);
}
