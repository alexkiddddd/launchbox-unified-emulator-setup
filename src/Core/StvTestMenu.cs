using System.Text;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// The test menu of Sega ST-V (Titan) games in RetroArch's Kronos core, as in the other arcade emulators: Start held 2 s
/// presses Test and the right face button Service (see <see cref="TestHold"/>), keys 0 and 9. Kronos reads them on
/// RetroPad L2 and R2 (and Pause on L3), so in these games the keys go there and the pad's own L2, R2 and L3 do nothing.
/// RetroArch saves the keys on exit, so the next game of another kind gets the player's own keys back.
/// </summary>
public static class StvTestMenu
{
    public const string Option = "RetroArchStvService";

    private static readonly (string Id, string Key)[] Keys = [("l2", "num0"), ("r2", "num9")];

    /// <summary>Kronos with a zip: it only takes zips as ST-V romsets (Saturn games are cue, chd and the like).</summary>
    public static bool IsStv(string? corePath, string? rom) => corePath is not null && RetroArchVideo.CoreId(corePath) == "kronos"
        && string.Equals(Path.GetExtension(rom ?? ""), ".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The pad overlay for this game. The player's own L2 and R2 keys, if any, are noted in it as comments for as long
    /// as retroarch.cfg may hold the plugin's.
    /// </summary>
    /// <param name="previous">The last game's overlay, with those notes.</param>
    /// <param name="config">retroarch.cfg's text.</param>
    public static string Apply(string overlay, string previous, string config, bool stv)
    {
        var result = overlay;
        var notes = new StringBuilder();
        foreach (var (id, key) in Keys)
        {
            var name = "input_player1_" + id;
            var saved = RetroArchVideo.Value(config, name);
            var ours = saved == key;
            var own = ours ? RetroArchVideo.Value(previous, Note(id)) ?? "nul" : saved ?? "nul";
            if (!stv && !ours)
                continue;
            result = RetroArchVideo.SetValue(result, name, stv ? key : own);
            notes.Append(Note(id)).Append(" = \"").Append(own).Append("\"\n");
        }
        if (stv && RetroArchVideo.Value(overlay, "input_player1_l2_btn") is not null) // no pad: its binds stay as saved
            foreach (var bind in new[] { "l2_btn", "l2_axis", "r2_btn", "r2_axis", "l3_btn", "l3_axis" })
                result = RetroArchVideo.SetValue(result, "input_player1_" + bind, "nul");
        if (notes.Length > 0)
            result = (result.EndsWith('\n') ? result : result + "\n") + notes;
        return result;
    }

    private static string Note(string id) => "# player's own key " + id;
}
