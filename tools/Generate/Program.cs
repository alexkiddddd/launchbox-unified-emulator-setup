using System.Globalization;
using UnifiedEmulatorSetup.Core;

if (args.Length != 4 || !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var index))
{
    Console.Error.WriteLine("Usage: UnifiedEmulatorSetup.Generate <es_input.cfg> <SDL GUID> <device name> <joypad index>");
    return 2;
}

try
{
    Console.Write(RetroArchOverlay.Render(args[0], args[1], args[2], index));
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
