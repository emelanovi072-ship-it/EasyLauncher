using System.Runtime.InteropServices;

namespace Launcher;

public sealed class TrayHost : IDisposable
{
    const uint NimAdd = 0;
    const uint NimModify = 1;
    const uint NimDelete = 2;
    const uint NifMessage = 0x1;
    const uint NifIcon = 0x2;
    const uint NifTip = 0x4;
    const uint NifInfo = 0x10;
    const uint NiifError = 0x3;
    const uint WmLButtonUp = 0x0202;
    const uint WmRButtonUp = 0x0205;
    const uint WmNull = 0x0000;
    const uint TrayMessage = 0x8000 + 1;
    const uint MfString = 0;
    const uint TpmRightButton = 0x0002;
    const uint TpmReturnCmd = 0x0100;
    const uint TpmNoNotify = 0x0080;
    const int WsPopup = unchecked((int)0x80000000);
    const int WsExToolWindow = 0x00000080;
    const int WsExNoActivate = 0x08000000;

    static readonly WndProc Proc = WindowProc;
    static readonly Dictionary<uint, Entry> Live = [];
    static IntPtr _hwnd;
    static uint _nextId = 1;
    static TrayHost? _current;

    readonly Entry _main;
    readonly Dictionary<Guid, Entry> _apps = [];
    bool _disposed;

    public TrayHost()
    {
        EnsureWindow();
        _current = this;
        _main = Add(Icons.TrayIcon(Environment.ProcessPath), "EasyLauncher");
    }

    public void Rebuild(IReadOnlyList<PinnedApp> apps)
    {
        foreach (var entry in _apps.Values)
            Remove(entry);
        _apps.Clear();

        foreach (var app in apps)
        {
            var pinned = app;
            try
            {
                var entry = Add(Icons.TrayIcon(pinned.Path), string.IsNullOrWhiteSpace(pinned.Name) ? pinned.Path : pinned.Name);
                entry.App = pinned;
                _apps[pinned.Id] = entry;
            }
            catch (Exception ex)
            {
                Notify(pinned.Name, ex.Message);
            }
        }
    }

    public void Notify(string title, string message)
    {
        if (_main.Id == 0)
            return;
        var data = Data(_main);
        data.flags = NifInfo;
        data.infoTitle = Cut(title, 63);
        data.info = Cut(message, 255);
        data.infoFlags = NiifError;
        Shell_NotifyIcon(NimModify, ref data);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var entry in _apps.Values)
            Remove(entry);
        _apps.Clear();
        Remove(_main);
        if (ReferenceEquals(_current, this))
            _current = null;
    }

    static void EnsureWindow()
    {
        if (_hwnd != IntPtr.Zero)
            return;

        var instance = GetModuleHandle(null);
        var wc = new WndClass
        {
            proc = Proc,
            instance = instance,
            className = "LauncherTray",
        };
        if (RegisterClass(ref wc) == 0 && Marshal.GetLastWin32Error() != 1410)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());

        _hwnd = CreateWindowEx(WsExToolWindow | WsExNoActivate, "LauncherTray", "", WsPopup, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    static Entry Add(System.Drawing.Icon icon, string tip)
    {
        var entry = new Entry { Id = _nextId++, Icon = icon, Tip = tip };
        Live[entry.Id] = entry;
        var data = Data(entry);
        if (!Shell_NotifyIcon(NimAdd, ref data))
        {
            Live.Remove(entry.Id);
            icon.Dispose();
            throw new InvalidOperationException("Не удалось добавить иконку в трей.");
        }
        return entry;
    }

    static void Remove(Entry entry)
    {
        if (entry.Id == 0)
            return;
        var data = Data(entry);
        Shell_NotifyIcon(NimDelete, ref data);
        Live.Remove(entry.Id);
        entry.Icon?.Dispose();
        entry.Icon = null;
        entry.Id = 0;
    }

    static NotifyData Data(Entry entry)
    {
        var data = new NotifyData
        {
            size = Marshal.SizeOf<NotifyData>(),
            hwnd = _hwnd,
            id = entry.Id,
            flags = NifMessage | NifIcon | NifTip,
            callback = TrayMessage,
            icon = entry.Icon?.Handle ?? IntPtr.Zero,
            tip = Cut(entry.Tip, 127),
        };
        return data;
    }

    static string Cut(string? value, int max)
    {
        var text = value ?? "";
        return text.Length <= max ? text : text[..max];
    }

    static IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == TrayMessage)
                OnTray((uint)wParam, unchecked((uint)lParam.ToInt32()));
        }
        catch (Exception ex)
        {
            _current?.Notify("EasyLauncher", ex.Message);
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    static void OnTray(uint id, uint mouse)
    {
        if (!Live.TryGetValue(id, out var entry) || _current == null)
            return;
        if (mouse == WmLButtonUp)
        {
            if (entry.App == null)
                App.Window?.ShowFromTray();
            else
                _current.SafeLaunch(entry.App);
            return;
        }
        if (mouse != WmRButtonUp)
            return;

        var menu = CreatePopupMenu();
        try
        {
            if (entry.App == null)
            {
                AppendMenu(menu, MfString, 1, "Открыть");
                AppendMenu(menu, MfString, 2, "Выход");
            }
            else
            {
                AppendMenu(menu, MfString, 1, "Запустить");
                AppendMenu(menu, MfString, 2, "Изменить");
                AppendMenu(menu, MfString, 3, "Удалить");
            }

            GetCursorPos(out var point);
            SetForegroundWindow(_hwnd);
            var cmd = TrackPopupMenu(menu, TpmRightButton | TpmReturnCmd | TpmNoNotify, point.X, point.Y, 0, _hwnd, IntPtr.Zero);
            PostMessage(_hwnd, WmNull, IntPtr.Zero, IntPtr.Zero);
            Dispatch(entry, cmd);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    static void Dispatch(Entry entry, nuint cmd)
    {
        var host = _current;
        if (host == null)
            return;
        if (entry.App == null)
        {
            if (cmd == 1)
                App.Window?.ShowFromTray();
            else if (cmd == 2)
                App.Window?.ExitApp();
            return;
        }

        if (cmd == 1)
            host.SafeLaunch(entry.App);
        else if (cmd == 2)
            _ = EditAsync(entry.App);
        else if (cmd == 3)
            _ = DeleteAsync(entry.App);
    }

    void SafeLaunch(PinnedApp app)
    {
        try
        {
            Launch.Start(app.Path, app.Arguments, app.WorkingDirectory, app.RunAsAdmin);
        }
        catch (Exception ex)
        {
            Notify(app.Name, ex.Message);
        }
    }

    static async Task EditAsync(PinnedApp app)
    {
        try
        {
            if (App.Window != null)
                await App.Window.EditAsync(app);
        }
        catch (Exception ex)
        {
            _current?.Notify(app.Name, ex.Message);
        }
    }

    static async Task DeleteAsync(PinnedApp app)
    {
        try
        {
            if (App.Window != null)
                await App.Window.DeleteAsync(app);
        }
        catch (Exception ex)
        {
            _current?.Notify(app.Name, ex.Message);
        }
    }

    sealed class Entry
    {
        public uint Id;
        public System.Drawing.Icon? Icon;
        public string Tip = "";
        public PinnedApp? App;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WndClass
    {
        public uint style;
        public WndProc proc;
        public int clsExtra;
        public int wndExtra;
        public IntPtr instance;
        public IntPtr icon;
        public IntPtr cursor;
        public IntPtr background;
        public string? menuName;
        public string className;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NotifyData
    {
        public int size;
        public IntPtr hwnd;
        public uint id;
        public uint flags;
        public uint callback;
        public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string tip;
        public int state;
        public int stateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string info;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string infoTitle;
        public uint infoFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern ushort RegisterClass(ref WndClass wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string text);

    [DllImport("user32.dll")]
    static extern nuint TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr hwnd, IntPtr rect);

    [DllImport("user32.dll")]
    static extern bool DestroyMenu(IntPtr menu);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern bool Shell_NotifyIcon(uint message, ref NotifyData data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? name);
}
