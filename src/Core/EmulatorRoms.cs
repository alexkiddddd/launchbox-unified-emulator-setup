using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Tells the emulators that only take a game's name where its ROM is. LaunchBox starts the Model 2 Emulator with the
/// set name alone ("emulator.exe daytona"), and the emulator then looks only in its own roms folder and in the
/// [RomDirs] of EMULATOR.INI; a configuration copied from another PC points those at folders that are not here.
/// </summary>
public static class EmulatorRoms
{
    private const int MaxDirs = 10;

    /// <summary>
    /// Adds the folder of the game's ROM to EMULATOR.INI's [RomDirs] when the Model 2 Emulator would not look there.
    /// Returns the file changed, or null when it already looks there or the emulator is not the Model 2 Emulator.
    /// </summary>
    public static string? Prepare(string? executablePath, string? romPath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath)
            || string.IsNullOrWhiteSpace(romPath) || !Path.IsPathFullyQualified(romPath))
            return null;
        var executable = Path.GetFullPath(executablePath);
        var emulator = Path.GetDirectoryName(executable);
        var roms = Path.GetDirectoryName(Path.GetFullPath(romPath));
        if (emulator is null || roms is null || !DisplayResolution.IsLocalDirectory(emulator) || !Directory.Exists(roms)
            || Path.GetFileName(executable).ToLowerInvariant() is not ("emulator.exe" or "emulator_multicpu.exe")
            || !DisplayResolution.IsModel2Folder(emulator))
            return null;
        return DisplayResolution.Apply(Path.Combine(emulator, "EMULATOR.INI"), text => Model2RomDirs(text, emulator, roms, Path.GetFileName(romPath)));
    }

    private static readonly Regex DirLine = new(@"^(?<lead>\s*Dir(?<number>\d+)\s*=[ \t]*)(?<value>[^;\r\n]*?)(?<rest>\s*(;.*)?)$",
        RegexOptions.IgnoreCase);

    private static readonly Regex Header = new(@"^\s*\[(?<name>[^\]]*)\]");

    /// <summary>
    /// EMULATOR.INI whose [RomDirs] includes this folder: unchanged when a DirN or the emulator's own roms folder is
    /// already it; otherwise it takes the place of a DirN whose folder does not exist (a path from another PC), or
    /// the first free DirN. Written relative to the emulator, as the emulator's own, when that is at most two folders up.
    /// Also unchanged when the emulator already finds <paramref name="romFile"/> in a listed folder or its own roms
    /// folder: that is its own romset, and the game's path then leads to another emulator's (FBNeo's, say).
    /// </summary>
    public static string Model2RomDirs(string ini, string emulatorFolder, string romFolder, string? romFile = null)
    {
        var target = Normal(romFolder);
        var ownRoms = Path.Combine(emulatorFolder, "roms");
        if (target == Normal(ownRoms))
            return ini;
        if (!string.IsNullOrEmpty(romFile) && File.Exists(Path.Combine(ownRoms, romFile)))
            return ini;

        var newline = ini.Contains("\r\n") ? "\r\n" : "\n";
        var lines = ini.Replace("\r\n", "\n").Split('\n').ToList();
        var start = lines.FindIndex(line => Header.Match(line) is { Success: true } match
            && string.Equals(match.Groups["name"].Value.Trim(), "RomDirs", StringComparison.OrdinalIgnoreCase));
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(romFolder));
        // Relative within LaunchBox's own layout (Emulators\<name> to Games\<platform>), so the folder can move.
        var value = folder;
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(emulatorFolder)), Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase)
            && Path.GetRelativePath(emulatorFolder, folder) is var relative
            && relative.Split(Path.DirectorySeparatorChar).Count(part => part == "..") <= 2)
            value = relative;
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Length == 0)
                lines.RemoveAt(lines.Count - 1);
            lines.AddRange(["[RomDirs]", $"Dir1={value}", ""]);
            return string.Join(newline, lines);
        }
        var end = lines.FindIndex(start + 1, line => Header.IsMatch(line));
        if (end < 0)
            end = lines.Count;

        var used = new HashSet<int>();
        int? missing = null;
        var last = start;
        for (var index = start + 1; index < end; index++)
        {
            if (DirLine.Match(lines[index]) is not { Success: true } match
                || !int.TryParse(match.Groups["number"].Value, out var number))
                continue;
            var dir = match.Groups["value"].Value.Trim();
            if (dir.Length == 0)
                continue;
            used.Add(number);
            last = index;
            string full;
            try
            {
                full = Normal(Path.IsPathRooted(dir) ? dir : Path.Combine(emulatorFolder, dir));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }
            if (full == target)
                return ini;
            if (!string.IsNullOrEmpty(romFile) && File.Exists(Path.Combine(full, romFile)))
                return ini;
            if (missing is null && !Directory.Exists(full))
                missing = index;
        }

        if (missing is int replace && DirLine.Match(lines[replace]) is { Success: true } old)
        {
            lines[replace] = old.Groups["lead"].Value + value + old.Groups["rest"].Value;
            return string.Join(newline, lines);
        }
        var free = Enumerable.Range(1, MaxDirs).FirstOrDefault(number => !used.Contains(number));
        if (free == 0)
            return ini;
        lines.Insert(last + 1, $"Dir{free}={value}");
        return string.Join(newline, lines);
    }

    private static string Normal(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).ToUpperInvariant();
}
