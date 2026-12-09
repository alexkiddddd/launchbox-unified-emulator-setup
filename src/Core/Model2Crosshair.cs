using System.Text;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// The Model 2 Emulator's light-gun scripts draw each player's sight from artwork\crosshairs: the styles are listed in
/// crosshairs.lst, and &lt;rom&gt;.cfg holds player 1's style, player 2's style and whether sights show (one per line).
/// The stock sights are thin and dark at 64 pixels, so a gyro-aimed game gets the plugin's bold sight for player 1,
/// player 2's sight hidden, and sights on. The first cfg changed is kept once as .original.
/// </summary>
public static class Model2Crosshair
{
    public const string Style = "unified";
    private const string Hidden = "empty";

    /// <summary>The cfg's lines for the game, or null when its file is not one of these three-line files.</summary>
    public static string? Render(IReadOnlyList<string> styles, string current)
    {
        var lines = current.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var own = styles.ToList().FindIndex(style => style.Trim() == Style);
        var hidden = styles.ToList().FindIndex(style => style.Trim() == Hidden);
        if (lines.Length != 3 || own < 0)
            return null;
        return $"{own + 1}\r\n{(hidden < 0 ? lines[1] : (hidden + 1).ToString())}\r\n1";
    }

    /// <summary>Sets the game's sight in the emulator folder; false when the game has no sight settings.</summary>
    public static bool Apply(string emulatorDirectory, string rom)
    {
        var folder = Path.Combine(emulatorDirectory, "artwork", "crosshairs");
        var list = Path.Combine(folder, "crosshairs.lst");
        var cfg = Path.Combine(folder, Model2Input.ParentOf(rom) + ".cfg");
        if (!File.Exists(list) || !File.Exists(cfg))
            return false;

        var image = Image();
        foreach (var player in new[] { "1", "2" })
        {
            var path = Path.Combine(folder, Style + player + ".png");
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(image))
                File.WriteAllBytes(path, image);
        }

        var listText = File.ReadAllText(list, Encoding.Latin1);
        var styles = listText.Replace("\r\n", "\n").Split('\n').Where(line => line.Trim().Length > 0).ToList();
        if (!styles.Any(style => style.Trim() == Style))
        {
            // Added last, so the stock styles keep their numbers in other games' cfg files.
            var newline = listText.Contains("\r\n") ? "\r\n" : "\n";
            File.WriteAllText(list, listText.TrimEnd('\r', '\n') + newline + Style + newline, Encoding.Latin1);
            styles.Add(Style);
        }

        var current = File.ReadAllText(cfg, Encoding.Latin1);
        if (Render(styles, current) is not { } wanted)
            return false;
        if (current.TrimEnd() == wanted)
            return true;
        var original = cfg + ".original";
        if (!File.Exists(original))
            File.Copy(cfg, original);
        File.WriteAllText(cfg, wanted, Encoding.Latin1);
        return true;
    }

    private static byte[] Image()
    {
        using var stream = typeof(Model2Crosshair).Assembly.GetManifestResourceStream("model2-crosshair.png")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
