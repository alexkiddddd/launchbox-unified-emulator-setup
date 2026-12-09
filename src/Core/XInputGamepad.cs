using System.Buffers.Binary;

namespace UnifiedEmulatorSetup.Core;

public readonly record struct XInputGamepad(int Slot, ushort VendorId, ushort ProductId)
{
    public static int? FindUniqueSlot(string sdlGuid, IReadOnlyList<XInputGamepad>? gamepads)
    {
        if (gamepads is null || gamepads.Any(pad => pad.VendorId == 0 || pad.ProductId == 0) ||
            sdlGuid.Length != 32 || !Guid.TryParseExact(sdlGuid, "N", out _))
            return null;

        var bytes = Convert.FromHexString(sdlGuid);
        var vendor = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4));
        var product = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(8));
        if (bytes[1] != 0 || bytes[0] >= 32 || bytes[6] != 0 || bytes[7] != 0 ||
            bytes[10] != 0 || bytes[11] != 0 || vendor == 0 || product == 0)
            return null;

        var matching = gamepads.Where(pad => pad.VendorId == vendor && pad.ProductId == product).ToArray();
        return matching is [{ Slot: >= 0 and <= 3 } pad] ? pad.Slot : null;
    }
}
