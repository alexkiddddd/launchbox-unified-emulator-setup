using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnifiedEmulatorSetup.Core;

/// <summary>
/// Lengthens touchpad taps while the emulator is in front (see <see cref="TapClick"/>). A low-level mouse hook sees them;
/// RetroArch reads the mouse below the hook, so holding the "up" back is not enough and the button is pressed again.
/// </summary>
internal static class TapClicks
{
    private const int LowLevelMouse = 14, LeftDown = 0x201, LeftUp = 0x202, RightDown = 0x204, RightUp = 0x205, SwapButton = 23;
    private const uint Quit = 0x0012;
    private static readonly nuint Mark = 0x55455354;

    internal static int Run(int emulatorId, Action<string> write)
    {
        using var emulator = Process.GetProcessById(emulatorId);
        var left = new TapClick();
        var right = new TapClick();
        var taps = 0;
        using var pending = new BlockingCollection<bool?>();
        // Sent from a thread of its own: the hook must answer at once.
        var sender = new Thread(() =>
        {
            foreach (var button in pending.GetConsumingEnumerable())
            {
                if (button is not { } isLeft)
                {
                    mouse_event(GetSystemMetrics(SwapButton) >= 0 ? 0x0001u : 0, 0, 0, 0, Mark); // moves by nothing
                    continue;
                }
                Send(isLeft, down: true);
                Thread.Sleep(TapClick.HoldMilliseconds);
                Send(isLeft, down: false);
            }
        }) { IsBackground = true };
        HookProcedure procedure = (code, message, data) =>
        {
            var isLeft = message is LeftDown or LeftUp;
            if (code >= 0 && (isLeft || message is RightDown or RightUp))
            {
                var ours = Marshal.PtrToStructure<MouseEvent>(data).ExtraInfo == Mark;
                var step = (isLeft ? left : right).Update(message is LeftDown or RightDown, ours,
                    ours || Keyboard.OwnsForeground(emulatorId), Environment.TickCount64);
                if (step == TapClick.Step.PressAgain)
                {
                    taps++;
                    pending.Add(isLeft);
                }
                if (step != TapClick.Step.Pass)
                    return 1;
            }
            return CallNextHookEx(0, code, message, data);
        };
        var hook = SetWindowsHookExW(LowLevelMouse, procedure, GetModuleHandleW(null), 0);
        if (hook == 0)
        {
            write($"Touchpad taps: no mouse hook ({new Win32Exception(Marshal.GetLastPInvokeError()).Message}).");
            return 1;
        }
        write($"Touchpad taps: watching pid {emulatorId}.");
        sender.Start();
        // Once through all of it now: the first use of .NET code is slow, and a gap between the tap and the press after
        // it would be a second click in the game.
        var trial = new TapClick();
        trial.Update(true, false, Keyboard.OwnsForeground(emulatorId), 0);
        trial.Update(false, false, true, 0);
        var example = Marshal.AllocHGlobal(Marshal.SizeOf<MouseEvent>());
        Marshal.StructureToPtr(new MouseEvent { ExtraInfo = Mark }, example, false);
        procedure(0, LeftDown, example);
        Marshal.FreeHGlobal(example);
        System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(typeof(TapClicks).GetMethod(nameof(Send),
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.MethodHandle);
        pending.Add(null);
        var thread = GetCurrentThreadId();
        new Thread(() =>
        {
            emulator.WaitForExit();
            PostThreadMessageW(thread, Quit, 0, 0);
        }) { IsBackground = true }.Start();
        // The hook is called through this loop. A message queue exists by now: setting the hook made it.
        while (GetMessageW(out _, 0, 0, 0) > 0) { }
        pending.CompleteAdding();
        sender.Join(1000); // a button pressed again is let go
        UnhookWindowsHookEx(hook);
        GC.KeepAlive(procedure);
        write($"Touchpad taps: {taps} lengthened.");
        return 0;
    }

    /// <summary>The button as Windows names it: with the buttons swapped, the main one is the right one.</summary>
    private static void Send(bool isLeft, bool down)
    {
        var physicalLeft = isLeft == (GetSystemMetrics(SwapButton) == 0);
        mouse_event(physicalLeft ? down ? 0x0002u : 0x0004u : down ? 0x0008u : 0x0010u, 0, 0, 0, Mark);
    }

    private delegate nint HookProcedure(int code, nint message, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseEvent
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint First, Second;
        public uint Time;
        public int X, Y;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint SetWindowsHookExW(int kind, HookProcedure procedure, nint module, uint thread);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetMessageW(out Message message, nint window, uint first, uint last);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessageW(uint thread, uint message, nint first, nint second);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extraInfo);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? name);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetCurrentThreadId();
}
