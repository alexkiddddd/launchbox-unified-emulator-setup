using System.Runtime.InteropServices;
using UnifiedEmulatorSetup.Core;

/// <summary>
/// A client of Supermodel's Windows outputs (Outputs = win, the protocol MAME uses): a hidden window registers with
/// the emulator's "MAMEOutput" window and receives every output change as a posted message. Only RawDrive (the
/// command byte the game sends its force-feedback board) is kept, fed to <see cref="DriveRumble"/>.
/// </summary>
internal sealed class DriveOutputs
{
    private const int RawDrive = 8; // Supermodel's OutputRawDrive (7, after Pause and six lamps) + 1, as the protocol numbers outputs
    private const uint TimerMessage = 0x0113;
    private readonly DriveRumble rumble;
    private readonly object gate = new();
    private readonly int processId;
    private readonly Action<string> write;
    private readonly List<byte> seen = [];
    private int commands;

    private DriveOutputs(int processId, Action<string> write, DriveRumble.CommandSet commands) =>
        (this.processId, this.write, rumble) = (processId, write, new DriveRumble(commands));

    internal static DriveOutputs Start(int processId, Action<string> write, DriveRumble.CommandSet commands)
    {
        var outputs = new DriveOutputs(processId, write, commands);
        new Thread(outputs.Run) { IsBackground = true, Name = "Supermodel outputs" }.Start();
        return outputs;
    }

    internal (ushort Low, ushort High) Motors
    {
        get
        {
            lock (gate)
                return rumble.Motors(Environment.TickCount64);
        }
    }

    /// <summary>How many commands came and the distinct ones (in hex, first seen first), for the log.</summary>
    internal string Summary()
    {
        lock (gate)
            return $"{commands} commands, distinct {(seen.Count == 0 ? "none" : string.Join(" ", seen.Select(each => each.ToString("X2"))))}";
    }

    private void Run()
    {
        try
        {
            var start = RegisterWindowMessageW("MAMEOutputStart");
            var stop = RegisterWindowMessageW("MAMEOutputStop");
            var update = RegisterWindowMessageW("MAMEOutputUpdateState");
            var register = RegisterWindowMessageW("MAMEOutputRegister");
            // A hidden top-level window (message-only windows miss the emulator's start broadcast).
            var window = CreateWindowExW(0, "STATIC", "Unified Emulator Setup outputs", 0, 0, 0, 0, 0, 0, 0, 0, 0);
            if (window == 0)
            {
                write("Gyro aim: force feedback window could not be created.");
                return;
            }
            SetTimer(window, 1, 1000, 0);
            nint registered = 0;
            while (GetMessageW(out var message, 0, 0, 0) > 0)
            {
                if (message.Message == update && message.WParam == RawDrive)
                {
                    var command = (byte)message.LParam;
                    lock (gate)
                    {
                        rumble.Feed(command, Environment.TickCount64);
                        commands++;
                        if (seen.Count < 64 && !seen.Contains(command))
                            seen.Add(command);
                    }
                }
                else if (message.Message == stop)
                    registered = 0;
                else if ((message.Message == TimerMessage && registered == 0) || message.Message == start)
                {
                    // Register with the emulator's output window once it exists (only this emulator's).
                    var server = message.Message == start ? message.WParam : FindWindowW("MAMEOutput", "MAMEOutput");
                    if (server != 0 && GetWindowThreadProcessId(server, out var owner) != 0 && owner == processId
                        && PostMessageW(server, register, window, 1))
                    {
                        registered = server;
                        write("Gyro aim: listening to Supermodel's force feedback outputs.");
                    }
                }
                DispatchMessageW(in message);
            }
        }
        catch (Exception ex)
        {
            write($"Gyro aim: force feedback outputs failed with {ex.GetType().Name}: {ex.Message}");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowMessage
    {
        public nint Window;
        public uint Message;
        public nint WParam, LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string name);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string name, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint FindWindowW(string className, string name);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetMessageW(out WindowMessage message, nint window, uint min, uint max);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint DispatchMessageW(in WindowMessage message);
}
