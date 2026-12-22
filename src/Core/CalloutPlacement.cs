using System.Runtime.CompilerServices;

namespace UnifiedEmulatorSetup.Core;

/// <summary>Which column a button's box is in, beside a controller drawing in the Buttons tab.</summary>
public enum CalloutSide { Left, Right }

/// <summary>A button in a drawing: the centre and half-size of the oval inside its bounds.</summary>
public readonly record struct CalloutButton(double X, double Y, double RadiusX, double RadiusY)
{
    /// <summary>How far a point is from the centre, 1 being the oval's edge.</summary>
    internal double Reach(double x, double y) =>
        double.Hypot((x - X) / Math.Max(RadiusX, 1), (y - Y) / Math.Max(RadiusY, 1));
}

/// <summary>A box's place in its column and its line, from the box to the button's edge.</summary>
public sealed record CalloutLink(double Start, IReadOnlyList<(double X, double Y)> Line);

/// <summary>
/// Places the Buttons tab's boxes in two tidy columns, one each side of the controller drawing, and joins each to its
/// button with a line of level and 45-degree pieces, like the control cards of arcade games.
/// </summary>
public static class CalloutPlacement
{
    private const double Stub = 14, Overlap = 500, Crossing = 3000, OverButton = 2000, Bend = 12, Upright = 80;
    private const int Rounds = 20000;

    /// <summary>
    /// The side of the drawing the button is on; an arcade panel's buttons all go on the right, away from its joystick.
    /// </summary>
    public static CalloutSide SideOf(string art, string id, double x, double width) =>
        id != "stick" && art.StartsWith("arcade-", StringComparison.Ordinal) && art is not ("arcade-gun" or "arcade-drive") || x >= width / 2
            ? CalloutSide.Right : CalloutSide.Left;

    /// <summary>
    /// The boxes of one column, in the order of <paramref name="buttons"/>: how high each goes and the way its line
    /// goes, chosen so that lines do not cross and keep off the other buttons, then for short lines with few bends.
    /// The same buttons always give the same result.
    /// </summary>
    /// <param name="buttons">This column's buttons.</param>
    /// <param name="others">The drawing's other buttons, for the lines to keep off.</param>
    /// <param name="edge">Where the boxes end and the lines start, across.</param>
    /// <param name="box">The height of a box.</param>
    /// <param name="min">The column's top.</param>
    /// <param name="max">The column's bottom (more boxes than fit run past it).</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static IReadOnlyList<CalloutLink> Column(IReadOnlyList<CalloutButton> buttons, IReadOnlyList<CalloutButton> others,
        double edge, double box, double gap, double min, double max)
    {
        var count = buttons.Count;
        if (count == 0)
            return [];
        var pitch = box + gap;
        max = Math.Max(max, min + count * pitch - gap);

        // Heights a box may have (one box past either end if it must): level with a button, where the plain spread puts one, halfway through a narrow gap
        // between two buttons, or on a fine grid.
        var all = buttons.Concat(others).ToList();
        var gaps = all.SelectMany(above => all.Select(below => (Top: above.Y + above.RadiusY, Bottom: below.Y - below.RadiusY)))
            .Where(space => space.Bottom - space.Top is > 6 and < 40).Select(space => (space.Top + space.Bottom) / 2).Distinct().ToList();
        var sorted = buttons.Select(button => button.Y).Order().ToList();
        var heights = Spread(sorted, sorted.Select(_ => box).ToList(), gap, min, max).Select(start => start + box / 2)
            .Concat(sorted).Concat(gaps).Concat(Enumerable.Range(-4, (int)((max - min - box) / (pitch / 4)) + 9).Select(n => min + box / 2 + n * pitch / 4))
            .Where(y => y >= min + box / 2 - pitch - 0.001 && y <= max - box / 2 + pitch + 0.001).Select(y => Math.Round(y, 1)).Distinct().Order().ToArray();

        // Every way from every height to every button, with what it costs by itself.
        var ways = new List<(double X, double Y)>[count][];
        var costs = new double[count][];
        for (var button = 0; button < count; button++)
        {
            var avoid = buttons.Where((_, i) => i != button).Concat(others).ToList();
            ways[button] = heights.SelectMany(y => Ways(edge, y, buttons[button], gaps)).ToArray();
            costs[button] = ways[button].Select(line => Length(line) + Bend * line.Count + OverButton * avoid.Count(other => Touches(line, other))
                + Math.Abs(line[0].Y - buttons[button].Y) / 2 + Past(line[0].Y) + (line.Count > 2 && line[^1].X == line[^2].X ? Upright : 0)).ToArray();
        }
        // Whether two lines cross, worked out once: 0 not yet, 1 no, 2 yes.
        var first = new int[count + 1];
        for (var i = 0; i < count; i++)
            first[i + 1] = first[i] + ways[i].Length;
        var known = new byte[first[count] * first[count]];
        var nearest = Enumerable.Range(0, count).Select(i => heights.ToDictionary(y => y, y =>
            Enumerable.Range(0, ways[i].Length).Where(way => ways[i][way][0].Y == y).MinBy(way => costs[i][way]))).ToArray();

        // Simulated annealing, a few times over with fixed seeds: one box moves, or one takes another's height and those
        // between shift along; worse layouts are taken less and less often. Then single moves until none helps.
        var chosen = new int[count];
        int[] best = [];
        var least = double.MaxValue;
        for (var seed = 1; seed <= 4; seed++)
        {
            var random = new Random(seed);
            for (var i = 0; i < count; i++)
                chosen[i] = Nearest(i, buttons[i].Y);
            var total = Total();
            for (var round = 0; round < Rounds; round++)
            {
                var heat = 600 * Math.Pow(0.005, (double)round / Rounds);
                var one = random.Next(count);
                if (round % 4 != 0)
                {
                    var (old, before) = (chosen[one], Around(one));
                    chosen[one] = random.Next(ways[one].Length);
                    var change = Around(one) - before;
                    if (change <= 0 || random.NextDouble() < Math.Exp(-change / heat))
                        total += change;
                    else
                        chosen[one] = old;
                    continue;
                }
                var kept = (int[])chosen.Clone();
                var order = Enumerable.Range(0, count).OrderBy(Height).ToList();
                var levels = order.Select(Height).ToList();
                order.Remove(one);
                order.Insert(random.Next(count), one);
                for (var i = 0; i < count; i++)
                    if (Height(order[i]) != levels[i])
                        chosen[order[i]] = Nearest(order[i], levels[i]);
                var moved = Total();
                if (moved <= total || random.NextDouble() < Math.Exp((total - moved) / heat))
                    total = moved;
                else
                    chosen = kept;
            }
            for (var better = true; better;)
            {
                better = false;
                for (var i = 0; i < count; i++)
                {
                    var (keep, cost) = (chosen[i], Around(i));
                    for (var way = 0; way < ways[i].Length; way++)
                    {
                        chosen[i] = way;
                        if (Around(i) < cost - 0.001)
                            (keep, cost, better) = (way, Around(i), true);
                    }
                    chosen[i] = keep;
                }
            }
            if (Total() < least - 0.001)
                (least, best) = (Total(), (int[])chosen.Clone());
        }
        return best.Select((way, i) => new CalloutLink(ways[i][way][0].Y - box / 2, ways[i][way])).ToList();

        double Height(int i) => ways[i][chosen[i]][0].Y;

        double Past(double y) => Math.Max(Math.Max(min + box / 2 - y, y - max + box / 2), 0) is > 0.5 and var past ? 150 + 2 * past : 0;

        // The cheapest way for a button from the height nearest to this one.
        int Nearest(int button, double y) =>
            nearest[button].TryGetValue(y, out var way) ? way : nearest[button][heights.MinBy(height => Math.Abs(height - y))];

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        double Around(int i)
        {
            var sum = costs[i][chosen[i]];
            for (var j = 0; j < count; j++)
                if (j != i)
                    sum += Pair(i, j);
            return sum;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        double Total()
        {
            var sum = 0.0;
            for (var i = 0; i < count; i++)
            {
                sum += costs[i][chosen[i]];
                for (var j = 0; j < i; j++)
                    sum += Pair(j, i);
            }
            return sum;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        double Pair(int i, int j)
        {
            if (i > j)
                (i, j) = (j, i);
            var (one, two) = (ways[i][chosen[i]], ways[j][chosen[j]]);
            var apart = Math.Abs(one[0].Y - two[0].Y);
            if (apart < pitch - 0.1)
                return Overlap * (1 + pitch - apart);
            ref var cross = ref known[(first[i] + chosen[i]) * first[count] + first[j] + chosen[j]];
            if (cross == 0)
                cross = Cross(one, two) ? (byte)2 : (byte)1;
            return cross == 2 ? Crossing : 0;
        }
    }

    // Level from the box, 45 degrees up or down to the button's height, level again: the slope as early, as late and in
    // between (steeper when the button is nearer across than down). The last level piece may also run in a gap between two
    // buttons and meet this one off its middle. Or level to the button's middle and straight up or down.
    private static IEnumerable<List<(double X, double Y)>> Ways(double x, double y, CalloutButton button,
        IReadOnlyList<double> gaps)
    {
        var toward = button.X >= x ? 1 : -1;
        var across = Math.Max(Math.Abs(button.X - x) - Stub, 1);
        foreach (var level in gaps.Where(gap => Math.Abs(gap - button.Y) < button.RadiusY * 0.9).Prepend(button.Y))
        {
            var down = level - y;
            if (Math.Abs(down) < 0.5)
            {
                yield return Trim([(x, y), (button.X, y)], button);
                continue;
            }
            var slope = Math.Min(Math.Abs(down), across);
            var steps = across - slope < 1 ? 1 : 6;
            for (var step = 0; step < steps; step++)
            {
                var from = x + toward * (Stub + (across - slope) * step / Math.Max(steps - 1, 1));
                yield return Trim([(x, y), (from, y), (from + toward * slope, level), (button.X, level)], button);
            }
        }
        if (Math.Abs(button.Y - y) > button.RadiusY + 8)
            yield return Trim([(x, y), (button.X, y), (button.X, button.Y)], button);
    }

    // Ends the line where it reaches the button's oval.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static List<(double X, double Y)> Trim(List<(double X, double Y)> line, CalloutButton button)
    {
        var result = new List<(double X, double Y)> { line[0] };
        for (var i = 1; i < line.Count; i++)
        {
            var (from, to) = (line[i - 1], line[i]);
            if (Math.Abs(from.X - to.X) + Math.Abs(from.Y - to.Y) < 0.5)
                continue;
            if (button.Reach(to.X, to.Y) > 1)
            {
                result.Add(to);
                continue;
            }
            double outside = 0, inside = 1;
            for (var n = 0; n < 24; n++)
            {
                var middle = (outside + inside) / 2;
                if (button.Reach(from.X + (to.X - from.X) * middle, from.Y + (to.Y - from.Y) * middle) > 1)
                    outside = middle;
                else
                    inside = middle;
            }
            result.Add((from.X + (to.X - from.X) * inside, from.Y + (to.Y - from.Y) * inside));
            break;
        }
        return result;
    }

    private static double Length(List<(double X, double Y)> line) =>
        line.Zip(line.Skip(1), (a, b) => double.Hypot(a.X - b.X, a.Y - b.Y)).Sum();

    /// <summary>Whether a line goes over a button (or within a few units of its edge).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static bool Touches(IReadOnlyList<(double X, double Y)> line, CalloutButton button)
    {
        // In units of the oval's radii it is a circle: near enough when a piece passes within 1 of its middle.
        double wide = button.RadiusX + 3, tall = button.RadiusY + 3;
        for (var i = 1; i < line.Count; i++)
        {
            double ax = (line[i - 1].X - button.X) / wide, ay = (line[i - 1].Y - button.Y) / tall;
            double dx = (line[i].X - button.X) / wide - ax, dy = (line[i].Y - button.Y) / tall - ay;
            var length = dx * dx + dy * dy;
            var along = length == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / length, 0, 1);
            double x = ax + dx * along, y = ay + dy * along;
            if (x * x + y * y < 1)
                return true;
        }
        return false;
    }

    /// <summary>Whether two lines cross, touch or run on top of each other.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static bool Cross(IReadOnlyList<(double X, double Y)> one, IReadOnlyList<(double X, double Y)> two)
    {
        for (var i = 1; i < one.Count; i++)
            for (var j = 1; j < two.Count; j++)
                if (Meet(one[i - 1], one[i], two[j - 1], two[j]))
                    return true;
        return false;

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        static bool Meet((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
        {
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X)
                || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y))
                return false;
            return Turn(a, b, c) * Turn(a, b, d) <= 0 && Turn(c, d, a) * Turn(c, d, b) <= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) =>
            (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    }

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
