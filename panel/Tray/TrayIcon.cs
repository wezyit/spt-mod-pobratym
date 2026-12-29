using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Pobratym.Panel.Tray;

/// <param name="Run">Null for a line that only informs.</param>
public sealed record TrayItem(string Text, Action? Run = null, bool Main = false)
{
    public static readonly TrayItem Line = new("");
}

/// <summary>
/// An icon beside the Windows clock, with a menu. Made with Windows' own functions, because Windows Forms would
/// need a .NET package that SPT doesn't require.
/// </summary>
/// <param name="tip">Text shown when the mouse is over the icon.</param>
/// <param name="menu">Asked each time that the menu opens.</param>
/// <param name="open">What a click on the icon does.</param>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class TrayIcon(Func<string> tip, Func<IReadOnlyList<TrayItem>> menu, Action open) : IDisposable
{
    private const uint Destroy = 0x0002, Close = 0x0010, Timer = 0x0113, FromIcon = 0x8001;
    private const uint LeftUp = 0x0202, RightUp = 0x0205;
    private const uint Add = 0, Modify = 1, Delete = 2;
    private const uint HasMessage = 1, HasIcon = 2, HasTip = 4;

    private nint _window, _icon;
    private uint _taskbarCreated;
    private WindowProcedure? _kept;

    /// <returns>False when Windows doesn't give the icon, for example without a desktop.</returns>
    public bool Show()
    {
        var ready = new TaskCompletionSource<bool>();
        // Windows sends an icon's messages only to the thread that made its window
        var thread = new Thread(() => Live(ready)) { IsBackground = true, Name = "Tray" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Wait(TimeSpan.FromSeconds(10)) && ready.Task.Result;
    }

    public void Dispose()
    {
        if (_window != 0)
        {
            PostMessageW(_window, Close, 0, 0);
        }
    }

    private void Live(TaskCompletionSource<bool> ready)
    {
        try
        {
            _kept = Receive; // Windows calls it later: it must not be collected
            var type = new WindowClass { Size = (uint)Marshal.SizeOf<WindowClass>(), Procedure = Marshal.GetFunctionPointerForDelegate(_kept), Instance = GetModuleHandleW(null), Name = "PobratymTray" };
            if (RegisterClassExW(ref type) == 0)
            {
                throw new Win32Exception();
            }

            // Not a message-only window: those are not told when the taskbar restarts
            _window = CreateWindowExW(0, type.Name, "Pobratym", 0, 0, 0, 0, 0, 0, 0, type.Instance, 0);
            _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
            ExtractIconExW(Environment.ProcessPath ?? "", 0, 0, out _icon, 1);
            if (_window == 0 || !Tell(Add))
            {
                throw new Win32Exception();
            }

            SetTimer(_window, 1, 5000, 0);
            ready.SetResult(true);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Icona non disponibile: {e.Message}");
            ready.TrySetResult(false);
            return;
        }

        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            DispatchMessageW(ref message);
        }
    }

    private nint Receive(nint window, uint message, nint first, nint second)
    {
        try
        {
            if (message == FromIcon && (uint)second is LeftUp)
            {
                open();
            }
            else if (message == FromIcon && (uint)second is RightUp)
            {
                ShowMenu();
            }
            else if (message == Timer)
            {
                Tell(Modify);
            }
            else if (message == _taskbarCreated && message != 0)
            {
                Tell(Add);
            }
            else if (message == Destroy)
            {
                Tell(Delete);
                PostQuitMessage(0);
            }
        }
        catch (Exception e)
        {
            // An exception must not pass through Windows' own code
            Console.Error.WriteLine($"Icona: {e.Message}");
        }

        return DefWindowProcW(window, message, first, second);
    }

    private void ShowMenu()
    {
        var items = menu();
        var handle = CreatePopupMenu();
        try
        {
            for (var i = 0; i < items.Count; i++)
            {
                const uint separator = 0x800, disabled = 0x2;
                AppendMenuW(handle, items[i] == TrayItem.Line ? separator : items[i].Run is null ? disabled : 0, (nuint)(i + 1), items[i].Text.Replace("&", "&&"));
                if (items[i].Main)
                {
                    SetMenuDefaultItem(handle, (uint)(i + 1), 0);
                }
            }

            GetCursorPos(out var mouse);
            SetForegroundWindow(_window); // without it the menu stays open when the player clicks elsewhere
            const uint returnChoice = 0x100, rightButton = 0x2;
            var chosen = TrackPopupMenuEx(handle, returnChoice | rightButton, mouse.X, mouse.Y, _window, 0);
            if (chosen > 0)
            {
                items[chosen - 1].Run?.Invoke();
                Tell(Modify);
            }
        }
        finally
        {
            DestroyMenu(handle);
        }
    }

    private bool Tell(uint what)
    {
        var data = new IconData { Size = (uint)Marshal.SizeOf<IconData>(), Window = _window, Id = 1, Flags = HasMessage | HasIcon | HasTip, Message = FromIcon, Icon = _icon, Tip = tip() };
        return Shell_NotifyIconW(what, ref data);
    }

    private delegate nint WindowProcedure(nint window, uint message, nint first, nint second);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size, Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? Menu;
        public string Name;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Kind;
        public nint First, Second;
        public uint Time;
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        public int X, Y;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassExW(ref WindowClass type);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint extra, string type, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint window, uint message, nint first, nint second);
    [DllImport("user32")] private static extern int GetMessageW(out Message message, nint window, uint first, uint last);
    [DllImport("user32")] private static extern nint DispatchMessageW(ref Message message);
    [DllImport("user32")] private static extern bool PostMessageW(nint window, uint message, nint first, nint second);
    [DllImport("user32")] private static extern void PostQuitMessage(int code);
    [DllImport("user32")] private static extern nuint SetTimer(nint window, nuint id, uint milliseconds, nint procedure);
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nuint id, string text);
    [DllImport("user32")] private static extern bool SetMenuDefaultItem(nint menu, uint item, uint byPosition);
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32")] private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint area);
    [DllImport("user32")] private static extern bool GetCursorPos(out Position position);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint what, ref IconData data);
    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern uint ExtractIconExW(string file, int index, nint large, out nint small, uint count);
}
