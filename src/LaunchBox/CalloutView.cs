using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UnifiedEmulatorSetup.Core;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>One button's box: the drawing's button id and the lines it shows (none: the button is not used).</summary>
internal sealed record Callout(string Id, IReadOnlyList<string> Lines);

/// <summary>
/// A controller drawing with a column of boxes on each side, one per button and joined to it by a dotted line (see
/// <see cref="CalloutPlacement"/>). Pointing at a box or its button highlights both.
/// </summary>
internal sealed class CalloutView
{
    private const double FontSize = 19, Gap = 10, ColumnGap = 46;
    // The places already worked out, so a drawing shown again (a button was changed) comes at once.
    private static readonly Dictionary<string, IReadOnlyList<CalloutLink>> Placed = [];
    private readonly Dictionary<string, (Rectangle Box, Polyline Line, Ellipse Dot)> parts = [];
    private readonly Brush line, faint, accent, changedLine;
    private readonly IReadOnlySet<string> changed;

    public Viewbox View { get; }

    /// <summary>The mouse came onto a box or button (its id) or left it (null).</summary>
    public event Action<string?>? Hovered;

    public event Action<string>? Clicked;

    public CalloutView(ControllerArt art, string artName, IReadOnlyList<Callout> callouts, Brush foreground,
        IReadOnlySet<string>? changed = null)
    {
        var colour = (foreground as SolidColorBrush)?.Color ?? Colors.White;
        line = new SolidColorBrush(Color.FromArgb(0x90, colour.R, colour.G, colour.B));
        faint = new SolidColorBrush(Color.FromArgb(0x10, colour.R, colour.G, colour.B));
        accent = new SolidColorBrush(Color.FromRgb(0x4D, 0x9F, 0xFF));
        changedLine = new SolidColorBrush(Color.FromRgb(0xF0, 0x96, 0x2A));
        this.changed = changed ?? new HashSet<string>();
        art.ButtonHovered += id => Hovered?.Invoke(id);
        art.ButtonClicked += id => Clicked?.Invoke(id);

        var drawing = art.Drawing;
        double width = drawing.Width, height = drawing.Height;
        // Buttons nothing presses are dimmed in the drawing and get no box; the lines still keep off them.
        var every = callouts.Select(callout => (Callout: callout, Bounds: art.BoundsOf(callout.Id)))
            .Where(item => item.Bounds is not null).Select(item => (item.Callout, Button: Oval(item.Bounds!.Value))).ToList();
        var columns = new[] { CalloutSide.Left, CalloutSide.Right }.Select(side =>
        {
            var mine = every.Where(item => item.Callout.Lines.Count > 0 && CalloutPlacement.SideOf(artName, item.Callout.Id, item.Button.X, width) == side).ToList();
            var boxes = mine.Select(item => Box(item.Callout, foreground)).ToList();
            foreach (var box in boxes)
                box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var tallest = boxes.Select(box => box.DesiredSize.Height).DefaultIfEmpty(0).Max();
            var key = $"{artName}|{side}|{tallest}|{string.Join(",", mine.Select(item => item.Callout.Id))}";
            if (!Placed.TryGetValue(key, out var links))
                Placed[key] = links = CalloutPlacement.Column(mine.Select(item => item.Button).ToList(), every.Except(mine).Select(item => item.Button).ToList(),
                    side == CalloutSide.Left ? -ColumnGap : width + ColumnGap, tallest, Gap, 0, height);
            return (Side: side, Mine: mine, Boxes: boxes, Links: links, Height: tallest,
                Width: boxes.Count == 0 ? 0 : boxes.Max(box => box.DesiredSize.Width) + ColumnGap);
        }).ToList();
        // The same room on both sides, so the drawing stays in the middle.
        var room = columns.Max(column => column.Width);
        var starts = columns.SelectMany(column => column.Links.Select(link => (Top: link.Start, Bottom: link.Start + column.Height))).ToList();
        var artTop = Math.Max(0, -starts.Select(item => item.Top).DefaultIfEmpty(0).Min());

        var canvas = new Canvas
        {
            Width = width + 2 * room, Height = artTop + Math.Max(height, starts.Select(item => item.Bottom).DefaultIfEmpty(0).Max())
        };
        Canvas.SetLeft(drawing, room);
        Canvas.SetTop(drawing, artTop);
        canvas.Children.Add(drawing);
        foreach (var column in columns)
            for (var i = 0; i < column.Mine.Count; i++)
                Put(column.Mine[i].Callout, column.Boxes[i], column.Links[i], column.Side);
        View = new Viewbox { Child = canvas, Stretch = Stretch.Uniform };

        static CalloutButton Oval(Rect rect) => new(rect.X + rect.Width / 2, rect.Y + rect.Height / 2, rect.Width / 2, rect.Height / 2);

        void Put(Callout callout, Grid box, CalloutLink route, CalloutSide side)
        {
            Canvas.SetLeft(box, side == CalloutSide.Left ? room - ColumnGap - box.DesiredSize.Width : room + width + ColumnGap);
            Canvas.SetTop(box, artTop + route.Start);
            var points = route.Line.Select(point => new Point(point.X + room, point.Y + artTop)).ToList();
            var link = new Polyline
            {
                Points = new PointCollection(points), Stroke = line, StrokeThickness = 1.6, StrokeDashArray = [2, 2], IsHitTestVisible = false
            };
            var dot = new Ellipse { Width = 7, Height = 7, Fill = line, IsHitTestVisible = false };
            Canvas.SetLeft(dot, points[^1].X - 3.5);
            Canvas.SetTop(dot, points[^1].Y - 3.5);
            canvas.Children.Add(link);
            canvas.Children.Add(dot);
            canvas.Children.Add(box);
            parts[callout.Id] = ((Rectangle)box.Children[0], link, dot);
            box.MouseEnter += (_, _) => Hovered?.Invoke(callout.Id);
            box.MouseLeave += (_, _) => Hovered?.Invoke(null);
            box.MouseLeftButtonUp += (_, _) => Clicked?.Invoke(callout.Id);
        }
    }

    /// <summary>Draws the box and line of one button in the highlight colour (null: none); changed boxes are orange.</summary>
    public void Highlight(string? id)
    {
        foreach (var (key, (box, link, dot)) in parts)
        {
            var on = key == id;
            box.Stroke = on ? accent : changed.Contains(key) ? changedLine : line;
            box.StrokeThickness = on ? 3 : 1.6;
            link.Stroke = dot.Fill = on ? accent : line;
            link.StrokeThickness = on ? 2.6 : 1.6;
            link.StrokeDashArray = on ? null : [2, 2];
        }
    }

    private Grid Box(Callout callout, Brush foreground)
    {
        var box = new Grid { Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent };
        box.Children.Add(new Rectangle { RadiusX = 14, RadiusY = 14, Stroke = line, StrokeThickness = 1.6, Fill = faint });
        box.Children.Add(new TextBlock
        {
            Text = string.Join("\n", callout.Lines), FontSize = FontSize, FontWeight = FontWeights.SemiBold, Foreground = foreground,
            Margin = new Thickness(14, 5, 14, 6), TextAlignment = TextAlignment.Center, MinWidth = 22
        });
        return box;
    }
}
