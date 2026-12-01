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


    /// <summary>
    /// 使用 NtQuerySystemInformation(SystemProcessInformation) 获取进程创建时间（UTC）。
    /// 无法查询或枚举期间已经退出的进程不包含在结果中。
    /// </summary>
    public static IReadOnlyDictionary<uint, DateTime> TryGetProcessStartTimes(
        IReadOnlyCollection<uint> processIds
    )
    {
        var result = new Dictionary<uint, DateTime>();
        if (processIds.Count == 0)
            return result;

        var targetIds = processIds.ToHashSet();
        const int maxBufferLength = 64 * 1024 * 1024;
        var bufferLength = 1024 * 1024;
        var headerLength = Marshal.SizeOf<SystemProcessInformationHeader>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(bufferLength);
            try
            {
                var status = NtQuerySystemInformation(5, buffer, (uint)bufferLength, out var requiredLength);
                if (status == unchecked((int)0xC0000004)) // STATUS_INFO_LENGTH_MISMATCH
                {
                    var nextLength = Math.Max((long)bufferLength * 2, requiredLength);
                    if (nextLength > maxBufferLength)
                        return result;
                    bufferLength = (int)nextLength;
                    continue;
                }
                if (status < 0 || requiredLength > bufferLength)
                    return result;

                var availableLength = requiredLength == 0 ? bufferLength : (int)requiredLength;
                var offset = 0;
                while (offset <= availableLength - headerLength)
                {
                    var entry = Marshal.PtrToStructure<SystemProcessInformationHeader>(IntPtr.Add(buffer, offset));
                    var processId = entry.UniqueProcessId.ToInt64();
                    if (processId > 0 && processId <= uint.MaxValue
                        && targetIds.Contains((uint)processId) && entry.CreateTime > 0)
                    {
                        try
                        {
                            result[(uint)processId] = DateTime.FromFileTimeUtc(entry.CreateTime);
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            // NT 结构若发生变化，不能把无效的时间用于游玩时长统计。
                        }
                    }
                    if (entry.NextEntryOffset < headerLength
                        || entry.NextEntryOffset > availableLength - offset - headerLength)
                        break;
                    offset += (int)entry.NextEntryOffset;
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return result;
    }

    // SYSTEM_PROCESS_INFORMATION 的固定前缀；顺序布局同时适配 32/64 位指针及对齐。
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemProcessInformationHeader
    {
        public uint NextEntryOffset;
        public uint NumberOfThreads;
        public long WorkingSetPrivateSize;
        public uint HardFaultCount;
        public uint NumberOfThreadsHighWatermark;
        public ulong CycleTime;
        public long CreateTime;
        public long UserTime;
        public long KernelTime;
        public ushort ImageNameLength;
        public ushort ImageNameMaximumLength;
        public IntPtr ImageNameBuffer;
        public int BasePriority;
        public IntPtr UniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(
        int systemInformationClass,
        IntPtr systemInformation,
        uint systemInformationLength,
        out uint returnLength
    );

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
