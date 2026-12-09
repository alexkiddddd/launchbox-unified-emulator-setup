using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// The Model 2 Emulator stretches its picture to whatever it draws in: its own full screen and any window. Like
/// RetroBat, the plugin leaves it in a window (EMULATOR.INI AutoFull=0), takes away its frame and menu and gives it the
/// largest 4:3 area of the monitor, centred, with a black window right behind it for the bars at the sides. The game
/// window stays a top-level window, the active one, so the emulator keeps reading the keyboard; the taskbar is told it
/// is a full screen window so it stays hidden. The black window lives on its own thread until the emulator closes.
/// </summary>
internal static class Model2Window
{
    private static long emulator;

    /// <summary>Asks the emulator window to close (Esc).</summary>
    internal static void Close()
    {
        if (Interlocked.Read(ref emulator) is var window and not 0)
            PostMessageW(new IntPtr(window), WmClose, IntPtr.Zero, IntPtr.Zero);
    }

    internal static void RunBorderless(string executable, DateTime launchTime, Func<bool> isCurrent)
    {
        // Physical pixels, whatever the frontend's own DPI handling.
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        using var process = EmulatorInputSession.WaitForProcess(executable, launchTime, isCurrent);
        if (process is null)
            return;
        var window = IntPtr.Zero;
        var timeout = Environment.TickCount64 + 20000;
        while (window == IntPtr.Zero && isCurrent() && !process.HasExited && Environment.TickCount64 < timeout)
        {
            window = FindWindow(process.Id);
            if (window == IntPtr.Zero)
                Thread.Sleep(50);
        }
        if (window == IntPtr.Zero || !isCurrent() || process.HasExited)
            return;
        Interlocked.Exchange(ref emulator, window.ToInt64());
        try
        {
            ShowWithBars(process, window, isCurrent);
        }
        finally
        {
            Interlocked.Exchange(ref emulator, 0);
        }
    }

    private static void ShowWithBars(Process process, IntPtr window, Func<bool> isCurrent)
    {
        var monitor = MonitorFromWindow(window, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfoW(monitor, ref info))
            return;
        var screen = info.Monitor;
        int width = screen.Right - screen.Left, height = screen.Bottom - screen.Top;
        // The largest 4:3 area, centred.
        int gameWidth = Math.Min(width, height * 4 / 3), gameHeight = Math.Min(height, gameWidth * 3 / 4);
        int gameX = screen.Left + (width - gameWidth) / 2, gameY = screen.Top + (height - gameHeight) / 2;

        var backdrop = IntPtr.Zero;
        var fixes = 0;
        WndProc procedure = (hwnd, message, wParam, lParam) =>
        {
            if (message == WmTimer)
            {
                if (process.HasExited || !isCurrent() || !IsWindow(window))
                {
                    DestroyWindow(hwnd);
                    return IntPtr.Zero;
                }
                var moved = !GetWindowRect(window, out var now) || now.Left != gameX || now.Top != gameY
                    || now.Right - now.Left != gameWidth || now.Bottom - now.Top != gameHeight;
                var decorated = GetMenu(window) != IntPtr.Zero || (GetWindowLongW(window, GwlStyle) & (Caption | ThickFrame)) != 0;
                if (moved || decorated && fixes < 5)
                {
                    if (fixes++ < 5)
                        DiagnosticLog.Write($"Model 2: window put back ({now.Right - now.Left}x{now.Bottom - now.Top} at {now.Left},{now.Top}, "
                            + $"menu {(GetMenu(window) != IntPtr.Zero ? "back" : "gone")}, frame {(decorated ? "back" : "gone")}).");
                    Place(window, gameX, gameY, gameWidth, gameHeight);
                }
                // The black window stays right behind the game while the game is in front.
                if (GetForegroundWindow() == window && GetWindow(window, NextWindow) != hwnd)
                    SetWindowPos(hwnd, window, 0, 0, 0, 0, NoMove | NoSize | NoActivate);
                return IntPtr.Zero;
            }
            if (message == WmMouseActivate)
                return new IntPtr(MaNoActivate);
            if (message == WmDestroy)
            {
                PostQuitMessage(0);
                return IntPtr.Zero;
            }
            return DefWindowProcW(hwnd, message, wParam, lParam);
        };
        // A class of its own each time: its window procedure belongs to this game.
        var className = "UnifiedEmulatorSetupModel2Bars" + Environment.TickCount64;
        var windowClass = new WndClassEx
        {
            Size = Marshal.SizeOf<WndClassEx>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(procedure),
            Instance = GetModuleHandleW(null),
            Background = GetStockObject(BlackBrush),
            ClassName = className
        };
        if (RegisterClassExW(ref windowClass) == 0)
            return;
        // Never active and not on the taskbar: only the bars behind the game.
        backdrop = CreateWindowExW(NoActivateEx | ToolWindow, className, "", Popup,
            screen.Left, screen.Top, width, height, IntPtr.Zero, IntPtr.Zero, windowClass.Instance, IntPtr.Zero);
        if (backdrop == IntPtr.Zero)
        {
            UnregisterClassW(className, windowClass.Instance);
            return;
        }
        Place(window, gameX, gameY, gameWidth, gameHeight);
        SetWindowPos(backdrop, window, 0, 0, 0, 0, NoMove | NoSize | NoActivate | ShowWindow);
        SetForegroundWindow(window);
        MarkFullScreen(window);
        SetTimer(backdrop, (UIntPtr)1, 250, IntPtr.Zero);
        DiagnosticLog.Write($"Model 2: 4:3 picture {gameWidth}x{gameHeight} centred on the {width}x{height} monitor.");

        while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
        UnregisterClassW(className, windowClass.Instance);
        GC.KeepAlive(procedure);
    }

    private static void Place(IntPtr window, int x, int y, int width, int height)
    {
        SetMenu(window, IntPtr.Zero);
        var style = GetWindowLongW(window, GwlStyle) & ~(Caption | ThickFrame | SysMenu | MinimizeBox | MaximizeBox);
        SetWindowLongW(window, GwlStyle, style);
        SetWindowLongW(window, GwlExStyle, GetWindowLongW(window, GwlExStyle) & ~(ClientEdge | WindowEdge));
        SetWindowPos(window, IntPtr.Zero, x, y, width, height, FrameChanged | ShowWindow | NoZOrder);
    }

    /// <summary>Tells the taskbar the game is a full screen window, so it hides while the game is active.</summary>
    private static void MarkFullScreen(IntPtr window)
    {
        try
        {
            var taskbar = (ITaskbarList2)new TaskbarList();
            taskbar.HrInit();
            taskbar.MarkFullscreenWindow(window, true);
            Marshal.ReleaseComObject(taskbar);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            DiagnosticLog.Write($"Model 2: the taskbar did not take the full screen mark: {ex.Message}");
        }
    }

    [ComImport, Guid("602D4995-B13A-429b-A66E-1935E44F4317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList2
    {
        void HrInit();
        void AddTab(IntPtr window);
        void DeleteTab(IntPtr window);
        void ActivateTab(IntPtr window);
        void SetActiveAlt(IntPtr window);
        void MarkFullscreenWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool fullScreen);
    }

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
    private class TaskbarList
    {
    }

    /// <summary>The emulator's main window (class MYWIN) in this process.</summary>
    private static IntPtr FindWindow(int processId)
    {
        var found = IntPtr.Zero;
        var name = new StringBuilder(64);
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner != processId)
                return true;
            name.Clear();
            GetClassNameW(window, name, name.Capacity);
            if (name.ToString() != "MYWIN")
                return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private const int GwlStyle = -16, GwlExStyle = -20;
    private const int Caption = 0x00C00000, ThickFrame = 0x00040000, SysMenu = 0x00080000, MinimizeBox = 0x00020000, MaximizeBox = 0x00010000;
    private const int ClientEdge = 0x00000200, WindowEdge = 0x00000100;
    private const uint Popup = 0x80000000;
    private const uint FrameChanged = 0x0020, ShowWindow = 0x0040, NoZOrder = 0x0004, NoMove = 0x0002, NoSize = 0x0001;
    private const uint MonitorDefaultToNearest = 2;
    private const uint WmMouseActivate = 0x0021, NoActivate = 0x0010, NoActivateEx = 0x08000000, ToolWindow = 0x00000080;
    private const int MaNoActivate = 3;
    private const uint NextWindow = 2;
    private const uint WmDestroy = 0x0002, WmClose = 0x0010, WmTimer = 0x0113;
    private const int BlackBrush = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public int Size;
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Window;
        public uint Message;
        public IntPtr WParam, LParam;
        public uint Time;
        public int X, Y;
    }

    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr data);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(IntPtr window, int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int SetWindowLongW(IntPtr window, int index, int value);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetMenu(IntPtr window, IntPtr menu);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetMenu(IntPtr window);




    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetWindow(IntPtr window, uint command);


    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WndClassEx windowClass);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y,
        int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern UIntPtr SetTimer(IntPtr window, UIntPtr id, uint elapse, IntPtr procedure);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetMessageW(out Msg message, IntPtr window, uint min, uint max);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr DispatchMessageW(ref Msg message);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(string className, IntPtr instance);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);


    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern IntPtr GetStockObject(int index);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? module);
}
