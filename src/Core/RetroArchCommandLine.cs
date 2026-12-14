using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// RetroArch reads the plugin's pad settings (see <see cref="LaunchPreparation.OverlayName"/>) only through
/// --appendconfig on its command line, so a new LaunchBox install gets it added to RetroArch's command lines.
/// </summary>
public static partial class RetroArchCommandLine
{
    [GeneratedRegex("""\s*--appendconfig\s+(?:"[^"]*"|\S+)""", RegexOptions.IgnoreCase)]
    private static partial Regex AppendConfig();

    /// <summary>
    /// The command line with --appendconfig for the overlay at <paramref name="overlay"/>: unchanged when it has it,
    /// an earlier path of the overlay (another LaunchBox folder) replaced, else added at the end. Other
    /// --appendconfig files stay; RetroArch takes one --appendconfig, so the overlay joins them with "|".
    /// </summary>
    public static string WithOverlay(string? commandLine, string overlay)
    {
        var line = (commandLine ?? "").Trim();
        var match = AppendConfig().Match(line);
        if (!match.Success)
            return (line.Length == 0 ? "" : line + " ") + $"--appendconfig \"{overlay}\"";

        var value = match.Value.Trim()["--appendconfig".Length..].Trim().Trim('"');
        var files = value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(file => !Path.GetFileName(file).Equals(LaunchPreparation.OverlayName, StringComparison.OrdinalIgnoreCase))
            .Append(overlay).ToList();
        var replaced = $" --appendconfig \"{string.Join("|", files)}\"";
        return (line[..match.Index] + replaced + line[(match.Index + match.Length)..]).Trim();
    }

    /// <summary>True when the command line already makes RetroArch read the overlay at <paramref name="overlay"/>.</summary>
    public static bool HasOverlay(string? commandLine, string overlay) =>
        string.Equals(WithOverlay(commandLine, overlay), (commandLine ?? "").Trim(), StringComparison.Ordinal);
}
