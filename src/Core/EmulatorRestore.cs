using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Undoing the plugin for one emulator: every file it changed goes back to the .original kept beside it before its
/// first change, and the emulator is paused (paused-emulators.json in the plugin folder), so the plugin leaves it
/// alone until it is turned back on. Files the plugin made from nothing stay: nothing reads them once it is paused.
/// </summary>
public static class EmulatorRestore
{
    public const string FileName = "paused-emulators.json";
    public const string Extension = ".original";

    /// <summary>The emulator kind for an executable (as in <see cref="GameControls"/>, RetroArch included), or null.</summary>
    public static string? KindOf(string? executablePath) =>
        string.Equals(Path.GetFileName(executablePath ?? ""), "retroarch.exe", StringComparison.OrdinalIgnoreCase)
            ? GameControls.RetroArch : GameControls.EmulatorFor(executablePath);

    /// <summary>The paused emulator kinds; none when the file is missing or unreadable.</summary>
    public static IReadOnlySet<string> Paused(string pluginDirectory)
    {
        var path = Path.Combine(pluginDirectory, FileName);
        try
        {
            return File.Exists(path) && JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) is { } kinds
                ? kinds.ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new HashSet<string>();
        }
    }

    public static bool IsPaused(string pluginDirectory, string? kind) => kind is not null && Paused(pluginDirectory).Contains(kind);

    public static void SetPaused(string pluginDirectory, string kind, bool paused)
    {
        var kinds = Paused(pluginDirectory).ToHashSet(StringComparer.Ordinal);
        if (!(paused ? kinds.Add(kind) : kinds.Remove(kind)))
            return;
        var path = Path.Combine(pluginDirectory, FileName);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(kinds.Order(StringComparer.Ordinal).ToArray()));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The .original copies under these folders (linked folders not followed), each with the file it restores.</summary>
    public static IReadOnlyList<(string Original, string Target)> Find(IEnumerable<string> folders)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
        };
        return folders.Where(Directory.Exists).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*" + Extension, options))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(original => (original, original[..^Extension.Length]))
            .OrderBy(pair => pair.Item2, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Puts each original back over its file and removes the copy; returns the files restored.</summary>
    public static IReadOnlyList<string> Restore(IEnumerable<(string Original, string Target)> pairs)
    {
        var restored = new List<string>();
        foreach (var (original, target) in pairs)
        {
            if (!File.Exists(original))
                continue;
            File.Copy(original, target, overwrite: true);
            File.Delete(original);
            restored.Add(target);
        }
        return restored;
    }
}
