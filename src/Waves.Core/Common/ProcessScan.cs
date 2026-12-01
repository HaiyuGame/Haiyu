namespace Waves.Core.Common;

/// <summary>
/// 进程监控与扫描
/// </summary>
public static class ProcessScan
{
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
            if (hSnapshot == IntPtr.Zero)
                return false;

            PROCESSENTRY32W lppe = new PROCESSENTRY32W
            {
                dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W))
            };

            if (!Process32FirstW(hSnapshot, ref lppe))
                return false;

            do
            {
                filePath = GetProcessPath(lppe.th32ProcessID) ?? "";
                if(lppe.szExeFile == exeName && pid == lppe.th32ProcessID)
                {
                    contained = true;
                    ppid = lppe.th32ParentProcessID;
                    return true;
                }
            }
            while (Process32NextW(hSnapshot, ref lppe));

            return true;
        }
        finally
        {
            if (hSnapshot != IntPtr.Zero)
                CloseHandle(hSnapshot);
        }
    }

    public static string GetProcessPath(uint processId)
    {
        IntPtr hProcess = IntPtr.Zero;
        try
        {
            hProcess = OpenProcess(ProcessAccessFlags.QueryLimitedInformation, false, processId);
            if (hProcess == IntPtr.Zero)
                return null;
            StringBuilder pathBuilder = new StringBuilder(260);
            uint result = GetModuleFileNameEx(hProcess, IntPtr.Zero, pathBuilder, pathBuilder.Capacity);
            if (result > 0)
                return pathBuilder.ToString();
            return null;
        }
        finally
        {
            if (hProcess != IntPtr.Zero)
                CloseHandle(hProcess);
        }
    }

    /// <summary>
    /// 使用 QueryFullProcessImageName 获取完整进程路径，适用于较长路径和管理员游戏进程。
    /// 无法查询时返回 null，调用方不得退回仅按进程名匹配。
    /// </summary>
    public static string? TryGetProcessPath(uint processId)
    {
        var handle = OpenProcess(ProcessAccessFlags.QueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero)
            return null;
        try
        {
            var path = new StringBuilder(32768);
            var length = path.Capacity;
            if (QueryFullProcessImageName(handle, 0, path, ref length))
                return path.ToString();
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // 进程可能在读取路径期间退出，或拒绝查询权限；调用方应跳过无法确认的进程。
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint flags, StringBuilder path, ref int size);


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

    internal static bool TryGetProcessSnapshot(out ProcessSnapshot[] processes)
    {
        processes = [];
        const int maxBufferLength = 64 * 1024 * 1024;
        var bufferLength = 1024 * 1024;
        // 对照 System Informer phlib/native.c: PhEnumProcessesEx，处理两种缓冲区不足状态。
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(bufferLength);
            try
            {
                var status = NtQuerySystemInformation(SystemProcessInformation, buffer, (uint)bufferLength, out var requiredLength);
                if (IsBufferTooSmall(status))
                {
                    var nextLength = Math.Max((long)bufferLength * 2, requiredLength);
                    if (nextLength > maxBufferLength)
                        return false;
                    bufferLength = (int)nextLength;
                    continue;
                }
                if (status < 0 || requiredLength > bufferLength)
                    return false;
                return TryReadProcessSnapshot(buffer,
                    requiredLength == 0 ? bufferLength : (int)requiredLength, out processes);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return false;
    }

    internal static bool TryReadProcessSnapshot(IntPtr buffer, int length, out ProcessSnapshot[] processes)
    {
        processes = [];
        var result = new List<ProcessSnapshot>();
        var headerLength = Marshal.SizeOf<SystemProcessInformationHeader>();
        if (buffer == IntPtr.Zero || length < headerLength)
            return false;
        var offset = 0;
        while (offset <= length - headerLength)
        {
            var entry = Marshal.PtrToStructure<SystemProcessInformationHeader>(IntPtr.Add(buffer, offset));
            var processId = entry.UniqueProcessId.ToInt64();
            var imageName = ReadUnicodeString(entry.ImageName, buffer, length);
            if (imageName == null)
                return false;
            if (processId > 0 && processId <= uint.MaxValue)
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
                result.Add(new((uint)processId, imageName, startTime));
            }
            if (entry.NextEntryOffset == 0)
            {
                processes = result.ToArray();
                return true;
            }
            if (entry.NextEntryOffset < headerLength
                || entry.NextEntryOffset > length - offset - headerLength)
                return false;
            offset += (int)entry.NextEntryOffset;
        }
        return false;
    }

    /// <summary>按 PID 查询 NT 完整路径；ProcessId 字段是 PID 值，不是进程句柄。</summary>
    internal static string? TryGetProcessImagePathById(uint processId)
    {
        var bufferLength = 512;
        // 对照 System Informer phlib/nativeprocess.c: PhGetProcessImageFileNameByProcessId。
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(bufferLength);
            try
            {
                var information = new SystemProcessIdInformationHeader
                {
                    ProcessId = (IntPtr)processId,
                    ImageName = new NativeUnicodeString { MaximumLength = (ushort)bufferLength, Buffer = buffer },
                };
                var status = NtQuerySystemInformation(SystemProcessIdInformation, ref information,
                    (uint)Marshal.SizeOf<SystemProcessIdInformationHeader>(), out _);
                if (IsBufferTooSmall(status))
                {
                    // 此信息类通过 UNICODE_STRING.MaximumLength 返回所需长度。
                    var nextLength = Math.Max(bufferLength * 2, information.ImageName.MaximumLength);
                    if (nextLength > ushort.MaxValue)
                        return null;
                    bufferLength = nextLength;
                    continue;
                }
                if (status < 0)
                    return null;
                var imageName = ReadUnicodeString(information.ImageName, buffer, bufferLength);
                return string.IsNullOrEmpty(imageName) ? null : imageName;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return null;
    }

    /// <summary>把配置的 DOS 路径映射为 NT 路径以便完整匹配，不打开游戏文件或进程。</summary>
    internal static string? TryGetNativePath(string path)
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
            var target = new StringBuilder(32768);
            if (QueryDosDevice(path[..2], target, target.Capacity) == 0)
                return null;
            var devicePath = target.ToString() + path[2..];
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

    private static string? ReadUnicodeString(NativeUnicodeString value, IntPtr buffer, int bufferLength)
    {
        if (value.Length == 0)
            return string.Empty;
        var offset = value.Buffer.ToInt64() - buffer.ToInt64();
        if ((value.Length & 1) != 0 || value.Length > value.MaximumLength
            || offset < 0 || offset > bufferLength - value.Length)
            return null;
        return Marshal.PtrToStringUni(value.Buffer, value.Length / sizeof(char));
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

    [DllImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, StringBuilder targetPath, int maximumLength);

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
