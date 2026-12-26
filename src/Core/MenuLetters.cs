namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// In menus, a Nintendo pad's A selects and its B goes back, as on a Switch, though A is on the right: Big Box's (see
/// <see cref="BigBoxNavigation.ReadMap"/>) and RetroArch's own. In games buttons go by position either way.
/// RetroArch saves the setting on exit, so with another pad the next game gets the player's own back.
/// </summary>
public static class MenuLetters
{
    public const string Option = "MenuNintendoLetters";

    /// <summary>RetroArch: "false" is A (the RetroPad's right button) for OK, "true" is B (the bottom one).</summary>
    private const string Setting = "menu_swap_ok_cancel_buttons";
    private const string Note = "# player's own " + Setting;

    /// <summary>
    /// The pad overlay for this launch. The player's own choice is noted in it as a comment for as long as retroarch.cfg
    /// may hold the plugin's.
    /// </summary>
    /// <param name="previous">The last game's overlay, with that note.</param>
    /// <param name="config">retroarch.cfg's text. Without the setting in it (never saved by RetroArch) nothing changes.</param>
    /// <param name="byLetter">The option is on and the game is played with a Nintendo pad.</param>
    /// <param name="remap">The system's button changes: with A and B exchanged, the pad's A is the RetroPad's B.</param>
    public static string Apply(string overlay, string previous, string config, bool byLetter,
        IReadOnlyDictionary<string, string>? remap = null)
    {
        if (RetroArchVideo.Value(config, Setting) is not { } saved)
            return overlay;
        var noted = RetroArchVideo.Value(previous, Note);
        var own = noted ?? saved;
        var value = !byLetter ? own
            : (remap?.GetValueOrDefault("a") ?? "a") == "a" ? "false"
            : remap!.GetValueOrDefault("b") == "a" ? "true" : own;
        if (value == own && saved == own)
            return overlay;
        overlay = RetroArchVideo.SetValue(overlay, Setting, value);
        return (overlay.EndsWith('\n') ? overlay : overlay + "\n") + Note + " = \"" + own + "\"\n";
    }
}
