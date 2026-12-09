using System.Runtime.InteropServices;
using UnifiedEmulatorSetup.Core;

namespace UnifiedEmulatorSetup.LaunchBox;

internal static class WindowsXInput
{
    private const uint DeviceNotConnected = 1167;
    private const uint GamepadFlag = 1;
    private const byte GamepadSubtype = 1;
    private const int ExtendedCapabilitiesOrdinal = 108;

    internal static bool TryReadInput(int slot, out ushort buttons, out bool triggerPressed)
    {
        var result = XInputGetState((uint)slot, out var state);
        buttons = state.Buttons;
        triggerPressed = state.LeftTrigger >= 128 || state.RightTrigger >= 128;
        return result == 0;
    }

    internal static bool TryReadState(int slot, out PadState pad)
    {
        var result = XInputGetState((uint)slot, out var state);
        pad = new PadState(state.Buttons, state.LeftTrigger, state.RightTrigger, state.LeftX, state.LeftY, state.RightX, state.RightY);
        return result == 0;
    }

    internal static IReadOnlyList<int>? ReadSlots()
    {
        var slots = new List<int>(4);
        try
        {
            for (var slot = 0; slot < 4; slot++)
            {
                var result = XInputGetCapabilities((uint)slot, GamepadFlag, out var capabilities);
                if (result == DeviceNotConnected)
                    continue;
                if (result != 0)
                    return null;
                if (capabilities.Subtype == GamepadSubtype)
                    slots.Add(slot);
            }
        }
        catch (DllNotFoundException)
        {
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        return slots;
    }

    internal static IReadOnlyList<XInputGamepad>? ReadGamepads()
    {
        if (!NativeLibrary.TryLoad("xinput1_4.dll", typeof(WindowsXInput).Assembly,
                DllImportSearchPath.System32, out var module))
            return null;

        try
        {
            // This optional XInput 1.4 export is also used by SDL to read the hardware IDs.
            var address = GetProcAddress(module, ExtendedCapabilitiesOrdinal);
            if (address == 0)
                return null;

            var query = Marshal.GetDelegateForFunctionPointer<GetExtendedCapabilities>(address);
            var gamepads = new List<XInputGamepad>(4);
            for (var slot = 0; slot < 4; slot++)
            {
                var result = query(1, (uint)slot, GamepadFlag, out var capabilities);
                if (result == DeviceNotConnected)
                    continue;
                if (result != 0)
                    return null;
                if (capabilities.Subtype == GamepadSubtype)
                    gamepads.Add(new XInputGamepad(slot, capabilities.VendorId, capabilities.ProductId));
            }
            return gamepads;
        }
        finally
        {
            NativeLibrary.Free(module);
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputGetCapabilities(uint slot, uint flags, out Capabilities capabilities);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputGetState(uint slot, out State state);

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct State
    {
        [FieldOffset(4)] public ushort Buttons;
        [FieldOffset(6)] public byte LeftTrigger;
        [FieldOffset(7)] public byte RightTrigger;
        [FieldOffset(8)] public short LeftX;
        [FieldOffset(10)] public short LeftY;
        [FieldOffset(12)] public short RightX;
        [FieldOffset(14)] public short RightY;
    }

    [StructLayout(LayoutKind.Explicit, Size = 20)]
    private struct Capabilities
    {
        [FieldOffset(1)] public byte Subtype;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetProcAddress(nint module, nint ordinal);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint GetExtendedCapabilities(uint version, uint slot, uint flags,
        out ExtendedCapabilities capabilities);

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct ExtendedCapabilities
    {
        [FieldOffset(1)] public byte Subtype;
        [FieldOffset(20)] public ushort VendorId;
        [FieldOffset(22)] public ushort ProductId;
    }
}
