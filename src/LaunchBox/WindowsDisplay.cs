using System.Runtime.InteropServices;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// The primary monitor's real display mode in pixels. EnumDisplaySettings gives the mode itself, so Windows display
/// scaling (125 %, 175 %...) does not shrink it the way it does screen bounds in a process that is not DPI aware.
/// The primary monitor is the one Supermodel and the Model 2 Emulator open their full screen on.
/// </summary>
internal static class WindowsDisplay
{
    public static (int Width, int Height)? ReadPrimary()
    {
        var mode = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
        return EnumDisplaySettingsW(null, EnumCurrentSettings, ref mode) && mode.PelsWidth > 0 && mode.PelsHeight > 0
            ? (mode.PelsWidth, mode.PelsHeight) : null;
    }

    /// <summary>Every display mode the primary monitor offers (width and height in pixels).</summary>
    public static IReadOnlyList<(int Width, int Height)> ReadModes()
    {
        var modes = new HashSet<(int, int)>();
        var mode = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
        for (var index = 0; index < 1000 && EnumDisplaySettingsW(null, index, ref mode); index++)
            if (mode.PelsWidth > 0 && mode.PelsHeight > 0)
                modes.Add((mode.PelsWidth, mode.PelsHeight));
        return modes.ToList();
    }

    private const int EnumCurrentSettings = -1;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool EnumDisplaySettingsW(string? deviceName, int modeNum, ref DevMode devMode);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields;
        public int PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
}
