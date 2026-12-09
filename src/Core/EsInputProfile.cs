using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace UnifiedEmulatorSetup.Core;

internal sealed class EsInputProfile(ILookup<string?, XElement> inputs)
{
    public static EsInputProfile Load(string esInputPath, string deviceGuid, string deviceName, int joypadIndex)
    {
        if (!Guid.TryParseExact(deviceGuid, "N", out _) || string.IsNullOrWhiteSpace(deviceName)
            || joypadIndex is < 0 or > 15)
        {
            throw new InvalidDataException("Use a 32-digit SDL GUID, a device name and a joypad index from 0 to 15.");
        }

        using var reader = XmlReader.Create(esInputPath, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 2_000_000
        });
        XElement root;
        try
        {
            root = XDocument.Load(reader).Root!;
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("Invalid es_input.cfg XML.", ex);
        }

        if (root.Name != "inputList")
            throw new InvalidDataException("Expected an inputList root.");

        var profiles = root.Elements("inputConfig").Where(profile =>
            (string?)profile.Attribute("type") == "joystick"
            && string.Equals((string?)profile.Attribute("deviceGUID"), deviceGuid, StringComparison.OrdinalIgnoreCase)
            && string.Equals((string?)profile.Attribute("deviceName"), deviceName, StringComparison.Ordinal))
            .Take(2).ToArray();
        if (profiles.Length != 1)
            throw new InvalidDataException("Expected exactly one joystick profile with this GUID and name.");

        return new EsInputProfile(profiles[0].Elements("input").ToLookup(input => (string?)input.Attribute("name")));
    }

    public (string? Type, int Id, int Value)? Read(string name)
    {
        var entries = inputs[name].Take(2).ToArray();
        if (entries.Length == 0)
            return null;
        if (entries.Length != 1
            || !int.TryParse((string?)entries[0].Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || id > 255
            || !int.TryParse((string?)entries[0].Attribute("value"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            throw new InvalidDataException($"Invalid or duplicate binding for '{name}'.");
        }
        return ((string?)entries[0].Attribute("type"), id, value);
    }
}
