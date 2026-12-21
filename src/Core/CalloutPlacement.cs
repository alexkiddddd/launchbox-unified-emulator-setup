namespace UnifiedEmulatorSetup.Core;

/// <summary>Where a button's box goes around a controller drawing in the Buttons tab.</summary>
public enum CalloutSide { Top, Bottom, Left, Right }

/// <summary>
/// Places the Buttons tab's boxes around a controller drawing: Select/Start (and Coin, Mode, View, Menu) in a row
/// above it, the analogue sticks in a row below it, every other button beside it (see SideOf).
/// </summary>
public static class CalloutPlacement
{
    private static readonly HashSet<string> TopIds = ["select", "start", "coin", "mode", "view", "menu"];
    private static readonly HashSet<string> BottomIds = ["l3", "r3", "ls", "rs", "stick", "nstick", "wheel"];

    /// <summary>
    /// Select/Start go above the drawing (below it when they sit in its lower half, as on the light gun), the sticks
    /// below it, the rest on the side of the drawing they are on; an arcade panel's buttons all go on the right, away
    /// from its joystick.
    /// </summary>
    /// <param name="art">The drawing's file name (the GameCube's C is its C-stick; the Wii Nunchuk's C is a button).</param>
    /// <param name="x">The button's centre across the drawing.</param>
    /// <param name="y">The button's centre down the drawing.</param>
    public static CalloutSide SideOf(string art, string id, double x, double y, double width, double height) =>
        TopIds.Contains(id) ? y < height / 2 ? CalloutSide.Top : CalloutSide.Bottom
        : BottomIds.Contains(id) || art == "gc" && id == "C" ? CalloutSide.Bottom
        : art.StartsWith("arcade-", StringComparison.Ordinal) && art != "arcade-gun" || x >= width / 2 ? CalloutSide.Right
        : CalloutSide.Left;

    /// <summary>
    /// The order of the boxes down one side: by height, and buttons in a row (within <paramref name="row"/>) from the
    /// outside in, so their lines do not cross.
    /// </summary>
    public static double OrderDown(CalloutSide side, double x, double y, double row = 16) =>
        Math.Round(y / row) * 100000 + (side == CalloutSide.Right ? -x : x);

    /// <summary>
    /// Start positions for boxes in one row or column, in order, each as close to its button as it can be without
    /// overlapping the others (at least <paramref name="gap"/> apart) and inside [min, max] while they fit; when they
    /// do not fit they run past max.
    /// </summary>
    /// <param name="wanted">Each box's wanted centre (its button's), in order.</param>
    /// <param name="sizes">Each box's size along the row or column.</param>
    public static double[] Spread(IReadOnlyList<double> wanted, IReadOnlyList<double> sizes, double gap, double min, double max)
    {
        var count = wanted.Count;
        var start = new double[count];
        for (var i = 0; i < count; i++)
            start[i] = Math.Max(Math.Max(wanted[i] - sizes[i] / 2, min), i == 0 ? min : start[i - 1] + sizes[i - 1] + gap);
        for (var i = count - 1; i >= 0; i--)
            start[i] = Math.Min(start[i], i == count - 1 ? max - sizes[i] : start[i + 1] - gap - sizes[i]);
        if (count > 0 && start[0] < min)
            for (var i = 0; i < count; i++)
                start[i] = Math.Max(start[i], i == 0 ? min : start[i - 1] + sizes[i - 1] + gap);
        return start;
    }
}
