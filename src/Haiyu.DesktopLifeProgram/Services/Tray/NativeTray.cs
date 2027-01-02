using System.Runtime.InteropServices;

namespace Haiyu.DesktopLifeProgram.Services.Tray;

// 隐藏顶层窗口用于在 Explorer 重启后接收 TaskbarCreated 广播并重建托盘图标。
internal sealed unsafe class NativeTray
{
    private const uint Callback = 0x8001;
    private const uint UpdateTipMsg = 0x8002;
    private const string User = "user32.dll";
    private Thread? thread;
    private nint window;
    private uint restart;
    private IconData icon;
    private Action<int>? action;
    private WindowProc? callback;
    private string? _pendingTip;
    private readonly ManualResetEventSlim ready = new();

    public void Start(Action<int> handler)
    {
        action = handler;
        thread = new Thread(Run) { IsBackground = true, Name = "Haiyu tray" };
        if (OperatingSystem.IsWindows())
            thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(5000) || window == 0) throw new InvalidOperationException("Tray window unavailable");
    }

    public void UpdateTooltip(string text)
    {
        Volatile.Write(ref _pendingTip, text);
        if (window != 0)
            PostMessageW(window, UpdateTipMsg, 0, 0);
    }

    public void Stop()
    {
        if (window != 0) PostMessageW(window, 0x10, 0, 0);
        thread?.Join(2000);
    }

    private void Run()
    {
        callback = Dispatch;
        const string name = "Haiyu.DesktopLife.Tray";
        restart = RegisterWindowMessageW("TaskbarCreated");
        var module = GetModuleHandleW(null);
        fixed (char* className = name)
        {
            var wc = new WindowClass { Procedure = Marshal.GetFunctionPointerForDelegate(callback),
                Module = module, Name = (nint)className };
            if (RegisterClassW(ref wc) != 0)
                window = CreateWindowExW(0, name, name, 0, 0, 0, 0, 0, 0, 0, module, 0);
        }
        if (window == 0) { ready.Set(); return; }
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Assets", "appLogo.ico"));
        var handle = LoadImageW(0, path, 1, 0, 0, 0x50);
        icon = new IconData { Size = (uint)sizeof(IconData), Window = window, Id = 1,
            Flags = 7, Message = Callback, Icon = handle != 0 ? handle : LoadIconW(0, 32512) };
        fixed (char* tip = icon.Tip) "Haiyu".AsSpan().CopyTo(new Span<char>(tip, 128));
        Shell_NotifyIconW(0, ref icon);
        ready.Set();
        while (GetMessageW(out var message, 0, 0, 0) > 0) DispatchMessageW(ref message);
        Shell_NotifyIconW(2, ref icon);
        if (handle != 0) DestroyIcon(handle);
        DestroyWindow(window);
        window = 0;
    }

    private nint Dispatch(nint hwnd, uint msg, nint w, nint l)
    {
        try
        {
            if (msg == 0x10) { PostQuitMessage(0); return 0; }
            if (msg == UpdateTipMsg)
            {
                var nextTip = Volatile.Read(ref _pendingTip) ?? "Haiyu";
                fixed (char* tip = icon.Tip)
                {
                    var buffer = new Span<char>(tip, 128);
                    buffer.Clear();
                    var slice = nextTip.Length > 127 ? nextTip.AsSpan(0, 127) : nextTip.AsSpan();
                    slice.CopyTo(buffer);
                }
                Shell_NotifyIconW(1, ref icon);
                return 0;
            }
            if (msg == restart && restart != 0) Shell_NotifyIconW(0, ref icon);
            if (msg == Callback && l == 0x203) action?.Invoke(1);
            if (msg == Callback && l == 0x205)
            {
                var menu = CreatePopupMenu();
                try
                {
                    AppendMenuW(menu, 0, 1, "显示主界面");
                    AppendMenuW(menu, 0, 2, "退出主窗口");
                    AppendMenuW(menu, 0, 3, "退出整个 Haiyu");
                    GetCursorPos(out var point);
                    SetForegroundWindow(hwnd);
                    var id = TrackPopupMenu(menu, 0x102, point.X, point.Y, 0, hwnd, 0);
                    if (id != 0) action?.Invoke(id);
                }
                finally { DestroyMenu(menu); }
            }
        }
        catch (Exception e) { Console.Error.WriteLine(e.GetType().Name); }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    private delegate nint WindowProc(nint hwnd, uint msg, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public nint Window; public uint Id; public nint W,L; public uint Time; public Point Pt; public uint Private; }
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Module, Icon, Cursor, Background, Menu, Name;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        public fixed char Tip[128];
        public uint State, Mask;
        public fixed char Info[256];
        public uint Version;
        public fixed char Title[64];
        public uint InfoFlags;
        public Guid Guid;
        public nint Balloon;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern nint GetModuleHandleW(string? name);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconW(uint op, ref IconData data);
    [DllImport(User)] static extern ushort RegisterClassW(ref WindowClass c);
    [DllImport(User, CharSet=CharSet.Unicode)] static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport(User, CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport(User, CharSet=CharSet.Unicode)] static extern nint LoadImageW(nint module,string path,uint type,int w,int h,uint flags);
    [DllImport(User)] static extern nint LoadIconW(nint module,nint id);
    [DllImport(User)] static extern int GetMessageW(out Message m,nint w,uint min,uint max);
    [DllImport(User)] static extern nint DispatchMessageW(ref Message m);
    [DllImport(User)] static extern nint DefWindowProcW(nint h,uint msg,nint w,nint l);
    [DllImport(User)] static extern int PostMessageW(nint h,uint msg,nint w,nint l);
    [DllImport(User)] static extern void PostQuitMessage(int code);
    [DllImport(User)] static extern int DestroyWindow(nint h);
    [DllImport(User)] static extern int DestroyIcon(nint h);
    [DllImport(User)] static extern nint CreatePopupMenu();
    [DllImport(User, CharSet=CharSet.Unicode)] static extern int AppendMenuW(nint h,uint flags,nint id,string name);
    [DllImport(User)] static extern int TrackPopupMenu(nint h,uint flags,int x,int y,int reserved,nint w,nint rect);
    [DllImport(User)] static extern int GetCursorPos(out Point pt);
    [DllImport(User)] static extern int SetForegroundWindow(nint h);
    [DllImport(User)] static extern int DestroyMenu(nint h);
}
