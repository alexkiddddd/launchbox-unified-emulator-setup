using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnifiedEmulatorSetup.Core;

namespace UnifiedEmulatorSetup.LaunchBox;

internal static class EmulatorInputSession
{
    private const uint F13 = 0x7C;
    private const uint Alt = 0x12;
    private const uint Keyboard = 1;
    private const uint ExtendedKey = 0x0001;
    private const uint KeyUp = 0x0002;
    private const uint ScanCode = 0x0008;

    internal static async Task RunAsync(string executable, int slot, DateTime launchTime, bool supermodel, Func<bool> isCurrent)
    {
        try
        {
            var timeout = Environment.TickCount64 + 15000;
            while (isCurrent() && Environment.TickCount64 < timeout)
            {
                using var process = FindNewProcess(executable, launchTime);
                if (process is not null)
                {
                    await WatchAsync(process, slot, supermodel, isCurrent).ConfigureAwait(false);
                    return;
                }
                await Task.Delay(75).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or DllNotFoundException
            or EntryPointNotFoundException)
        {
            Trace.TraceWarning("Unified Emulator Setup could not observe emulator input: {0}", ex.Message);
        }
    }

    /// <summary>
    /// For emulators whose Esc only leaves full screen (the Model 2 Emulator): Esc pressed while the game is in front
    /// closes it the way its window's close button does, and so does Back + Start on a pad, as with the other emulators.
    /// </summary>
    /// <param name="sdlPadHelper">The plugin folder: its pad helper watches the pads only SDL reads (Switch mode) too.</param>
    /// <param name="testHold">Arcade games: Start held alone 2 s presses Test once (see <see cref="TestHold"/>).</param>
    /// <param name="holdEscape">MS-DOS games: Esc closes only when held (see <see cref="EscapeExit"/>).</param>
    /// <param name="tapClicks">MS-DOS games: touchpad taps last long enough for the game (see <see cref="TapClick"/>).</param>
    internal static void RunEscapeExit(string executable, DateTime launchTime, Func<bool> isCurrent, string? sdlPadHelper = null,
        bool testHold = false, bool holdEscape = false, bool tapClicks = false)
    {
        using var process = WaitForProcess(executable, launchTime, isCurrent);
        if (process is null)
            return;
        if (sdlPadHelper is not null)
        {
            try
            {
                using var helper = PadHelper.Start(sdlPadHelper, "--exit-pad " + process.Id + (testHold ? " --test on" : ""));
                using var taps = tapClicks ? PadHelper.Start(sdlPadHelper, "--tap-clicks " + process.Id) : null;
            }
            catch (Win32Exception ex)
            {
                DiagnosticLog.Write($"Back + Start: could not start the pad helper: {ex.Message}");
            }
        }
        var escape = new EscapeExit(holdEscape);
        var hold = new ExitHold();
        var test = new TestHold();
        if (testHold)
            DiagnosticLog.Write("Start held: opens the test menu (key 0).");
        while (isCurrent() && !process.HasExited)
        {
            // Esc (see EscapeExit), or Back + Start held on any pad (see ExitHold).
            bool pad = false, start = false, select = false, east = false;
            for (var slot = 0; slot < 4; slot++)
                if (WindowsXInput.TryReadInput(slot, out var buttons, out _))
                {
                    pad |= (buttons & PadExit) == PadExit;
                    start |= (buttons & PadStart) != 0;
                    select |= (buttons & PadBack) != 0;
                    east |= (buttons & PadB) != 0;
                }
            var front = OwnsForeground(process.Id);
            if (testHold && test.Update(start && front, select, Environment.TickCount64) && front && TestHold.TryTakeGate())
            {
                DiagnosticLog.Write("Start: pressing Test.");
                SendDirectInputKey(TestHold.TestKey, released: false);
                Thread.Sleep(80);
                SendDirectInputKey(TestHold.TestKey, released: true);
            }
            if (testHold && test.Service(start, east && front, Environment.TickCount64) && front && TestHold.TryTakeServiceGate())
            {
                DiagnosticLog.Write("Right button in the test menu: pressing Service.");
                SendDirectInputKey(TestHold.ServiceKey, released: false);
                Thread.Sleep(80);
                SendDirectInputKey(TestHold.ServiceKey, released: true);
            }
            var padExit = hold.Update(pad && front, Environment.TickCount64);
            if (escape.Update(GetAsyncKeyState(EscapeKey) < 0, front, Environment.TickCount64) || padExit)
            {
                DiagnosticLog.Write(padExit ? "Back + Start held: closing the emulator." : holdEscape ? "Esc held: closing the emulator." : "Esc: closing the emulator.");
                try
                {
                    if (!process.CloseMainWindow())
                        Model2Window.Close();
                    if (!process.WaitForExit(3000))
                        process.Kill();
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
                return;
            }
            Thread.Sleep(40);
        }
    }

    /// <summary>
    /// For Model 2 games with only buttons (see <see cref="Model2PadKeys"/>): holds the keyboard keys of what the pad
    /// holds while the game is in front, so the pad and the keyboard both play. Every key is let go when the game
    /// loses the foreground or ends.
    /// </summary>
    internal static void RunModel2Pad(string executable, int slot, IReadOnlyDictionary<string, byte> keys, DateTime launchTime,
        Func<bool> isCurrent)
    {
        using var process = WaitForProcess(executable, launchTime, isCurrent);
        if (process is null)
            return;
        DiagnosticLog.Write($"Model 2 pad: pad {slot} pressed as keys for {keys.Count} inputs.");
        var held = new HashSet<byte>();
        try
        {
            while (isCurrent() && !process.HasExited)
            {
                var wanted = OwnsForeground(process.Id) && WindowsXInput.TryReadState(slot, out var state)
                    ? Model2PadKeys.Keys(keys, state) : [];
                foreach (var key in held.Except(wanted).ToList())
                    if (SendDirectInputKey(key, released: true))
                        held.Remove(key);
                foreach (var key in wanted.Except(held).ToList())
                    if (SendDirectInputKey(key, released: false))
                        held.Add(key);
                Thread.Sleep(4);
            }
        }
        finally
        {
            foreach (var key in held)
                SendDirectInputKey(key, released: true);
        }
    }

    /// <summary>A key by its DirectInput code (the scan code; 0x80 and up are the extended keys such as the arrows).</summary>
    private static bool SendDirectInputKey(byte code, bool released)
    {
        var input = new Input
        {
            Type = Keyboard,
            Data = new InputUnion
            {
                Key = new KeyboardInput
                {
                    Scan = (ushort)(code & 0x7F),
                    Flags = ScanCode | (released ? KeyUp : 0) | ((code & 0x80) != 0 ? ExtendedKey : 0)
                }
            }
        };
        return SendInput(1, in input, Marshal.SizeOf<Input>()) == 1;
    }

    private const int EscapeKey = 0x1B;
    private const ushort PadB = 0x2000, PadStart = 0x0010, PadBack = 0x0020, PadExit = PadStart | PadBack; // XInput

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern short GetAsyncKeyState(int key);

    /// <summary>Waits up to 15 seconds for the emulator started by this launch.</summary>
    internal static Process? WaitForProcess(string executable, DateTime launchTime, Func<bool> isCurrent)
    {
        var timeout = Environment.TickCount64 + 15000;
        while (isCurrent() && Environment.TickCount64 < timeout)
        {
            if (FindNewProcess(executable, launchTime) is { } process)
                return process;
            Thread.Sleep(75);
        }
        return null;
    }

    private static Process? FindNewProcess(string executable, DateTime launchTime)
    {
        Process? match = null;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
        {
            try
            {
                if (match is null && process.StartTime.ToUniversalTime() >= launchTime
                    && string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase))
                    match = process;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            finally
            {
                if (process != match)
                    process.Dispose();
            }
        }
        return match;
    }

    private static async Task WatchAsync(Process process, int slot, bool supermodel, Func<bool> isCurrent)
    {
        var tap = new ArcadeCoinTap();
        var shortcuts = supermodel ? new SupermodelShortcuts() : null;
        KeyStroke? held = null;
        long releaseAt = 0;
        try
        {
            while (isCurrent() && !process.HasExited)
            {
                var active = OwnsForeground(process.Id);
                var now = Environment.TickCount64;
                if (held is KeyStroke stroke && (!active || now >= releaseAt))
                {
                    if (SendStroke(stroke, released: true))
                        held = null;
                }

                if (!active || !WindowsXInput.TryReadInput(slot, out var buttons, out var triggerPressed))
                {
                    tap.Reset();
                    shortcuts?.Reset();
                }
                else
                {
                    var credit = tap.Update(buttons, triggerPressed);
                    var action = shortcuts?.Update(buttons);
                    var key = action is SupermodelShortcut shortcut ? SupermodelKey(shortcut)
                        : credit ? new KeyStroke(F13) : (KeyStroke?)null;
                    if (key is KeyStroke next && held is null && OwnsForeground(process.Id))
                    {
                        if (SendStroke(next, released: false))
                        {
                            held = next;
                            releaseAt = now + 65;
                        }
                        else
                            Trace.TraceWarning("Unified Emulator Setup could not send the emulator shortcut.");
                    }
                }
                await Task.Delay(8).ConfigureAwait(false);
            }
        }
        finally
        {
            if (held is KeyStroke stroke)
                SendStroke(stroke, released: true);
        }
    }

    internal static bool OwnsForeground(int processId)
    {
        var window = GetForegroundWindow();
        return window != 0 && GetWindowThreadProcessId(window, out var owner) != 0 && owner == processId;
    }

    private static KeyStroke SupermodelKey(SupermodelShortcut action) => action switch
    {
        SupermodelShortcut.Exit => new(0x1B),                    // Escape
        SupermodelShortcut.Pause => new('P', WithAlt: true),
        SupermodelShortcut.SaveState => new(0x74),               // F5
        SupermodelShortcut.LoadState => new(0x76),               // F7
        SupermodelShortcut.ChangeSlot => new(0x75),              // F6
        SupermodelShortcut.Screenshot => new('S', WithAlt: true),
        SupermodelShortcut.FullScreen => new(0x0D, WithAlt: true), // Enter
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    private static bool SendStroke(KeyStroke stroke, bool released)
    {
        if (!stroke.WithAlt)
            return SendKey(stroke.Key, released);
        if (released)
            return SendKey(stroke.Key, true) & SendKey(Alt, true);
        if (!SendKey(Alt, false))
            return false;
        if (SendKey(stroke.Key, false))
            return true;
        SendKey(Alt, true);
        return false;
    }

    private static bool SendKey(uint key, bool released)
    {
        var scan = (ushort)MapVirtualKeyW(key, 0);
        if (scan == 0)
            return false;
        var input = new Input
        {
            Type = Keyboard,
            Data = new InputUnion { Key = new KeyboardInput { Scan = scan, Flags = ScanCode | (released ? KeyUp : 0) } }
        };
        return SendInput(1, in input, Marshal.SizeOf<Input>()) == 1;
    }

    private readonly record struct KeyStroke(uint Key, bool WithAlt = false);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint SendInput(uint count, in Input inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KeyboardInput Key;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    // The unused mouse member determines the size and alignment of the Win32 INPUT union.
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }
}
