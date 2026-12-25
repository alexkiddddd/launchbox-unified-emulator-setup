namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// One controller drawing and which of its buttons each button on the player's (Xbox-layout) pad drives.
/// Map keys are the source ids in <see cref="ButtonLayouts.Sources"/>; values are data-btn ids in the art file.
/// </summary>
public sealed record ButtonLayout(string Name, string Art, IReadOnlyDictionary<string, string[]> Map, string NoteKey);

/// <summary>
/// The button tables the Buttons tab shows. They describe what the plugin's generated configuration
/// actually does: RetroArch cores use their RetroPad defaults (matched by position), Dolphin uses
/// DolphinProfile's tables, Supermodel uses SupermodelProfile's bindings.
/// </summary>
public static class ButtonLayouts
{
    public const string SourceArt = "xbox";

    public static readonly string[] Sources = ["lt", "rt", "lb", "rb", "ls", "rs", "dpad", "view", "menu", "y", "x", "b", "a"];

    public static readonly IReadOnlyList<ButtonLayout> Consoles =
    [
        new("NES", "nes", M(("a", "B"), ("b", "A"), ("view", "select"), ("menu", "start"), ("dpad", "dpad"), ("ls", "dpad")), "NoteDefault"),
        new("Master System", "sms", M(("a", "b1"), ("b", "b2"), ("dpad", "dpad"), ("ls", "dpad")), "NoteSms"),
        new("SNES", "snes", M(("a", "B"), ("b", "A"), ("x", "Y"), ("y", "X"), ("lb", "L"), ("rb", "R"),
            ("view", "select"), ("menu", "start"), ("dpad", "dpad"), ("ls", "dpad")), "NoteDefault"),
        new("Mega Drive", "md", M(("x", "A"), ("a", "B"), ("b", "C"), ("lb", "X"), ("y", "Y"), ("rb", "Z"),
            ("view", "mode"), ("menu", "start"), ("dpad", "dpad"), ("ls", "dpad")), "NoteDefault"),
        new("Nintendo 64", "n64", new Dictionary<string, string[]>
        {
            ["a"] = ["A"], ["x"] = ["B"], ["lt"] = ["Z"], ["lb"] = ["L"], ["rb"] = ["R"], ["menu"] = ["start"],
            ["ls"] = ["stick"], ["rs"] = ["cu", "cl", "cr", "cd"], ["dpad"] = ["dpad"]
        }, "NoteN64"),
        new("PlayStation", "ps", M(("a", "cro"), ("b", "cir"), ("x", "sq"), ("y", "tri"), ("lb", "L1"), ("rb", "R1"),
            ("lt", "L2"), ("rt", "R2"), ("view", "select"), ("menu", "start"), ("dpad", "dpad"), ("ls", "l3"), ("rs", "r3")), "NoteDefault"),
        // The DualShock 2 has the DualShock's shape; PCSX2 gets the same table from Pcsx2Profile.
        new("PlayStation 2", "ps", M(("a", "cro"), ("b", "cir"), ("x", "sq"), ("y", "tri"), ("lb", "L1"), ("rb", "R1"),
            ("lt", "L2"), ("rt", "R2"), ("view", "select"), ("menu", "start"), ("dpad", "dpad"), ("ls", "l3"), ("rs", "r3")), "NoteDefault"),
        new("GameCube", "gc", M(("a", "A"), ("b", "B"), ("x", "X"), ("y", "Y"), ("rb", "Z"), ("lt", "L"), ("rt", "R"),
            ("ls", "stick"), ("rs", "C"), ("dpad", "dpad"), ("menu", "start")), "NoteDefault"),
        new("Wii", "wii", new Dictionary<string, string[]>
        {
            ["a"] = ["A"], ["b"] = ["B"], ["x"] = ["one"], ["y"] = ["two"], ["menu"] = ["plus"], ["view"] = ["minus"],
            ["rs"] = ["ir", "home"], ["lb"] = ["C"], ["lt"] = ["Z"], ["rb"] = ["shake"], ["rt"] = ["shake"],
            ["ls"] = ["nstick"], ["dpad"] = ["dpad"]
        }, "NoteWii")
    ];

    /// <summary>
    /// Arcade controls; Name is a Texts key. One general panel for every game played with buttons (numbered as they sit, the
    /// note says what they are in the best-known games): the button changes are one set for the whole arcade. Driving
    /// games have controls of their own; light-gun games play with this panel's buttons and the gyro.
    /// </summary>
    public static readonly IReadOnlyList<ButtonLayout> Arcade =
    [
        new("ArcadePanel", "arcade-panel", M(("x", "b1"), ("y", "b2"), ("lb", "b3"), ("lt", "b4"), ("a", "b5"), ("b", "b6"), ("rb", "b7"), ("rt", "b8"),
            ("menu", "start"), ("view", "coin"), ("dpad", "stick"), ("ls", "stick")), "NotePanel"),
        new("ArcadeDrive", "arcade-drive", M(("ls", "wheel"), ("rt", "gas"), ("lt", "brake"), ("rs", "gear"), ("rb", "shiftup"), ("lb", "shiftdown"),
            ("y", "v1"), ("a", "v2"), ("x", "v3"), ("b", "v4"), ("menu", "start"), ("view", "coin")), "NoteDrive")
    ];

    /// <summary>
    /// The general panel while FBNeo's Modern buttons are on (see <see cref="RetroArchVideo.FbneoPads"/>): on an arcade
    /// stick's two rows, the third column is RB and RT and the fourth LB and LT.
    /// </summary>
    public static readonly ButtonLayout ArcadeModern =
        new("ArcadePanel", "arcade-panel", M(("x", "b1"), ("y", "b2"), ("rb", "b3"), ("lb", "b4"), ("a", "b5"), ("b", "b6"), ("rt", "b7"), ("lt", "b8"),
            ("menu", "start"), ("view", "coin"), ("dpad", "stick"), ("ls", "stick")), "NotePanelModern");

    public static bool IsArcade(ButtonLayout layout) => layout == ArcadeModern || Arcade.Contains(layout);

    /// <summary>The source button that drives a target button, for clicks on the console drawing.</summary>
    public static string? SourceFor(ButtonLayout layout, string target) =>
        Sources.FirstOrDefault(source => layout.Map.TryGetValue(source, out var targets) && targets.Contains(target));

    private static Dictionary<string, string[]> M(params (string Source, string Target)[] pairs) =>
        pairs.ToDictionary(pair => pair.Source, pair => new[] { pair.Target });
}
