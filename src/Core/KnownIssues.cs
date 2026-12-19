using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

/// <summary>A notice shown for one game launch: when, which game, and the text the player saw.</summary>
/// <summary>Emulator: its kind as in <see cref="GameControls"/> (the page that shows the notice), null in older files.</summary>
public sealed record KnownIssueNotice(DateTime When, string Game, string Text, string? Emulator = null);

/// <summary>
/// Problems some games show with an emulator's factory settings that are not about input, so the plugin only tells
/// the player how to fix them and never changes the files. Each entry checks whether the problem can still happen,
/// so the notice stops once the player has fixed it.
/// </summary>
public static class KnownIssues
{
    public const string FileName = "known-issues.json";
    private const int Kept = 10;

    /// <summary>A notice to show: the text key and the values for its placeholders.</summary>
    public sealed record Issue(string Key, string[] Values);

    /// <summary>
    /// Problems found in testing that no setting fixes (the emulator's own, or the pad's), as text keys: always listed
    /// in the settings window, and noted when such a game starts.
    /// </summary>
    public static readonly IReadOnlyList<string> Limits = ["LimitLaMachineguns", "LimitBassReel", "LimitSwitchLeds"];

    /// <summary>The limits of one emulator (its kind as in <see cref="GameControls"/>); with null, the ones of no emulator.</summary>
    public static IReadOnlyList<string> LimitsFor(string? emulator) => Limits.Where(limit =>
        (limit is "LimitLaMachineguns" or "LimitBassReel" ? GameControls.Supermodel : null) == emulator).ToList();

    /// <summary>The notices that apply to this launch.</summary>
    public static IReadOnlyList<Issue> Check(string? executablePath, string? gamePath)
    {
        var issues = new List<Issue>();
        if (string.IsNullOrWhiteSpace(executablePath) || string.IsNullOrWhiteSpace(gamePath)
            || !Path.IsPathFullyQualified(executablePath) || Path.GetDirectoryName(executablePath) is not { } emulator)
            return issues;
        var rom = Path.GetFileNameWithoutExtension(gamePath).ToLowerInvariant();

        var config = Path.Combine(emulator, "Config", "Supermodel.ini");
        if (File.Exists(config) || File.Exists(Path.Combine(emulator, "Config", "Supermodel.base.ini")))
        {
            // Daytona USA 2 leaves the factory with Link ID set for linked cabinets, and stops with "network board
            // not present". Its settings block is written once the test menu is saved, so until then the NVRAM has
            // only the ROM's own "M3SEGA" mark.
            if (rom is "daytona2" or "dayto2pe" && !HasSavedSettings(Path.Combine(emulator, "NVRAM", rom + ".nv")))
                issues.Add(new Issue("IssueDaytona2LinkId", [TestKey(config)]));
            if (rom is "lamachin")
                issues.Add(new Issue("LimitLaMachineguns", []));
            if (SupermodelProfile.IsFishing(rom))
                issues.Add(new Issue("LimitBassReel", []));
        }
        return issues;
    }

    /// <summary>Keeps the last notices for the settings window.</summary>
    public static void Remember(string pluginDirectory, string game, string text, DateTime when, string? emulator = null)
    {
        var path = Path.Combine(pluginDirectory, FileName);
        var notices = Recent(pluginDirectory).Where(notice => notice.Game != game || notice.Text != text).ToList();
        notices.Insert(0, new KnownIssueNotice(when, game, text, emulator));
        File.WriteAllText(path, JsonSerializer.Serialize(notices.Take(Kept), new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>The last notices, newest first; empty when there are none or the file cannot be read.</summary>
    public static IReadOnlyList<KnownIssueNotice> Recent(string pluginDirectory)
    {
        try
        {
            var path = Path.Combine(pluginDirectory, FileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<List<KnownIssueNotice>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    internal static bool HasSavedSettings(string nvram)
    {
        if (!File.Exists(nvram))
            return false;
        var bytes = File.ReadAllBytes(nvram);
        var marks = 0;
        // The backup RAM is stored with its bytes in pairs: "M3", "SE", "GA" four bytes apart.
        for (var i = 0; i + 9 < bytes.Length; i++)
            if (bytes[i] == 'M' && bytes[i + 1] == '3' && bytes[i + 4] == 'S' && bytes[i + 5] == 'E'
                && bytes[i + 8] == 'G' && bytes[i + 9] == 'A' && ++marks == 2)
                return true;
        return false;
    }

    /// <summary>The keyboard key bound to Test in Supermodel.ini (for example "6"), or "Test" when none is.</summary>
    internal static string TestKey(string config)
    {
        try
        {
            if (File.Exists(config))
                foreach (var line in File.ReadLines(config))
                {
                    var parts = line.Split('=', 2);
                    if (parts.Length == 2 && parts[0].Trim().Equals("InputTestA", StringComparison.OrdinalIgnoreCase))
                        foreach (var token in parts[1].Trim().Trim('"').Split(','))
                            if (token.Trim().StartsWith("KEY_", StringComparison.OrdinalIgnoreCase))
                                return token.Trim()[4..];
                }
        }
        catch (IOException)
        {
        }
        return "Test";
    }
}
