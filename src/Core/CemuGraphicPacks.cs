using System.Globalization;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Cemu's graphic packs, the community's official set (github.com/cemu-project/cemu_graphic_packs), which Cemu itself
/// offers to download: Cemu has no resolution setting of its own, so the game's resolution pack is what draws it at
/// the screen's size. Every resolution pack gets the 16:9 preset nearest the screen's height (no taller); Native puts
/// back the pack's own default. A pack only acts on its own games, so one setting covers every game. Only those
/// packs' resolution choices change in settings.xml; the other packs and their choices stay.
/// </summary>
public static class CemuGraphicPacks
{
    public const string ReleaseUrl = "https://api.github.com/repos/cemu-project/cemu_graphic_packs/releases/latest";

    /// <summary>A pack's resolution presets: the category they are in ("" when none) and each name with its size.</summary>
    public sealed record ResolutionPack(string RulesPath, string Category, IReadOnlyList<(string Name, int Width, int Height, bool Default)> Presets);

    /// <summary>True when the folder has any graphic pack (Cemu's downloaded set or packs put there by hand).</summary>
    public static bool HasPacks(string dataDirectory)
    {
        var folder = Path.Combine(dataDirectory, "graphicPacks");
        return Directory.Exists(folder) && Directory.EnumerateFiles(folder, "rules.txt", SearchOption.AllDirectories).Any();
    }

    /// <summary>
    /// The resolution part of one rules.txt, or null: a pack named or filed as a resolution pack (not a shadow one),
    /// with presets named by size in no category or in the TV's resolution category; or any other pack with such a
    /// category (Breath of the Wild's "Graphics" pack).
    /// </summary>
    public static ResolutionPack? Read(string rulesPath, string rules)
    {
        var sections = Regex.Split(rules, @"^\s*\[", RegexOptions.Multiline).Skip(1)
            .Select(section => (Header: section[..Math.Max(0, section.IndexOf(']'))].Trim(), Body: section)).ToList();
        var definition = sections.FirstOrDefault(section => section.Header.Equals("Definition", StringComparison.OrdinalIgnoreCase)).Body;
        if (definition is null)
            return null;
        var described = Value(definition, "name") + " " + Value(definition, "path");
        if (described.Contains("Shadow", StringComparison.OrdinalIgnoreCase))
            return null;
        var presets = sections.Where(section => section.Header.Equals("Preset", StringComparison.OrdinalIgnoreCase))
            .Select(section => (Name: Value(section.Body, "name"), Category: Value(section.Body, "category") ?? "",
                Default: Value(section.Body, "default") is { } on && on != "0" && !on.Equals("false", StringComparison.OrdinalIgnoreCase)))
            .Where(preset => preset.Name is not null).ToList();
        // The TV picture's category: "Resolution" or "TV Resolution", never the GamePad's; else the presets with none.
        var category = presets.Select(preset => preset.Category).Distinct()
            .Where(name => name.Contains("Resolution", StringComparison.OrdinalIgnoreCase) && !name.Contains("Gamepad", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("Shadow", StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name.Contains("TV", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault() ?? "";
        if (category.Length == 0 && !described.Contains("Resolution", StringComparison.OrdinalIgnoreCase))
            return null;
        var sized = new List<(string, int, int, bool)>();
        foreach (var preset in presets.Where(preset => preset.Category == category))
            if (Regex.Match(preset.Name!, @"^\s*(\d{3,5})\s*x\s*(\d{3,5})") is { Success: true } size)
                sized.Add((preset.Name!, int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture),
                    int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture), preset.Default));
        return sized.Count == 0 ? null : new ResolutionPack(rulesPath, category, sized);
    }

    private static string? Value(string section, string key) =>
        Regex.Match(section, $@"^\s*{key}\s*=\s*(.*?)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase) is { Success: true } match
            ? match.Groups[1].Value.Trim().Trim('"') : null;

    /// <summary>
    /// The preset for a screen this many lines high: the tallest 16:9 one that fits, else the smallest 16:9 one.
    /// Native (or an unknown screen): the pack's default, else the one named Default, else the first.
    /// </summary>
    public static string Choose(ResolutionPack pack, int height, bool sharp)
    {
        if (sharp && height > 0)
        {
            var wide = pack.Presets.Where(preset => Math.Abs(preset.Width * 9 - preset.Height * 16) <= 16).OrderBy(preset => preset.Height).ToList();
            if (wide.LastOrDefault(preset => preset.Height <= height) is { Name: not null } fit)
                return fit.Name;
            if (wide.Count > 0)
                return wide[0].Name;
        }
        return pack.Presets.FirstOrDefault(preset => preset.Default).Name
            ?? pack.Presets.FirstOrDefault(preset => preset.Name.Contains("Default", StringComparison.OrdinalIgnoreCase)).Name
            ?? pack.Presets[0].Name;
    }

    /// <summary>Every resolution pack in Cemu's settings folder, with its rules.txt path relative to that folder.</summary>
    public static IReadOnlyList<ResolutionPack> Find(string dataDirectory)
    {
        var folder = Path.Combine(dataDirectory, "graphicPacks");
        if (!Directory.Exists(folder))
            return [];
        return Directory.EnumerateFiles(folder, "rules.txt", SearchOption.AllDirectories)
            .Select(path => Read(Path.GetRelativePath(dataDirectory, path), File.ReadAllText(path)))
            .OfType<ResolutionPack>().OrderBy(pack => pack.RulesPath, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>settings.xml with each pack on its chosen resolution (and enabled); everything else stays.</summary>
    public static string Apply(string xml, IEnumerable<ResolutionPack> packs, int height, bool sharp)
    {
        var document = XDocument.Parse(xml, LoadOptions.PreserveWhitespace);
        var root = document.Root ?? throw new InvalidDataException("settings.xml has no root.");
        var list = root.Element("GraphicPack");
        if (list is null)
            root.Add(list = new XElement("GraphicPack"));
        foreach (var pack in packs)
        {
            var name = pack.RulesPath.Replace('/', '\\');
            var entry = list.Elements("Entry").FirstOrDefault(item =>
                string.Equals(((string?)item.Attribute("filename"))?.Replace('/', '\\'), name, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
                list.Add(entry = new XElement("Entry", new XAttribute("filename", name)));
            entry.Attribute("disabled")?.Remove();
            foreach (var old in entry.Elements("Preset").Where(preset => ((string?)preset.Element("category") ?? "") == pack.Category).ToList())
                old.Remove();
            var chosen = new XElement("Preset");
            if (pack.Category.Length > 0)
                chosen.Add(new XElement("category", pack.Category));
            chosen.Add(new XElement("preset", Choose(pack, height, sharp)));
            entry.Add(chosen);
        }
        var text = document.Declaration is { } declaration ? declaration + "\n" + root : root.ToString();
        return text.Replace("\r\n", "\n");
    }

    /// <summary>
    /// Downloads the official set into graphicPacks\downloadedGraphicPacks, as Cemu's own download button does
    /// (version.txt holds the release's name). Null when done, else why not.
    /// </summary>
    public static async Task<string?> DownloadAsync(string dataDirectory, HttpClient http, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ReleaseUrl);
        request.Headers.UserAgent.ParseAdd("UnifiedEmulatorSetup");
        using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return $"GitHub answered {(int)response.StatusCode}";
        using var release = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
        var name = release.RootElement.TryGetProperty("name", out var named) ? named.GetString() : null;
        var assets = release.RootElement.GetProperty("assets");
        if (assets.GetArrayLength() == 0 || assets[0].GetProperty("browser_download_url").GetString() is not { } url
            || !url.StartsWith("https://github.com/cemu-project/cemu_graphic_packs/", StringComparison.Ordinal))
            return "the release has no graphic packs file";
        var bytes = await http.GetByteArrayAsync(url, cancel).ConfigureAwait(false);
        var target = Path.Combine(dataDirectory, "graphicPacks", "downloadedGraphicPacks");
        var temporary = target + ".unified-emulator-setup.tmp";
        if (Directory.Exists(temporary))
            Directory.Delete(temporary, true);
        using (var zip = new ZipArchive(new MemoryStream(bytes)))
            zip.ExtractToDirectory(temporary);
        File.WriteAllText(Path.Combine(temporary, "version.txt"), name ?? "");
        if (Directory.Exists(target))
            Directory.Delete(target, true);
        Directory.Move(temporary, target);
        return null;
    }
}
