using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;
using UnifiedEmulatorSetup.Core;
using Path = System.Windows.Shapes.Path;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// Draws the plugin's controller line art (a small SVG subset: path, circle, ellipse, rect, text, g with
/// rotate and clip-path) into a WPF canvas. Groups with data-btn become clickable buttons.
/// Classes: o outline, l line, f light fill, d dark fill, k solid.
/// </summary>
internal sealed class ControllerArt
{
    private readonly Dictionary<string, List<Shape>> buttons = [];
    private readonly Dictionary<string, string> names = [];
    private readonly Dictionary<Shape, Brush?> fills = [];
    private readonly Dictionary<string, Rect> bounds = [];
    private Viewbox? view;
    private readonly Brush line, light, dark, body, accent, accentFill, changedLine, changedFill;

    /// <summary>The drawing at its own size (the SVG's viewBox), for placing other things around it.</summary>
    public Canvas Drawing { get; }

    /// <summary>The drawing scaled to fit; use either this or <see cref="Drawing"/>, not both.</summary>
    public Viewbox View => view ??= new Viewbox { Child = Drawing, Stretch = Stretch.Uniform };

    public event Action<string>? ButtonClicked;

    /// <summary>The mouse came onto a button (its id) or left it (null).</summary>
    public event Action<string?>? ButtonHovered;

    public ControllerArt(string file, Brush foreground, Texts texts)
    {
        var colour = (foreground as SolidColorBrush)?.Color ?? Colors.White;
        line = Freeze(new SolidColorBrush(colour));
        light = Freeze(new SolidColorBrush(Color.FromArgb(0x16, colour.R, colour.G, colour.B)));
        dark = Freeze(new SolidColorBrush(Color.FromArgb(0x40, colour.R, colour.G, colour.B)));
        body = Freeze(new SolidColorBrush(Color.FromArgb(0x0C, colour.R, colour.G, colour.B)));
        accent = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0x9F, 0xFF)));
        accentFill = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x2F, 0x7F, 0xE0)));
        changedLine = Freeze(new SolidColorBrush(Color.FromRgb(0xF0, 0x96, 0x2A)));
        changedFill = Freeze(new SolidColorBrush(Color.FromArgb(0xA0, 0xE8, 0x8A, 0x1A)));

        var root = XDocument.Load(file).Root!;
        var box = (string?)root.Attribute("viewBox") ?? "0 0 600 400";
        var v = box.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Num).ToArray();
        var clips = root.Descendants("clipPath").ToDictionary(c => (string)c.Attribute("id")!,
            c => Geometry.Parse((string)c.Element("path")!.Attribute("d")!));

        var canvas = new Canvas { Width = v[2], Height = v[3], ClipToBounds = false };
        var inner = new Canvas { RenderTransform = new TranslateTransform(-v[0], -v[1]) };
        canvas.Children.Add(inner);
        var origin = new Matrix(1, 0, 0, 1, -v[0], -v[1]);
        foreach (var element in root.Elements().Where(e => e.Name.LocalName != "defs"))
            Add(inner, element, null, null, texts, clips, origin);

        Drawing = canvas;
    }

    /// <summary>A button's outline box in <see cref="Drawing"/>'s coordinates (rotations included).</summary>
    public Rect? BoundsOf(string id) => bounds.TryGetValue(id, out var rect) ? rect : null;

    public IEnumerable<string> Buttons => buttons.Keys;

    public string NameOf(string id) => names.TryGetValue(id, out var name) ? name : id;

    /// <summary>
    /// Highlights the selected buttons in blue, marks changed ones in orange, and dims the ones the current
    /// mapping does not use.
    /// </summary>
    public void Show(IReadOnlyCollection<string> selected, IReadOnlySet<string>? used, IReadOnlyCollection<string>? changed = null)
    {
        foreach (var (id, shapes) in buttons)
        {
            var on = selected.Contains(id);
            var marked = !on && changed?.Contains(id) == true;
            foreach (var shape in shapes)
            {
                shape.Opacity = used is null || used.Contains(id) ? 1 : 0.35;
                var original = fills[shape];
                var filled = original is not null && original != Brushes.Transparent;
                shape.Fill = on && filled ? accentFill : marked && filled ? changedFill : original;
                shape.Stroke = on ? accent : marked ? changedLine : line;
            }
        }
    }

    // toDrawing: from this element's parent's coordinates to the drawing's, for the buttons' bounds.
    private void Add(Panel parent, XElement e, string? button, string? inheritedClass, Texts texts,
        IReadOnlyDictionary<string, Geometry> clips, Matrix toDrawing)
    {
        var cls = (string?)e.Attribute("class") ?? inheritedClass;
        switch (e.Name.LocalName)
        {
            case "g":
            {
                var group = new Canvas();
                var inside = toDrawing;
                if ((string?)e.Attribute("transform") is { } transform)
                {
                    group.RenderTransform = Rotate(transform);
                    inside = Matrix.Multiply(group.RenderTransform.Value, toDrawing);
                }
                if ((string?)e.Attribute("clip-path") is { } clip && clips.TryGetValue(clip[5..^1], out var geometry))
                    group.Clip = geometry;
                var id = (string?)e.Attribute("data-btn");
                if (id is not null)
                {
                    buttons.TryAdd(id, []);
                    names[id] = Label((string?)e.Attribute("data-name") ?? id, texts, id);
                    group.Cursor = System.Windows.Input.Cursors.Hand;
                    System.Windows.Automation.AutomationProperties.SetAutomationId(group, id);
                    System.Windows.Automation.AutomationProperties.SetName(group, names[id]);
                    group.Background = Brushes.Transparent;
                    group.MouseLeftButtonUp += (_, _) => ButtonClicked?.Invoke(id);
                    group.MouseEnter += (_, _) => ButtonHovered?.Invoke(id);
                    group.MouseLeave += (_, _) => ButtonHovered?.Invoke(null);
                }
                parent.Children.Add(group);
                foreach (var child in e.Elements())
                    Add(group, child, id ?? button, cls, texts, clips, inside);
                return;
            }
            case "text":
            {
                var text = new TextBlock
                {
                    Text = Label(e.Value, texts, null),
                    FontSize = 22,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = line,
                    IsHitTestVisible = false
                };
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(text, Num(e, "x") - text.DesiredSize.Width / 2);
                Canvas.SetTop(text, Num(e, "y") - text.DesiredSize.Height / 2);
                parent.Children.Add(text);
                return;
            }
        }

        Shape? shape = e.Name.LocalName switch
        {
            "path" => new Path { Data = Geometry.Parse((string)e.Attribute("d")!) },
            "circle" => Place(new Ellipse { Width = 2 * Num(e, "r"), Height = 2 * Num(e, "r") }, Num(e, "cx") - Num(e, "r"), Num(e, "cy") - Num(e, "r")),
            "ellipse" => Place(new Ellipse { Width = 2 * Num(e, "rx"), Height = 2 * Num(e, "ry") }, Num(e, "cx") - Num(e, "rx"), Num(e, "cy") - Num(e, "ry")),
            "rect" => Place(new Rectangle { Width = Num(e, "width"), Height = Num(e, "height"), RadiusX = Num(e, "rx"), RadiusY = Num(e, "rx") }, Num(e, "x"), Num(e, "y")),
            _ => null
        };
        if (shape is null)
            return;
        if ((string?)e.Attribute("transform") is { } own)
        {
            // An element's own rotate() is around user-space coordinates; a shape placed with Canvas.Left/Top
            // needs that centre made relative to its own origin.
            var r = Rotate(own);
            r.CenterX -= Canvas.GetLeft(shape) is var left && double.IsNaN(left) ? 0 : left;
            r.CenterY -= Canvas.GetTop(shape) is var top && double.IsNaN(top) ? 0 : top;
            shape.RenderTransform = r;
        }
        Style(shape, cls, (string?)e.Attribute("style"));
        if (button is not null)
        {
            buttons[button].Add(shape);
            fills[shape] = shape.Fill;
            var local = shape is Path path ? path.Data.Bounds : new Rect(0, 0, shape.Width, shape.Height);
            var place = shape.RenderTransform.Value;
            place.Translate(Canvas.GetLeft(shape) is var x && double.IsNaN(x) ? 0 : x, Canvas.GetTop(shape) is var y && double.IsNaN(y) ? 0 : y);
            local.Transform(Matrix.Multiply(place, toDrawing));
            bounds[button] = bounds.TryGetValue(button, out var known) ? Rect.Union(known, local) : local;
        }
        parent.Children.Add(shape);
    }

    private void Style(Shape shape, string? cls, string? style)
    {
        shape.Stroke = line;
        shape.StrokeLineJoin = PenLineJoin.Round;
        shape.StrokeStartLineCap = shape.StrokeEndLineCap = PenLineCap.Round;
        (shape.Fill, shape.StrokeThickness) = cls switch
        {
            "o" => (body, 5.0),
            "f" => (light, 3.0),
            "d" => (dark, 2.6),
            "k" => (line, 0.0),
            _ => ((Brush)Brushes.Transparent, 2.6)
        };
        if (cls == "l")
            shape.Fill = shape is Path ? null : Brushes.Transparent;
        if (style?.Contains("stroke-width") == true)
            shape.StrokeThickness = 5;
    }

    private static string Label(string raw, Texts texts, string? id) =>
        raw.StartsWith('@') ? texts["Btn." + raw[1..]]
        : id is not null && Texts.Keys.Contains("Btn." + id) ? texts["Btn." + id]
        : raw;

    private static Shape Place(Shape shape, double left, double top)
    {
        Canvas.SetLeft(shape, left);
        Canvas.SetTop(shape, top);
        return shape;
    }

    private static RotateTransform Rotate(string transform)
    {
        var parts = transform.Replace("rotate(", "").TrimEnd(')').Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(Num).ToArray();
        return new RotateTransform(parts[0], parts.ElementAtOrDefault(1), parts.ElementAtOrDefault(2));
    }

    private static double Num(XElement e, string name) => e.Attribute(name) is { } a ? Num(a.Value) : 0;

    private static double Num(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    private static Brush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
