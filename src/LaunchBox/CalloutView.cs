using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UnifiedEmulatorSetup.Core;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>One button's box: the drawing's button id and the lines it shows (none: the button is not used).</summary>
internal sealed record Callout(string Id, IReadOnlyList<string> Lines);

/// <summary>
/// A controller drawing with a box per button, joined to it by a line (see <see cref="CalloutPlacement"/> for where
/// each box goes). Pointing at a box or its button highlights both.
/// </summary>
internal sealed class CalloutView
{
    private const double FontSize = 19, Gap = 10, ColumnGap = 46, RowGap = 34;
    private readonly Dictionary<string, (Rectangle Box, Line Line, Ellipse Dot)> parts = [];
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
        var boxes = new List<(Callout Callout, Rect Button, CalloutSide Side, Grid Box, Size Size)>();
        foreach (var callout in callouts)
        {
            if (art.BoundsOf(callout.Id) is not { } button)
                continue;
            var side = CalloutPlacement.SideOf(artName, callout.Id, button.X + button.Width / 2, button.Y + button.Height / 2, width, height);
            var box = Box(callout, foreground);
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            boxes.Add((callout, button, side, box, box.DesiredSize));
        }

        // Rows above and below: spread across the drawing, in order of the buttons.
        var top = Row(CalloutSide.Top);
        var bottom = Row(CalloutSide.Bottom);
        var left = Column(CalloutSide.Left);
        var right = Column(CalloutSide.Right);
        double Tallest(List<(int Index, double Start)> row) => row.Count == 0 ? 0 : row.Max(item => boxes[item.Index].Size.Height);
        double Widest(List<(int Index, double Start)> column) => column.Count == 0 ? 0 : column.Max(item => boxes[item.Index].Size.Width);
        var topSpace = top.Count == 0 ? 0 : Tallest(top) + RowGap;
        var sideStarts = left.Concat(right).ToList();
        var artTop = Math.Max(topSpace, sideStarts.Count == 0 ? 0 : -sideStarts.Min(item => item.Start));
        var leftSpace = left.Count == 0 ? 0 : Widest(left) + ColumnGap;
        var rightSpace = right.Count == 0 ? 0 : Widest(right) + ColumnGap;
        var rowLeft = top.Concat(bottom).Select(item => -item.Start).DefaultIfEmpty(0).Max();
        var rowRight = top.Concat(bottom).Select(item => item.Start + boxes[item.Index].Size.Width - width).DefaultIfEmpty(0).Max();
        var artLeft = Math.Max(leftSpace, rowLeft);
        var totalWidth = artLeft + width + Math.Max(rightSpace, rowRight);
        var bottomSpace = bottom.Count == 0 ? 0 : Tallest(bottom) + RowGap;
        var totalHeight = Math.Max(artTop + height + bottomSpace,
            artTop + sideStarts.Select(item => item.Start + boxes[item.Index].Size.Height).DefaultIfEmpty(height).Max());

        var canvas = new Canvas { Width = totalWidth, Height = totalHeight };
        Canvas.SetLeft(drawing, artLeft);
        Canvas.SetTop(drawing, artTop);
        canvas.Children.Add(drawing);
        foreach (var (index, start) in top)
            Put(index, artLeft + start, artTop - RowGap - boxes[index].Size.Height);
        foreach (var (index, start) in bottom)
            Put(index, artLeft + start, artTop + height + RowGap);
        foreach (var (index, start) in left)
            Put(index, artLeft - ColumnGap - boxes[index].Size.Width, artTop + start);
        foreach (var (index, start) in right)
            Put(index, artLeft + width + ColumnGap, artTop + start);
        View = new Viewbox { Child = canvas, Stretch = Stretch.Uniform };

        List<(int Index, double Start)> Row(CalloutSide side)
        {
            var order = Enumerable.Range(0, boxes.Count).Where(i => boxes[i].Side == side)
                .OrderBy(i => boxes[i].Button.X + boxes[i].Button.Width / 2).ToList();
            var starts = CalloutPlacement.Spread(order.Select(i => boxes[i].Button.X + boxes[i].Button.Width / 2).ToList(),
                order.Select(i => boxes[i].Size.Width).ToList(), Gap * 1.5, 0, width);
            return order.Select((index, n) => (index, starts[n])).ToList();
        }

        List<(int Index, double Start)> Column(CalloutSide side)
        {
            var order = Enumerable.Range(0, boxes.Count).Where(i => boxes[i].Side == side)
                .OrderBy(i => CalloutPlacement.OrderDown(side, boxes[i].Button.X + boxes[i].Button.Width / 2, boxes[i].Button.Y + boxes[i].Button.Height / 2)).ToList();
            var starts = CalloutPlacement.Spread(order.Select(i => boxes[i].Button.Y + boxes[i].Button.Height / 2).ToList(),
                order.Select(i => boxes[i].Size.Height).ToList(), Gap, 0, height);
            return order.Select((index, n) => (index, starts[n])).ToList();
        }

        void Put(int index, double x, double y)
        {
            var (callout, button, side, box, size) = boxes[index];
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            // From the box's edge facing the drawing towards the button's centre, ending on the oval inside its box.
            var from = side switch
            {
                CalloutSide.Top => new Point(x + size.Width / 2, y + size.Height),
                CalloutSide.Bottom => new Point(x + size.Width / 2, y),
                CalloutSide.Left => new Point(x + size.Width, y + size.Height / 2),
                _ => new Point(x, y + size.Height / 2)
            };
            var target = new Rect(button.X + artLeft, button.Y + artTop, button.Width, button.Height);
            var centre = new Point(target.X + target.Width / 2, target.Y + target.Height / 2);
            var (dx, dy) = (from.X - centre.X, from.Y - centre.Y);
            var reach = Math.Sqrt(Math.Pow(dx / Math.Max(target.Width / 2, 1), 2) + Math.Pow(dy / Math.Max(target.Height / 2, 1), 2));
            var to = reach <= 1 ? from : new Point(centre.X + dx / reach, centre.Y + dy / reach);
            var link = new Line { X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, Stroke = line, StrokeThickness = 1.6, IsHitTestVisible = false };
            var dot = new Ellipse { Width = 7, Height = 7, Fill = line, IsHitTestVisible = false };
            Canvas.SetLeft(dot, to.X - 3.5);
            Canvas.SetTop(dot, to.Y - 3.5);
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
        }
    }

    private Grid Box(Callout callout, Brush foreground)
    {
        var used = callout.Lines.Count > 0;
        var box = new Grid { Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent };
        box.Children.Add(new Rectangle
        {
            RadiusX = 14, RadiusY = 14, Stroke = line, StrokeThickness = 1.6, Fill = used ? faint : Brushes.Transparent,
            StrokeDashArray = used ? null : [4, 3]
        });
        box.Children.Add(new TextBlock
        {
            Text = used ? string.Join("\n", callout.Lines) : "—",
            FontSize = FontSize, FontWeight = used ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = foreground, Opacity = used ? 1 : 0.5, Margin = new Thickness(14, 5, 14, 6),
            TextAlignment = TextAlignment.Center, MinWidth = 22
        });
        return box;
    }
}
