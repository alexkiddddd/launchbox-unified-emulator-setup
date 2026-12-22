using System.ComponentModel;
using System.Diagnostics;

/// <summary>
/// Back + Start held on any pad SDL3 reads closes an emulator that has no exit button of its own (Cemu, Ryujinx). The
/// plugin watches XInput pads itself; this covers the pads only SDL reads, such as Switch-mode pads.
/// </summary>
internal static class ExitPad
{
    private const int East = 1, Back = 4, Start = 6, StartDelayMilliseconds = 10000;

    /// <param name="testHold">Arcade games: Start held alone 2 s presses Test (key 0) once (see TestHold).</param>
    internal static int Run(int emulatorId, string sdl, Action<string> write, bool testHold = false)
    {
        using var emulator = Process.GetProcessById(emulatorId);
        // Let the emulator's own SDL open the pad first. A Switch-mode pad answers each reader's calibration request;
        // when two readers start together the answers can cross, and the emulator's stick then reads off centre for
        // the whole game (Breath of the Wild walked left on its own).
        var ready = emulator.StartTime.AddMilliseconds(StartDelayMilliseconds);
        while (!emulator.HasExited && DateTime.Now < ready)
            Thread.Sleep(200);
        if (emulator.HasExited)
            return 0;
        // Never shut SDL down: closing the pad sends it reconfiguration reports while the emulator's SDL still reads it.
        var pad = GyroPad.Load(sdl);
        if (pad is null)
        {
            write("Pad exit: SDL3.dll is missing or could not start.");
            return 1;
        }
        var open = pad.TryOpen(out var name, requireGyro: false);
        write($"Pad exit: watching pid {emulatorId}, pad open={open} ({name}).");
        long nextScan = 0;
        var hold = new UnifiedEmulatorSetup.Core.ExitHold(); // held 1.5 s; a press held at the start must be let go first
        var test = testHold ? new UnifiedEmulatorSetup.Core.TestHold() : null;
        // Diagnostics: the first button changes and read failures, so a pad that opens but never reports shows up.
        int lastButtons = -1, changesLogged = 0, failures = 0;
        while (!emulator.HasExited)
        {
            if (!pad.TryRead(out var state))
            {
                if (failures++ < 3)
                    write("Pad exit: pad read failed.");
                var now = Environment.TickCount64;
                if (now >= nextScan)
                {
                    nextScan = now + 1000;
                    if (pad.TryOpen(out name, requireGyro: false))
                        write($"Pad exit: pad opened ({name}).");
                }
                Thread.Sleep(50);
                continue;
            }
            if (state.Buttons != lastButtons && changesLogged < 40)
            {
                changesLogged++;
                write($"Pad exit: buttons 0x{state.Buttons:X}, left stick {state.LeftX},{state.LeftY}, in front={Keyboard.OwnsForeground(emulatorId)}.");
            }
            lastButtons = state.Buttons;
            var front = Keyboard.OwnsForeground(emulatorId);
            if (test?.Update(state.Pressed(Start) && front, state.Pressed(Back), Environment.TickCount64) == true && front && UnifiedEmulatorSetup.Core.TestHold.TryTakeGate())
            {
                write("Pad exit: Start, pressing Test.");
                Win32.SendDirectInputKey(UnifiedEmulatorSetup.Core.TestHold.TestKey, released: false);
                Thread.Sleep(80);
                Win32.SendDirectInputKey(UnifiedEmulatorSetup.Core.TestHold.TestKey, released: true);
            }
            if (test?.Service(state.Pressed(Start), state.Pressed(East) && front, Environment.TickCount64) == true && front && UnifiedEmulatorSetup.Core.TestHold.TryTakeServiceGate())
            {
                write("Pad exit: right button in the test menu, pressing Service.");
                Win32.SendDirectInputKey(UnifiedEmulatorSetup.Core.TestHold.ServiceKey, released: false);
                Thread.Sleep(80);
                Win32.SendDirectInputKey(UnifiedEmulatorSetup.Core.TestHold.ServiceKey, released: true);
            }
            var down = state.Pressed(Back) && state.Pressed(Start) && front;
            if (hold.Update(down, Environment.TickCount64))
            {
                write("Pad exit: Back + Start held, closing the emulator.");
                try
                {
                    emulator.CloseMainWindow();
                    if (!emulator.WaitForExit(3000))
                        emulator.Kill();
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
                return 0;
            }
            Thread.Sleep(30);
        }
        return 0;
    }
}
