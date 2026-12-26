using System.Diagnostics;
using System.Runtime.InteropServices;
using UnifiedEmulatorSetup.Core;
using UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// Drives Big Box menus with pads only SDL can read by sending Big Box's keyboard keys while it owns the
/// foreground. It runs here rather than inside Big Box because SDL2 in the Big Box process left Big Box unable
/// to finish its own UI work after a game exited.
/// </summary>
internal static class Navigation
{
    private const int TapMilliseconds = 20;
    private const int CentredStick = 6000;

    internal static int Run(int frontendId, string emulator, string root, Action<string> write)
    {
        using var frontend = Process.GetProcessById(frontendId);
        using var pad = WindowsSdl2.LoadMenuPad(emulator);
        if (pad is null)
        {
            write($"Big Box navigation: could not load SDL2 next to {emulator}.");
            return 1;
        }

        var settings = Path.Combine(root, "Data", "BigBoxSettings.xml");
        var bindings = Path.Combine(root, "Data", "InputBindings.xml");
        NavigationRepeater? repeater = null;
        long nextScan = 0, nextKeyLog = 0, centredSince = 0;
        var away = false;
        var stickTrusted = false;
        write($"Big Box navigation: watching Big Box pid {frontendId}.");
        while (!frontend.HasExited)
        {
            if (!Keyboard.OwnsForeground(frontendId))
            {
                repeater?.Reset();
                away = true;
                Thread.Sleep(50);
                continue;
            }

            var now = Environment.TickCount64;
            if (away)
            {
                // An emulator closing its SDL pad puts Switch-style pads back in their simple HID mode; reopening
                // restores the full mode. Wait a moment so the game's own SDL readers have let go first.
                away = false;
                repeater = null;
                nextScan = now + 1000;
            }
            if (repeater is null || !pad.TryRead(out var state))
            {
                repeater = null;
                if (now >= nextScan)
                {
                    nextScan = now + 1000;
                    if (pad.TryOpen(out var nintendo))
                    {
                        (stickTrusted, centredSince) = (false, 0);
                        var byLetter = ByLetter();
                        repeater = new NavigationRepeater(BigBoxNavigation.ReadMap(settings, bindings, nintendo, byLetter: byLetter));
                        write($"Big Box navigation: pad opened, nintendo={nintendo}{(nintendo ? byLetter ? ", by letter" : ", by position" : "")}.");
                    }
                }
                Thread.Sleep(50);
                continue;
            }

            // Right after a pad is reopened (it changes report mode when an emulator lets go) its stick can read
            // far off centre for a while, or stay stuck there. Ignore the stick until it has stayed centred for a
            // second; the D-pad and buttons work meanwhile.
            if (!stickTrusted)
            {
                if (Math.Abs((int)state.LeftX) >= CentredStick || Math.Abs((int)state.LeftY) >= CentredStick)
                    centredSince = 0;
                else if (centredSince == 0)
                    centredSince = now;
                else if (now - centredSince >= 1000)
                    stickTrusted = true;
            }
            if (!stickTrusted)
                state = state with { LeftX = 0, LeftY = 0 };

            foreach (var key in repeater.Update(state, now))
            {
                if (now >= nextKeyLog)
                {
                    nextKeyLog = now + 500;
                    write($"Big Box navigation: key 0x{key:X2} buttons=0x{state.Buttons:X} stick={state.LeftX},{state.LeftY}.");
                }
                if (Keyboard.Send(key, released: false))
                {
                    Thread.Sleep(TapMilliseconds);
                    Keyboard.Send(key, released: true);
                }
            }
            Thread.Sleep(16);
        }
        write("Big Box navigation: Big Box closed.");
        return 0;
    }

    /// <summary>The switch, read each time the pad is opened; its default when the settings cannot be read.</summary>
    private static bool ByLetter()
    {
        try
        {
            return PluginSettings.Load(AppContext.BaseDirectory).Get(BigBoxNavigation.ByLetter);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            return true;
        }
    }
}

internal static class Keyboard
{
    private const uint KeyboardInput = 1, ExtendedKey = 0x0001, KeyUp = 0x0002;

    internal static bool OwnsForeground(int processId)
    {
        var window = GetForegroundWindow();
        return window != 0 && GetWindowThreadProcessId(window, out var owner) != 0 && owner == processId;
    }

    internal static bool Send(uint key, bool released)
    {
        var input = new Input
        {
            Type = KeyboardInput,
            Data = new InputUnion
            {
                Key = new KeyInput
                {
                    VirtualKey = (ushort)key,
                    Scan = (ushort)MapVirtualKeyW(key, 0),
                    // Navigation keys share scan codes with the numeric keypad unless marked extended.
                    Flags = (released ? KeyUp : 0) | (key is >= 0x21 and <= 0x28 or 0x2D or 0x2E ? ExtendedKey : 0)
                }
            }
        };
        return SendInput(1, in input, Marshal.SizeOf<Input>()) == 1;
    }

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
        [FieldOffset(0)] public KeyInput Key;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    // The unused mouse member sets the size and alignment of the Win32 INPUT union.
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }
}
