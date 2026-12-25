using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UnifiedEmulatorSetup.Core;
using Unbroken.LaunchBox.Plugins;
using Unbroken.LaunchBox.Plugins.Data;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>The Unified Emulator Setup settings window opened from LaunchBox's Tools menu.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly string directory;
    private readonly Texts t;
    private readonly PluginSettings settings;
    private readonly Dictionary<string, CheckBox> switches = [];
    private readonly ObservableCollection<SpeedRow> speeds = [];
    private readonly ObservableCollection<ControlRow> controlRows = [];
    private Dictionary<string, Dictionary<string, string>>? gameControls;
    private Dictionary<string, string>? keyboardKeys;
    private readonly TextBox defaultSpeed = new() { Width = 90, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock probeResult = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    internal SettingsWindow(string directory)
    {
        this.directory = directory;
        t = Texts.ForPluginDirectory(directory);
        OldPluginNames.Migrate(directory);
        settings = PluginSettings.Load(directory);
        videoDriver = settings.Text(RetroArchVideo.DriverKey);
        shaderChoices = settings.Map(RetroArchVideo.ShadersKey).ToDictionary(entry => entry.Key, entry => entry.Value);
        platformShaders = settings.Map(RetroArchVideo.PlatformShadersKey).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        platformModes = settings.Map(RetroArchResolution.ModesKey).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        platformInteger = settings.Map(RetroArchResolution.IntegerKey).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        gamePads = settings.Map(RetroArchVideo.GamePadsKey).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        gameShaders = settings.Map(RetroArchVideo.GameShadersKey).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        Title = t["Title"] + " " + PluginVersion.Current;
        // Room for the per-game tables, on a small screen too.
        Width = Math.Min(1150, SystemParameters.WorkArea.Width);
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var tabs = BuildPages();

        var save = new Button { Content = t["Save"], Width = 100, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        save.Click += (_, _) => Save();
        var close = new Button { Content = t["Close"], Width = 100, IsCancel = true };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(10, 0, 10, 10)
        };
        buttons.Children.Add(save);
        buttons.Children.Add(close);

        var layout = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(tabs);
        Content = layout;
        // The theme styles the tabs but not the window itself, which otherwise stays white around them. Notes take a
        // softer shade of the text colour that reads on that background: light on a dark theme, dark on a light one.
        Resources[NoteBrushKey] = Brushes.DimGray;
        Loaded += (_, _) =>
        {
            if (navigation.Background is SolidColorBrush { Color.A: > 0 } themed)
                Background = themed;
            var dark = (navigation.Background ?? Background) is SolidColorBrush { Color: var c }
                && 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B < 128;
            Resources[NoteBrushKey] = new SolidColorBrush(dark ? Color.FromRgb(0xCC, 0xCC, 0xCC) : Color.FromRgb(0x50, 0x50, 0x50));
            // Plain text on the pages (titles, status lines, notices) takes the window's colour, which the theme does
            // not set: on a dark theme, the list's own text colour when that is light, else near white.
            if (dark)
                Foreground = navigation.Foreground is SolidColorBrush { Color: var f } listText
                    && 0.2126 * f.R + 0.7152 * f.G + 0.0722 * f.B >= 128 ? listText : new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
        };
    }

    private const string NoteBrushKey = "UnifiedEmulatorSetup.NoteBrush";

    private readonly ListBox navigation = new() { Width = 200 };
    private readonly Dictionary<string, RoutedEventHandler> refreshers = [];

    /// <summary>
    /// The window's body, like LaunchBox's own options: a list on the left (General, each emulator LaunchBox has,
    /// the controller's pages, Diagnostics) and the chosen page on the right. The emulator pages are built when
    /// chosen (their boxes and rows are kept between visits); the others once, since saving reads their controls.
    /// </summary>
    private Grid BuildPages()
    {
        LoadEmulatorGames();
        var grid = new Grid { Margin = new Thickness(10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var page = new ContentControl();
        Grid.SetColumn(page, 2);
        grid.Children.Add(navigation);
        grid.Children.Add(page);

        // ListBoxItems: the theme gives plain items its own template, which shows the object's ToString.
        void Add(string label, Func<UIElement> build, bool inside = false) => navigation.Items.Add(new ListBoxItem
        {
            Content = label, Tag = build, Padding = new Thickness(inside ? 20 : 6, 4, 6, 4)
        });
        void Header(string label) => navigation.Items.Add(new ListBoxItem
        {
            Content = label, FontWeight = FontWeights.SemiBold, Focusable = false, IsHitTestVisible = false,
            Padding = new Thickness(6, 10, 6, 4)
        });
        Func<UIElement> Once(UIElement element) => () => element;

        Add(t["NavGeneral"], Once(Scroll(BuildSwitches(PluginSettings.Switches))));
        Header(t["NavEmulators"]);
        // An emulator's page is built on the first visit and kept (its tab and search stay as left); a change to a
        // default rebuilds it, since the per-game lists name the default.
        var emulatorPages = new Dictionary<string, UIElement>();
        foreach (var emulator in ListedEmulators())
            Add(emulator.Name, () => emulatorPages.TryGetValue(emulator.Kind, out var built) ? built
                : emulatorPages[emulator.Kind] = EmulatorPage(emulator.Kind, () => { emulatorPages.Remove(emulator.Kind); Show(); }), inside: true);
        Header(t["NavController"]);
        Add(t["TabButtons"], Once(BuildButtons()), inside: true);
        Add(t["TabKeyboard"], Once(BuildKeyboard()), inside: true);
        Add(t["TabSpeeds"], Once(BuildSpeeds()), inside: true);
        Add(t["NavDiagnostics"], Once(Scroll(BuildStatus())));
        navigation.SelectionChanged += (_, _) => Show();
        navigation.SelectedIndex = 0;
        return grid;

        void Show()
        {
            if (navigation.SelectedItem is ListBoxItem { Tag: Func<UIElement> build })
                page.Content = build();
        }
    }

    /// <summary>The executables of each emulator kind (see <see cref="EmulatorOptions.Emulators"/>).</summary>
    private static string[] ExecutablesOf(string kind) => EmulatorConfigs
        .Where(config => KindOf(config.Executables) == kind).SelectMany(config => config.Executables).Distinct().ToArray();

    private static string KindOf(string[] executables) =>
        executables[0] == "retroarch.exe" ? GameControls.RetroArch : GameControls.EmulatorFor(executables[0]) ?? "";

    /// <summary>LaunchBox's emulators of one kind, by their executable.</summary>
    private static List<IEmulator> InLaunchBox(string kind)
    {
        var executables = ExecutablesOf(kind);
        return (PluginHelper.DataManager?.GetAllEmulators() ?? []).Where(emulator =>
            executables.Contains(Path.GetFileName(emulator.ApplicationPath ?? ""), StringComparer.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The emulators LaunchBox has, of the ones the plugin sets up; all of them when it has none (or cannot say).</summary>
    private static IReadOnlyList<EmulatorEntry> ListedEmulators() =>
        EmulatorOptions.Emulators.Where(emulator => InLaunchBox(emulator.Kind).Count > 0).ToList() is { Count: > 0 } found
            ? found : EmulatorOptions.Emulators;

    /// <summary>The top of an emulator's page: its name, the platforms LaunchBox runs on it and whether it is set up.</summary>
    /// <summary>
    /// Whether LaunchBox has this platform: an emulator keeps the platforms it was set up for (RetroArch's list names
    /// dozens LaunchBox may not have). Every platform counts when LaunchBox's list cannot be read.
    /// </summary>
    private Func<string, bool> InLaunchBoxPlatforms()
    {
        var names = (PluginHelper.DataManager?.GetAllPlatforms() ?? []).Select(platform => platform.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return name => names.Count == 0 || names.Contains(name);
    }

    private StackPanel EmulatorHeader(string kind)
    {
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        head.Children.Add(new TextBlock { Text = EmulatorOptions.For(kind)!.Name, FontSize = 16, FontWeight = FontWeights.SemiBold });
        var known = InLaunchBoxPlatforms();
        var platforms = InLaunchBox(kind).SelectMany(emulator => emulator.GetAllEmulatorPlatforms() ?? [])
            .Select(platform => platform.Platform).Where(name => !string.IsNullOrWhiteSpace(name) && known(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (platforms.Count > 0)
        {
            // One line (RetroArch runs dozens); the tooltip has them all.
            var line = Note(string.Join(", ", platforms), new Thickness(0, 2, 0, 0));
            line.TextWrapping = TextWrapping.NoWrap;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            line.ToolTip = string.Join(Environment.NewLine, platforms);
            head.Children.Add(line);
        }
        var configs = EmulatorConfigs.Where(config => KindOf(config.Executables) == kind).ToList();
        foreach (var (name, file, executables) in configs)
            head.Children.Add(new TextBlock
            {
                Text = (configs.Count > 1 ? name + ": " : "") + DescribeEmulator(file, executables),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });
        return head;
    }

    private StackPanel BuildSwitches(IReadOnlyList<(string Key, bool Default)> list)
    {
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(SectionTitle(t["SectionUpdates"], first: true));
        panel.Children.Add(UpdateSection());
        panel.Children.Add(SectionTitle(t["Group.Controller"]));
        foreach (var (key, _) in list)
        {
            var box = new CheckBox { Content = t[key], IsChecked = settings.Get(key), FontWeight = FontWeights.SemiBold };
            switches[key] = box;
            panel.Children.Add(box);
            panel.Children.Add(Note(t[key + ".Detail"], new Thickness(22, 2, 0, 12)));
        }
        panel.Children.Add(Note(t["AppliesNextGame"], new Thickness(0, 4, 0, 0)));
        return panel;
    }

    private static (PluginRelease? Release, DateTime At)? lastCheck;

    /// <summary>
    /// The plugin's version and its updates: GitHub is asked when the window opens (its answer is kept for an hour) and
    /// when the button is pressed; a newer version shows its notes and an install button in its place, and once downloaded it is installed when LaunchBox and Big Box close (see <see cref="PluginUpdate"/>).
    /// </summary>
    private StackPanel UpdateSection()
    {
        var section = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap };
        line.Inlines.Add(new System.Windows.Documents.Run(t["PluginVersion"] + ": ") { FontWeight = FontWeights.SemiBold });
        line.Inlines.Add(new System.Windows.Documents.Run(PluginVersion.Current));
        var state = Note("", new Thickness(0, 4, 0, 0));
        var notes = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 190, Padding = new Thickness(6), Margin = new Thickness(0, 6, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Button Make(string text) => new() { Content = text, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 2, 10, 2) };
        var check = Make(t["UpdateCheck"]);
        var install = Make("");
        var page = Make(t["UpdatePage"]);
        var cancel = Make(t["UpdateCancel"]);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var button in new[] { check, install, page, cancel })
            buttons.Children.Add(button);
        foreach (var element in new UIElement[] { line, state, notes, buttons })
            section.Children.Add(element);
        PluginRelease? found = null;
        if (PluginUpdate.Pending(directory) is { } waiting)
            Show(t.Format("UpdateReady", waiting));
        else
        {
            Show(t["UpdateChecking"]);
            var asked = false;
            Loaded += async (_, _) =>
            {
                if (asked)
                    return;
                asked = true;
                await Check(quiet: true);
            };
        }
        check.Click += async (_, _) => await Check(quiet: false);
        install.Click += async (_, _) => await Try(async http =>
        {
            var release = found!;
            Show(t["UpdateDownloading"]);
            await PluginUpdate.DownloadAsync(http, release, directory);
            if (!PadHelper.StartUpdate(directory))
            {
                PluginUpdate.Cancel(directory);
                throw new IOException(PadHelper.FileName);
            }
            found = null;
            DiagnosticLog.Write($"Update: version {release.Version} downloaded; it is installed when LaunchBox and Big Box close.");
            Show(t.Format("UpdateReady", release.Version));
        });
        page.Click += (_, _) =>
        {
            if (found is not null)
                Open(found.PageUrl);
        };
        cancel.Click += async (_, _) => await Try(_ =>
        {
            PluginUpdate.Cancel(directory);
            DiagnosticLog.Write("Update: cancelled.");
            return Task.CompletedTask;
        }, then: () => Check(quiet: true));
        return section;

        // Quiet (the window has just opened): with no internet it says so in the note, with no error.
        Task Check(bool quiet) => Try(async http =>
        {
            Show(t["UpdateChecking"]);
            var kept = quiet && lastCheck is { } last && DateTime.UtcNow - last.At < TimeSpan.FromHours(1);
            var latest = kept ? lastCheck!.Value.Release : await PluginUpdate.LatestAsync(http);
            if (!kept)
                lastCheck = (latest, DateTime.UtcNow);
            var order = latest is null ? 0 : PluginUpdate.Compare(latest.Version, PluginVersion.Current);
            found = order > 0 ? latest : null;
            if (!kept)
                DiagnosticLog.Write($"Update: the latest published version is {latest?.Version ?? "unknown"}.");
            if (found is not null)
            {
                notes.Text = PluginUpdate.PlainNotes(found.Notes);
                install.Content = t.Format("UpdateInstall", (found.Size / 1048576.0).ToString("0.0", CultureInfo.CurrentCulture));
            }
            Show(latest is null ? t.Format("UpdateFailed", "GitHub") : found is not null ? t.Format("UpdateFound", found.Version)
                : order < 0 ? t.Format("UpdateAhead", latest.Version) : t["UpdateLatest"]);
        }, quiet);

        void Show(string text)
        {
            state.Text = text;
            var pending = PluginUpdate.Pending(directory) is not null;
            foreach (var element in new UIElement[] { notes, install, page })
                element.Visibility = found is not null && !pending ? Visibility.Visible : Visibility.Collapsed;
            check.Visibility = found is null && !pending ? Visibility.Visible : Visibility.Collapsed;
            cancel.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        }

        async Task Try(Func<System.Net.Http.HttpClient, Task> work, bool quiet = false, Func<Task>? then = null)
        {
            buttons.IsEnabled = false;
            try
            {
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(quiet ? 10 : 60) };
                await work(http);
            }
            catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException
                or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                DiagnosticLog.Write($"Update: {ex.Message}");
                Show(quiet ? t["UpdateOffline"] : t.Format("UpdateFailed", ex.Message));
                then = null;
            }
            buttons.IsEnabled = true;
            if (then is not null)
                await then();
        }
    }

    /// <summary>Shows a console's pad (or an arcade panel) with a box per button naming the player's button that presses it.</summary>
    private DockPanel BuildButtons()
    {
        var root = new DockPanel { Margin = new Thickness(12) };
        // Built on first show so the drawings pick up the theme's text colour.
        root.Loaded += (_, _) =>
        {
            if (root.Tag is not null)
                return;
            root.Tag = true;
            try
            {
                FillButtons(root);
            }
            catch (Exception ex) when (ex is IOException or System.Xml.XmlException or FormatException or InvalidOperationException)
            {
                root.Children.Add(new TextBlock { Text = t.Format("Failed", ex.Message), TextWrapping = TextWrapping.Wrap });
            }
        };
        return root;
    }

    private void FillButtons(DockPanel root)
    {
        var foreground = (Brush)root.GetValue(System.Windows.Documents.TextElement.ForegroundProperty);
        var art = Path.Combine(directory, "art");
        var changesFile = Path.Combine(directory, SystemControls.FileName);
        const int PressSeconds = 10;

        // Two views, picked at the top: a system's pad (consoles, then arcade panels) with a box per button, or a
        // list of what the plugin adds to the player's pad in one emulator. The list beside them changes with the view.
        var modes = new[] { t["ButtonsSystems"], t["ShortcutsMode"] }
            .Select(text => new RadioButton { Content = text, GroupName = "ButtonsMode", Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center })
            .ToArray();
        var layouts = ButtonLayouts.Consoles.Concat(ButtonLayouts.Arcade).ToList();
        var systems = new ComboBox { MinWidth = 230 };
        foreach (var layout in ButtonLayouts.Consoles)
            systems.Items.Add(layout.Name);
        foreach (var layout in ButtonLayouts.Arcade)
            systems.Items.Add(layout.Name == "ArcadePanel" ? t[layout.Name] : "Arcade · " + t[layout.Name]);
        var emulatorList = ListedEmulators();
        var emulators = new ComboBox { MinWidth = 200 };
        foreach (var emulator in emulatorList)
            emulators.Items.Add(emulator.Name);
        var pickers = new[] { systems, emulators };
        var reset = new Button { Content = t["ButtonsReset"], Margin = new Thickness(16, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var mode in modes)
            bar.Children.Add(mode);
        foreach (var picker in pickers)
        {
            picker.Margin = new Thickness(8, 0, 0, 0);
            bar.Children.Add(picker);
        }
        bar.Children.Add(reset);
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);

        // Room for two lines whatever it says, so pointing at a box doesn't resize the pad above it.
        var info = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 10, 0, 4), TextWrapping = TextWrapping.Wrap, MinHeight = 42 };
        var note = Note("", new Thickness(0, 0, 0, 0));
        var bottom = new StackPanel();
        bottom.Children.Add(info);
        bottom.Children.Add(note);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        var picture = new ContentControl();
        root.Children.Add(picture);

        ControllerArt? drawing = null;
        CalloutView? view = null;
        ButtonLayout? shownLayout = null;
        Dictionary<string, string> details = [];
        HashSet<string> used = [];
        string? kind = null; // the pad's names (see PadNames), once the helper has said which pad it is
        var waiting = false;
        var hint = "";
        foreach (var mode in modes)
            mode.Checked += (_, _) => Load();
        foreach (var picker in pickers)
            picker.SelectionChanged += (_, _) => Load();
        reset.Click += (_, _) =>
        {
            if (shownLayout is null)
                return;
            var all = SystemControls.ReadAll(changesFile);
            all.Remove(SystemControls.Key(shownLayout));
            Save(all);
            Load();
        };
        systems.SelectedIndex = 2; // SNES: the most familiar layout to start from.
        emulators.SelectedIndex = emulatorList.Count > 0 ? 0 : -1;
        modes[0].IsChecked = true;
        _ = FindPadKind();

        async Task FindPadKind()
        {
            var lines = await Task.Run(() => PadHelper.Ask(directory, "--press 0", 6000));
            if (PadNames.KindFromHelper(lines) is { } found && found != kind && !waiting)
            {
                kind = found;
                Load();
            }
        }

        // The arcade panel follows FBNeo's Modern switch, saved or not yet: drawn again when it changed on RetroArch's page.
        root.Loaded += (_, _) =>
        {
            if (!waiting && shownLayout?.Name == "ArcadePanel" && shownLayout != Panel(shownLayout))
                Load();
        };

        ButtonLayout Panel(ButtonLayout layout) => layout.Name != "ArcadePanel" ? layout
            : (switches.TryGetValue("RetroArchFbneoModern", out var box) ? box.IsChecked == true : settings.Get("RetroArchFbneoModern"))
                ? ButtonLayouts.ArcadeModern : ButtonLayouts.Arcade[0];

        void Load()
        {
            var mode = Array.FindIndex(modes, button => button.IsChecked == true);
            if (mode < 0)
                return;
            for (var i = 0; i < pickers.Length; i++)
                pickers[i].Visibility = i == mode ? Visibility.Visible : Visibility.Collapsed;
            reset.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (pickers[mode].SelectedIndex < 0)
                return;
            drawing = null;
            view = null;
            shownLayout = null;
            details = [];
            if (mode == 1)
            {
                ShowShortcuts(PadShortcuts.For(emulatorList[emulators.SelectedIndex].Kind));
                return;
            }
            var layout = shownLayout = Panel(layouts[systems.SelectedIndex]);
            var remap = SystemControls.Read(changesFile, SystemControls.Key(layout));
            reset.IsEnabled = remap.Count > 0;
            var shown = drawing = new ControllerArt(Path.Combine(art, layout.Art + ".svg"), foreground, t);
            // The pad button that now presses this console button: the default one, or the one the player picked.
            string Pad(string target, string source) =>
                SystemControls.CanChange(layout, target, source) ? SystemControls.Actual(remap, source) : source;
            IEnumerable<string> SourcesOf(string target) =>
                ButtonLayouts.Sources.Where(source => layout.Map.TryGetValue(source, out var targets) && targets.Contains(target));
            var callouts = drawing.Buttons.Select(id => SourcesOf(id).Select(source => Label(id, Pad(id, source))).ToList() is { Count: > 0 } names
                ? new Callout(id, [string.Join(" / ", names)]) : new Callout(id, [])).ToList();
            var changed = drawing.Buttons.Where(id => SourcesOf(id).Any(source => Pad(id, source) != source)).ToHashSet();
            foreach (var callout in callouts)
                details[callout.Id] = callout.Lines.Count == 0 ? t.Format("ButtonsUnused", shown.NameOf(callout.Id))
                    : $"{shown.NameOf(callout.Id)}   ←   {callout.Lines[0]}";
            hint = t["ButtonsHint"];
            var pressing = layout.Map.SelectMany(entry => entry.Value.Select(target => Pad(target, entry.Key))).ToHashSet();
            var spare = ButtonLayouts.Sources.Where(source => !pressing.Contains(source)).Select(Name).ToList();
            note.Text = t[layout.NoteKey] + (ButtonLayouts.IsArcade(layout) ? " " + t["NoteArcade"] : "") + (spare.Count == 0 ? "" : "  " + t.Format("ButtonsNotUsed", string.Join(", ", spare)))
                + (layout.Name == "ArcadePanel" ? "\n" + t.Format("NoteGuns", Name("rt"), Name("rb"), Name("rs")) : "");
            used = callouts.Where(callout => callout.Lines.Count > 0).Select(callout => callout.Id).ToHashSet();
            view = new CalloutView(drawing, layout.Art, callouts, foreground, changed);
            view.Hovered += id =>
            {
                if (!waiting)
                    Highlight(id);
            };
            view.Clicked += id => _ = Change(layout, id);
            picture.Content = view.View;
            Highlight(null);
        }

        // A box was clicked: wait for a button on the pad and give it that console button, swapping with the one it had.
        async Task Change(ButtonLayout layout, string target)
        {
            if (waiting || drawing is null)
                return;
            var name = drawing.NameOf(target);
            var source = ButtonLayouts.Sources.FirstOrDefault(source => layout.Map.TryGetValue(source, out var targets)
                && targets.Contains(target) && SystemControls.CanChange(layout, target, source));
            if (source is null)
            {
                info.Text = t.Format("ButtonsFixed", name);
                return;
            }
            waiting = true;
            Highlight(target);
            info.Text = t.Format("ButtonsPress", name, PressSeconds);
            var lines = await Task.Run(() => PadHelper.Ask(directory, "--press " + PressSeconds, (PressSeconds + 5) * 1000));
            waiting = false;
            kind = PadNames.KindFromHelper(lines) ?? kind;
            var pressed = lines?.Select(PadNames.FromHelper).FirstOrDefault(button => button is not null);
            if (PadNames.KindFromHelper(lines) is null)
            {
                Load();
                info.Text = t["ButtonsNoPad"];
                return;
            }
            if (pressed is null or "dpad")
            {
                Load();
                info.Text = t["ButtonsPressNone"];
                return;
            }
            var all = SystemControls.ReadAll(changesFile);
            var key = SystemControls.Key(layout);
            all[key] = SystemControls.Assign(all.GetValueOrDefault(key) ?? [], source, pressed);
            Save(all);
            Load();
            info.Text = t.Format("ButtonsSaved", key == SystemControls.Arcade ? "Arcade" : layout.Name);
        }

        void Save(Dictionary<string, Dictionary<string, string>> all)
        {
            try
            {
                SystemControls.WriteAll(changesFile, all);
                DiagnosticLog.Write("Buttons tab: system button changes saved.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, t.Format("Failed", ex.Message), t["Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // The emulator's shortcuts as a list: the buttons, then what they do.
        void ShowShortcuts(IReadOnlyList<PadShortcut> shortcuts)
        {
            var table = new Grid { Margin = new Thickness(4, 6, 0, 0) };
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            table.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var shortcut in shortcuts)
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var keys = new TextBlock
                {
                    Text = string.Join(" + ", shortcut.Buttons.Select(ButtonLabel)), FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 28, 8)
                };
                var action = new TextBlock
                {
                    Text = t[shortcut.Text] + (shortcut.NeedsSelectShortcuts ? "  *" : ""), TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                Grid.SetRow(keys, table.RowDefinitions.Count - 1);
                Grid.SetRow(action, table.RowDefinitions.Count - 1);
                Grid.SetColumn(action, 1);
                table.Children.Add(keys);
                table.Children.Add(action);
            }
            picture.Content = new ScrollViewer { Content = table, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            info.Text = t["ShortcutsHint"];
            note.Text = !shortcuts.Any(shortcut => shortcut.NeedsSelectShortcuts) ? ""
                : settings.Get("RetroBatHotkeys") ? t["ShortcutsSelectOn"]
                : t.Format("ShortcutsSelectOff", t["RetroBatHotkeys"], t["NavGeneral"]);
        }

        void Highlight(string? id)
        {
            drawing?.Show(id is null ? [] : [id], used);
            view?.Highlight(id);
            info.Text = id is not null && details.TryGetValue(id, out var detail) ? detail : hint;
        }

        // The player's buttons by the names on their pad (Xbox names until the helper says otherwise; the d-pad by name).
        string Name(string id) => id == "dpad" ? t["Btn.dpad"] : PadNames.Of(kind, id);

        // A pad control as it works for this console button: a stick that moves (the D-pad, the C buttons…) by
        // its name, not by its click (L3/R3).
        string Label(string target, string source) => source switch
        {
            "ls" when target is not ("l3" or "L3") => t["PadLeftStick"],
            "rs" when target is not ("r3" or "R3") => t["PadRightStick"],
            _ => Name(source)
        };

        // A shortcut's button (pad names: select, start, up…) as printed on the player's pad, the d-pad by its arrows.
        string ButtonLabel(string button) => button switch
        {
            "up" => "↑", "down" => "↓", "left" => "←", "right" => "→",
            _ => Name(PadShortcuts.ArtId(button))
        };
    }

    private DockPanel BuildSpeeds()
    {
        var stored = GyroSpeeds.ReadAll(SpeedsPath);
        defaultSpeed.Text = GyroAim.ToPercent(stored.TryGetValue(GyroSpeeds.DefaultKey, out var fallback)
            ? fallback : GyroAim.DefaultSpeed).ToString(CultureInfo.CurrentCulture);
        foreach (var (game, speed) in stored.Where(entry => entry.Key != GyroSpeeds.DefaultKey).OrderBy(entry => entry.Key))
            speeds.Add(new SpeedRow { Game = game, Speed = speed, Percent = GyroAim.ToPercent(speed) });

        var top = new StackPanel { Margin = new Thickness(12, 12, 12, 6) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = t["DefaultSpeed"], VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(defaultSpeed);
        row.Children.Add(new TextBlock { Text = " %", VerticalAlignment = VerticalAlignment.Center });
        top.Children.Add(row);
        top.Children.Add(Note(t.Format("SpeedRange", MinPercent, MaxPercent),
            new Thickness(0, 4, 0, 8)));
        top.Children.Add(Note(t["SpeedHelp"], new Thickness(0, 0, 0, 0)));

        var grid = new DataGrid
        {
            ItemsSource = speeds,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            Margin = new Thickness(12, 0, 12, 6)
        };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = t["ColumnGame"],
            Binding = new System.Windows.Data.Binding(nameof(SpeedRow.Game)),
            IsReadOnly = true,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = t["ColumnSpeed"],
            Binding = new System.Windows.Data.Binding(nameof(SpeedRow.Percent)),
            Width = 110
        });

        var remove = new Button { Content = t["Remove"], Margin = new Thickness(12, 0, 12, 12), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2) };
        remove.Click += (_, _) =>
        {
            if (grid.SelectedItem is SpeedRow selected)
                speeds.Remove(selected);
        };

        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(remove, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(remove);
        panel.Children.Add(grid);
        return panel;
    }

    private static readonly (string Name, string File, string[] Executables)[] EmulatorConfigs =
    [
        ("RetroArch", "unified-emulator-setup.json", ["retroarch.exe"]),
        ("PCSX2", "unified-emulator-setup.pcsx2.json", ["pcsx2-qt.exe"]),
        ("Dolphin (GameCube)", "unified-emulator-setup.dolphin.json", ["dolphin.exe"]),
        ("Dolphin (Wii)", "unified-emulator-setup.dolphin-wii.json", ["dolphin.exe"]),
        ("Model 2", "unified-emulator-setup.model2.json", ["emulator.exe", "emulator_multicpu.exe"]),
        ("Supermodel", "unified-emulator-setup.supermodel.json", ["supermodel.exe"]),
        ("Ryujinx", "unified-emulator-setup.ryujinx.json", ["ryujinx.exe"]),
        ("Eden", "unified-emulator-setup.eden.json", ["eden.exe"]),
        ("Cemu", "unified-emulator-setup.cemu.json", ["cemu.exe"]),
    ];

    private StackPanel BuildStatus()
    {
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(SectionTitle(t["SectionPlugin"], first: true));
        AddLine(t["PluginVersion"], PluginVersion.Current);
        var missing = new[] { PadHelper.FileName, "SDL3.dll" }.Where(file => !File.Exists(Path.Combine(directory, file))).ToList();
        AddLine(t["Helper"], missing.Count == 0 ? t["Sdl3"] : $"{t["Missing"]}: {string.Join(", ", missing)}");

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 8) };
        var log = new Button { Content = t["OpenLog"], Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(8, 2, 8, 2) };
        log.Click += (_, _) => Open(Path.Combine(directory, "unified-emulator-setup.log"));
        var folder = new Button { Content = t["OpenFolder"], Padding = new Thickness(8, 2, 8, 2) };
        folder.Click += (_, _) => Open(directory);
        tools.Children.Add(log);
        tools.Children.Add(folder);
        panel.Children.Add(tools);

        // Each emulator's page has its own; here, the ones of no emulator (and notices from before they said which).
        var notices = KnownIssues.Recent(directory).Where(notice => notice.Emulator is null).ToList();
        panel.Children.Add(SectionTitle(t["KnownIssues"]));
        if (notices.Count == 0)
            panel.Children.Add(new TextBlock { Text = "   " + t["KnownIssuesNone"], Margin = new Thickness(0, 0, 0, 6) });
        foreach (var notice in notices)
            AddLine($"   {notice.When:dd/MM HH:mm} · {notice.Game}", notice.Text);

        panel.Children.Add(SectionTitle(t["KnownLimits"]));
        foreach (var limit in KnownIssues.LimitsFor(null))
            panel.Children.Add(new TextBlock { Text = "   " + t[limit], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });

        panel.Children.Add(SectionTitle(t["Group.Controller"]));
        var probe = new Button { Content = t["Detect"], HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(8, 2, 8, 2) };
        async void RunProbe()
        {
            probe.IsEnabled = false;
            probeResult.Text = t["Searching"];
            probeResult.Text = await Task.Run(Probe);
            probe.IsEnabled = true;
        }
        probe.Click += (_, _) => RunProbe();
        panel.Loaded += (_, _) => { if (probe.IsEnabled && probeResult.Text.Length == 0) RunProbe(); };
        panel.Children.Add(probe);
        panel.Children.Add(probeResult);
        return panel;

        void AddLine(string label, string value)
        {
            var line = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            line.Inlines.Add(new System.Windows.Documents.Run(label + ": ") { FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run(value));
            panel.Children.Add(line);
        }
    }

    /// <summary>Says whether the plugin is set up for one emulator config and which LaunchBox emulator that is.</summary>
    private string DescribeEmulator(string file, string[] executables)
    {
        try
        {
            var path = Path.Combine(directory, file);
            // Model 2 and Supermodel need no settings file: the plugin knows them by EMULATOR.INI or Config\Supermodel.ini.
            if (file is "unified-emulator-setup.model2.json" or "unified-emulator-setup.supermodel.json" && !File.Exists(path))
                return AutoInLaunchBox() is { } title ? t.Format("EmulatorAuto", title) : t["EmulatorAbsent"];
            // The others are recognised by their executable too: no settings file (or one that names no emulator)
            // means the first LaunchBox emulator with that executable.
            if (!File.Exists(path))
                return FirstInLaunchBox() is { } found ? t.Format("EmulatorOn", found) : t["EmulatorAbsent"];
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            var on = root.TryGetProperty("Enabled", out var enabled) ? enabled.ValueKind == System.Text.Json.JsonValueKind.True
                : file != PluginSettings.FileName;
            if (!on || root.TryGetProperty("GenericXInput", out var generic) && generic.ValueKind == System.Text.Json.JsonValueKind.False
                && !root.TryGetProperty("EmulatorId", out _))
                return FirstInLaunchBox() is null ? t["EmulatorAbsent"] : t["NoEmulator"];
            if (!root.TryGetProperty("EmulatorId", out var id) || id.GetString() is not { Length: > 0 } emulatorId)
                return FirstInLaunchBox() is { } any ? t.Format("EmulatorOn", any) : t["EmulatorAbsent"];
            var emulator = PluginHelper.DataManager?.GetEmulatorById(emulatorId);
            return t.Format("EmulatorOn", emulator?.Title ?? emulatorId);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return t.Format("Failed", ex.Message);
        }

        // The first LaunchBox emulator with one of these executables, by its title.
        string? FirstInLaunchBox() => PluginHelper.DataManager?.GetAllEmulators()?.FirstOrDefault(emulator =>
            executables.Contains(Path.GetFileName(emulator.ApplicationPath ?? ""), StringComparer.OrdinalIgnoreCase))?.Title;

        // The title of a LaunchBox emulator the plugin recognises by itself (LaunchBox keeps paths relative to its folder).
        string? AutoInLaunchBox() => PluginHelper.DataManager?.GetAllEmulators()?.FirstOrDefault(emulator =>
        {
            var application = emulator.ApplicationPath ?? "";
            if (!executables.Contains(Path.GetFileName(application), StringComparer.OrdinalIgnoreCase))
                return false;
            var full = Path.IsPathRooted(application) ? application : Path.GetFullPath(Path.Combine(directory, "..", "..", application));
            return Path.GetDirectoryName(full) is { } folder && (Model2Input.IsEmulatorFolder(folder)
                || File.Exists(Path.Combine(folder, "Config", "Supermodel.ini")) || File.Exists(Path.Combine(folder, "Config", "Supermodel.base.ini")));
        })?.Title;
    }

    /// <summary>Asks the pad helper which pads SDL3 sees; SDL never loads into the frontend itself.</summary>
    private string Probe()
    {
        var path = Path.Combine(directory, PadHelper.FileName);
        if (!File.Exists(path))
            return t.Format("HelperMissing", PadHelper.FileName);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path, "--probe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                WorkingDirectory = directory
            })!;
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(10000))
            {
                process.Kill();
                return t["HelperTimeout"];
            }
            var pads = output.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split('\t'))
                .ToList();
            if (pads.Count == 1 && pads[0][0] == "error")
                return t.Format("SdlFailed", pads[0].ElementAtOrDefault(1) ?? "");
            if (pads.Count == 0)
                return t["NoPads"];

            // The plugin prefers an XInput pad and otherwise takes the first other pad SDL knows as a gamepad.
            var described = pads.Select(pad => (Name: pad[0], XInput: pad.ElementAtOrDefault(1) == "xinput",
                Gamepad: pad.ElementAtOrDefault(2) == "gamepad", Gyro: pad.ElementAtOrDefault(3) == "gyro")).ToList();
            var used = WindowsXInput.ReadSlots() is { Count: > 0 }
                ? described.FindIndex(pad => pad.XInput)
                : described.FindIndex(pad => !pad.XInput && pad.Gamepad);
            return string.Join(Environment.NewLine, described.Select((pad, index) =>
            {
                var parts = new List<string> { pad.XInput ? t["KindXInput"] : t["KindOther"] };
                if (!pad.Gamepad)
                    parts.Add(t["NotGamepad"]);
                else if (!pad.XInput)
                    parts.Add(pad.Gyro ? t["WithGyro"] : t["WithoutGyro"]);
                if (index == used)
                    parts.Add(t["InUse"]);
                return $"• {pad.Name}: {string.Join(", ", parts)}";
            }));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return t.Format("Failed", ex.Message);
        }
    }

    private void Save()
    {
        if (!int.TryParse(defaultSpeed.Text.Trim().TrimEnd('%'), NumberStyles.Integer, CultureInfo.CurrentCulture, out var fallback)
            || fallback is < MinPercent or > MaxPercent)
        {
            MessageBox.Show(this, t.Format("InvalidDefault", MinPercent, MaxPercent),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (speeds.FirstOrDefault(row => row.Percent is < MinPercent or > MaxPercent) is { } bad)
        {
            MessageBox.Show(this, t.Format("InvalidGame", bad.Game, MinPercent, MaxPercent),
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            foreach (var (key, box) in switches)
                settings.Set(key, box.IsChecked == true);
            settings.SetText(RetroArchVideo.DriverKey, videoDriver);
            settings.SetMap(RetroArchVideo.ShadersKey, shaderChoices);
            settings.SetMap(RetroArchVideo.PlatformShadersKey, platformShaders);
            settings.SetMap(RetroArchVideo.GameShadersKey, gameShaders);
            settings.SetMap(RetroArchVideo.GamePadsKey, gamePads);
            settings.SetMap(RetroArchResolution.ModesKey, platformModes);
            settings.SetMap(RetroArchResolution.IntegerKey, platformInteger);
            settings.Save(directory);
            var entries = speeds.ToDictionary(row => row.Game, row => row.Value);
            var stored = GyroSpeeds.ReadAll(SpeedsPath);
            entries[GyroSpeeds.DefaultKey] = stored.TryGetValue(GyroSpeeds.DefaultKey, out var previous)
                && GyroAim.ToPercent(previous) == fallback ? previous : GyroAim.FromPercent(fallback);
            GyroSpeeds.WriteAll(SpeedsPath, entries);
            if (gameControls is not null)
                GameControls.WriteAll(Path.Combine(directory, GameControls.FileName), gameControls);
            // Games no longer in LaunchBox keep their choices; the others take the table's.
            var options = gameOptions.Where(entry => gameRows.All(row => row.Game.Key != entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value);
            foreach (var row in gameRows)
                if (row.Values.Where(pair => pair.Value is "1" or "0").ToDictionary(pair => pair.Key, pair => pair.Value == "1") is { Count: > 0 } own)
                    options[row.Game.Key] = own;
            GameOptions.WriteAll(Path.Combine(directory, GameOptions.FileName), options);
            if (keyboardKeys is not null)
                KeyboardKeys.Write(Path.Combine(directory, KeyboardKeys.FileName), keyboardKeys);
            DiagnosticLog.Write("Settings saved from the settings window.");
            MessageBox.Show(this, t["Saved"], Title,
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, t.Format("SaveFailed", ex.Message), Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // GyroAim.MinSpeed and MaxSpeed as percentages (a test checks they match).
    private const int MinPercent = 15, MaxPercent = 600;

    private string SpeedsPath => Path.Combine(directory, GyroSpeeds.FileName);

    private static void Open(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    }

    private static TextBlock Note(string text, Thickness margin)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = margin };
        note.SetResourceReference(TextBlock.ForegroundProperty, NoteBrushKey);
        return note;
    }

    private static ScrollViewer Scroll(UIElement content) =>
        new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    /// <summary>A LaunchBox game that runs on an emulator the plugin sets up, with the controls it has.</summary>
    private sealed record EmulatorGame(string Key, string Kind, string Rom, string Label, string Platform, IReadOnlyList<(string Id, string[] Names)> Controls);

    /// <summary>A row of an emulator's game table: the game's own choice for each option ("" default, "1" yes, "0" no).</summary>
    private sealed class GameRow
    {
        public EmulatorGame Game { get; init; } = null!;
        public string Label => Game.Label;
        public string Platform => Game.Platform;
        public bool HasControls => Game.Controls.Count > 0;
        public Dictionary<string, string> Values { get; } = [];
        /// <summary>Per option: false when the game cannot change it (see <see cref="EmulatorOptions.Fixed"/>).</summary>
        public Dictionary<string, bool> Editable { get; } = [];
        /// <summary>Per option: why the game cannot change it, shown as the cell's tooltip.</summary>
        public Dictionary<string, string?> Why { get; } = [];
    }

    private Dictionary<string, Dictionary<string, bool>> gameOptions = [];
    private readonly List<GameRow> gameRows = [];

    /// <summary>
    /// The games of the emulator pages: each emulator's page has its defaults and a table of its games, where each
    /// game can keep the default or say yes or no to an option, and open its own controls.
    /// </summary>
    private void LoadEmulatorGames()
    {
        gameOptions = GameOptions.ReadAll(Path.Combine(directory, GameOptions.FileName));
        gameControls = GameControls.ReadAll(Path.Combine(directory, GameControls.FileName));
        foreach (var game in FindEmulatorGames())
        {
            var row = new GameRow { Game = game };
            foreach (var option in EmulatorOptions.For(game.Kind)?.Options.Where(option => option.PerGame) ?? [])
                row.Values[option.Key] = "";
            foreach (var (key, value) in gameOptions.GetValueOrDefault(game.Key) ?? [])
                row.Values[key] = value ? "1" : "0";
            foreach (var key in row.Values.Keys.ToList())
            {
                var reason = EmulatorOptions.Fixed(game.Kind, game.Rom, key);
                row.Editable[key] = reason is null;
                row.Why[key] = reason is null ? null : t[reason];
                if (reason is not null)
                    row.Values[key] = FixedValue;
            }
            gameRows.Add(row);
        }
    }

    private string videoDriver;
    private readonly Dictionary<string, string> shaderChoices, platformShaders, platformModes, platformInteger, gameShaders, gamePads;

    /// <summary>A RetroArch game in the per-game shader table; its text follows its choice.</summary>
    private sealed class ShaderGameRow(string key, string label, string platform) : System.ComponentModel.INotifyPropertyChanged
    {
        private string shader = "";
        public string Key { get; } = key;
        public string Label { get; } = label;
        public string Platform { get; } = platform;
        /// <summary>FBNeo's button layout for this game ("" as the switch says); only FBNeo games have one.</summary>
        public string Pads { get; set; } = "";
        public bool HasPads { get; init; }
        public string Shader
        {
            get => shader;
            set
            {
                shader = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Shader)));
            }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>LaunchBox's games that run on RetroArch (their own emulator, else their platform's default).</summary>
    private List<(string Key, string Label, string Platform, bool Fbneo)> FindRetroArchGames()
    {
        var emulators = PluginHelper.DataManager?.GetAllEmulators() ?? [];
        var defaults = new Dictionary<string, IEmulator>(StringComparer.OrdinalIgnoreCase);
        foreach (var emulator in emulators)
            foreach (var platform in emulator.GetAllEmulatorPlatforms() ?? [])
                if (platform.IsDefault && platform.Platform is { } name && !defaults.ContainsKey(name))
                    defaults[name] = emulator;
        // The same command line the launch uses: it names the core. One answer per emulator, platform and own line.
        var cores = new Dictionary<(string?, string?, string?), bool>();
        bool IsFbneo(IGame game)
        {
            var emulator = !string.IsNullOrEmpty(game.EmulatorId) ? emulators.FirstOrDefault(entry => entry.Id == game.EmulatorId)
                : game.Platform is { } platform ? defaults.GetValueOrDefault(platform) : null;
            var key = (emulator?.Id, game.Platform, game.CommandLine);
            if (!cores.TryGetValue(key, out var fbneo))
                cores[key] = fbneo = emulator is not null
                    && RetroArchVideo.IsFbneo(Lightgun.CorePath(UnifiedEmulatorSetupPlugin.CommandLine(game, emulator), directory));
            return fbneo;
        }
        static bool IsRetroArch(IEmulator? emulator) =>
            Path.GetFileName(emulator?.ApplicationPath ?? "").Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase);
        // Each emulator and platform looked up once, not once per game.
        var byId = emulators.Where(emulator => emulator.Id is not null).GroupBy(emulator => emulator.Id)
            .ToDictionary(group => group.Key, group => IsRetroArch(group.First()), StringComparer.OrdinalIgnoreCase);
        var byPlatform = defaults.ToDictionary(entry => entry.Key, entry => IsRetroArch(entry.Value), StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>();
        var games = new List<(string Key, string Label, string Platform, bool Fbneo)>();
        foreach (var game in PluginHelper.DataManager?.GetAllGames() ?? [])
        {
            var id = game.EmulatorId;
            var retroArch = !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var own) ? own
                : game.Platform is { } platform && byPlatform.GetValueOrDefault(platform);
            if (!retroArch || string.IsNullOrWhiteSpace(game.ApplicationPath) || Path.GetFileNameWithoutExtension(game.ApplicationPath).Length == 0)
                continue;
            var key = RetroArchVideo.GameShaderKey(game.ApplicationPath);
            if (seen.Add(key))
                games.Add((key, game.Title ?? key, game.Platform ?? "", IsFbneo(game)));
        }
        return games.OrderBy(game => game.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// RetroArch's per-game shaders: a table of the games with a shader of their own and of those the search finds
    /// (at most <see cref="ShownGames"/>), where each can keep its platform's shader or have its own (a 480i
    /// PlayStation game, say). Under LaunchBox's Fluent theme each DataGrid row costs about 19 ms (1840 games took
    /// 35 s), so the table holds only these rows, and a note says it is loading while they are drawn.
    /// </summary>
    private const int ShownGames = 50;

    /// <summary>A shader choice as the tables show it: the preset's name without its folder (the full path is the tooltip).</summary>
    private string ShaderName(string choice) => choice.Length == 0 ? t["ChoiceLeave"] : choice == RetroArchVideo.None ? t["ShaderNone"]
        : Path.GetFileNameWithoutExtension(choice.Replace('\\', '/').Split('/')[^1]) + (PresetFound(choice) ? "" : " " + t["ShaderMissing"]);

    private readonly Dictionary<string, bool> presetFound = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether RetroArch's shader folder has this preset (also when its folder was renamed); remembered per choice.</summary>
    private bool PresetFound(string choice)
    {
        if (presetFound.TryGetValue(choice, out var found))
            return found;
        var retroArch = RetroArchFolder();
        found = retroArch is null || RetroArchVideo.FindPreset(retroArch, choice, RetroArchVideo.Driver(retroArch, videoDriver)) is not null;
        return presetFound[choice] = found;
    }

    private FrameworkElement BuildRetroArchGames()
    {
        var head = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        head.Children.Add(Note(t["ShaderGameHelp"], new Thickness(0, 0, 0, 6)));
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 6), MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var searchBar = new StackPanel { Orientation = Orientation.Horizontal };
        searchBar.Children.Add(new TextBlock { Text = t["Search"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
        searchBar.Children.Add(search);
        head.Children.Add(searchBar);
        var page = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        page.Children.Add(head);
        if (RetroArchFolder() is not { } retroArch)
        {
            page.Children.Add(Note(t["RetroArchNotFound"], new Thickness(0)));
            return page;
        }
        string Text(string choice, string platform) => choice.Length > 0 ? ShaderName(choice)
            : OfPlatform(platform);
        // What a game with no shader of its own gets.
        string OfPlatform(string platform) => t.Format("ShaderOfPlatform", ShaderName(platformShaders.GetValueOrDefault(platform, "") is { Length: > 0 } own
            ? own : shaderChoices.GetValueOrDefault(RetroArchVideo.AllCores, "")));
        // The games are read off the UI thread when the tab is first shown, so LaunchBox does not stop meanwhile.
        var loading = Note(t["LoadingGames"], new Thickness(0, 4, 0, 0));
        page.Children.Add(loading);
        var started = false;
        page.IsVisibleChanged += async (_, _) =>
        {
            if (started || !page.IsVisible)
                return;
            started = true;
            var clock = Stopwatch.StartNew();
            DiagnosticLog.Write("Settings: reading RetroArch games.");
            List<(string Key, string Label, string Platform, bool Fbneo)> games;
            try
            {
                games = await Task.Run(FindRetroArchGames);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Settings: RetroArch games not read: {ex.Message}");
                games = [];
            }
            var read = clock.ElapsedMilliseconds;
            page.Children.Remove(loading);
            Fill(games);
            _ = page.Dispatcher.BeginInvoke(() => DiagnosticLog.Write(
                $"Settings: {games.Count} RetroArch games read in {read} ms, table shown in {clock.ElapsedMilliseconds - read} ms."),
                System.Windows.Threading.DispatcherPriority.ContextIdle);
        };
        return page;

        void Fill(List<(string Key, string Label, string Platform, bool Fbneo)> games)
        {
            if (games.Count == 0)
            {
                page.Children.Add(Note(t["EmulatorNoGames"], new Thickness(0, 4, 0, 0)));
                return;
            }
            var count = Note("", new Thickness(0, 0, 0, 4));
            DockPanel.SetDock(count, Dock.Top);
            page.Children.Add(count);
            var busy = Note(t["LoadingGames"], new Thickness(0, 0, 0, 4));
            busy.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(busy, Dock.Top);
            page.Children.Add(busy);
            var rows = new ObservableCollection<ShaderGameRow>();
            var table = new DataGrid
            {
                ItemsSource = rows, AutoGenerateColumns = false, CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column
            };
            table.Columns.Add(new DataGridTextColumn
            {
                Header = t["ColumnGame"], Binding = new System.Windows.Data.Binding(nameof(ShaderGameRow.Label)), IsReadOnly = true,
                Width = new DataGridLength(2, DataGridLengthUnitType.Star), MinWidth = 200
            });
            table.Columns.Add(new DataGridTextColumn
            {
                Header = t["ColumnPlatform"], Binding = new System.Windows.Data.Binding(nameof(ShaderGameRow.Platform)), IsReadOnly = true, Width = 170
            });
            table.Columns.Add(new DataGridTextColumn
            {
                Header = t["ColumnShader"], Binding = new System.Windows.Data.Binding(nameof(ShaderGameRow.Shader)), IsReadOnly = true,
                Width = new DataGridLength(1.4, DataGridLengthUnitType.Star), MinWidth = 160
            });
            var button = new FrameworkElementFactory(typeof(Button));
            button.SetValue(ContentControl.ContentProperty, t["ShaderChoose"]);
            button.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) =>
            {
                if (sender is not FrameworkElement { DataContext: ShaderGameRow row }
                    || PickShader(retroArch, row.Label, gameShaders.GetValueOrDefault(row.Key, ""), OfPlatform(row.Platform)) is not { } picked)
                    return;
                gameShaders[row.Key] = picked;
                row.Shader = Text(picked, row.Platform);
            }));
            table.Columns.Add(new DataGridTemplateColumn { Header = "", CellTemplate = new DataTemplate { VisualTree = button }, Width = 100 });
            // FBNeo's games: its Modern (arcade stick) or normal buttons.
            var padChoices = new List<ComboItem>
            {
                new("", t["PadsDefault"]),
                new(RetroArchVideo.PadsModern, t["PadsModern"]), new(RetroArchVideo.PadsClassic, t["PadsClassic"])
            };
            var pads = new FrameworkElementFactory(typeof(ComboBox));
            pads.SetValue(ItemsControl.ItemsSourceProperty, padChoices);
            pads.SetValue(ItemsControl.DisplayMemberPathProperty, nameof(ComboItem.Label));
            pads.SetValue(System.Windows.Controls.Primitives.Selector.SelectedValuePathProperty, nameof(ComboItem.Value));
            pads.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty, new System.Windows.Data.Binding(nameof(ShaderGameRow.Pads))
            {
                Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
            });
            pads.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(ShaderGameRow.HasPads)) { Converter = new BooleanToVisibilityConverter() });
            pads.AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler((sender, _) =>
            {
                if (sender is ComboBox { DataContext: ShaderGameRow { HasPads: true } row, SelectedValue: string picked })
                    gamePads[row.Key] = picked;
            }));
            table.Columns.Add(new DataGridTemplateColumn { Header = t["ColumnPads"], CellTemplate = new DataTemplate { VisualTree = pads }, Width = 170 });
            page.Children.Add(table);
            // The games with their own shader or buttons, then those the search finds (two letters at least), up to ShownGames.
            // The note is drawn first: drawing the rows holds the window.
            async Task Update()
            {
                var text = search.Text.Trim();
                var found = text.Length < 2 ? [] : games.Where(game => game.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                    || game.Platform.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();
                var shown = games.Where(game => gameShaders.GetValueOrDefault(game.Key, "").Length > 0
                        || game.Fbneo && gamePads.GetValueOrDefault(game.Key, "").Length > 0)
                    .Concat(found).DistinctBy(game => game.Key).Take(ShownGames).ToList();
                count.Text = found.Count > ShownGames ? t.Format("ShaderGameMore", ShownGames, found.Count)
                    : t.Format("ShaderGameCount", games.Count);
                if (shown.Count > 0)
                {
                    busy.Visibility = Visibility.Visible;
                    await page.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                }
                var clock = Stopwatch.StartNew();
                rows.Clear();
                foreach (var game in shown)
                    rows.Add(new ShaderGameRow(game.Key, game.Label, game.Platform)
                    {
                        HasPads = game.Fbneo, Pads = gamePads.GetValueOrDefault(game.Key, ""), Shader = Text(gameShaders.GetValueOrDefault(game.Key, ""), game.Platform)
                    });
                await page.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                busy.Visibility = Visibility.Collapsed;
                if (shown.Count > 0)
                    DiagnosticLog.Write($"Settings: {shown.Count} RetroArch games shown in {clock.ElapsedMilliseconds} ms.");
            }
            // Typing redraws the table only after a short pause.
            var pause = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            pause.Tick += async (_, _) =>
            {
                pause.Stop();
                await Update();
            };
            search.TextChanged += (_, _) =>
            {
                pause.Stop();
                pause.Start();
            };
            _ = Update();
        }
    }

    /// <summary>RetroArch's folder: LaunchBox's RetroArch emulator, else Emulators\RetroArch under LaunchBox.</summary>
    private string? RetroArchFolder()
    {
        var root = Path.GetFullPath(Path.Combine(directory, "..", ".."));
        var folders = InLaunchBox(GameControls.RetroArch).Select(emulator => emulator.ApplicationPath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetDirectoryName(Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path))))
            .Append(Path.Combine(root, "Emulators", "RetroArch"));
        return folders.FirstOrDefault(folder => folder is not null && File.Exists(Path.Combine(folder, "retroarch.cfg")));
    }

    /// <summary>
    /// The Model 2 games in LaunchBox whose script in the emulator's scripts folder cannot turn widescreen on (gun
    /// games are left out: they stay in 4:3). Empty when the emulator's folder is not found.
    /// </summary>
    private List<string> Model2NoWideScript()
    {
        var root = Path.GetFullPath(Path.Combine(directory, "..", ".."));
        var folder = InLaunchBox(GameControls.Model2).Select(emulator => emulator.ApplicationPath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetDirectoryName(Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path))))
            .FirstOrDefault(path => path is not null && DisplayResolution.IsModel2Folder(path));
        if (folder is null)
            return [];
        return gameRows.Where(row => row.Game.Kind == GameControls.Model2 && !Model2Input.IsShooter(row.Game.Rom)
                && !DisplayResolution.Model2HasWideScript(folder, row.Game.Rom))
            .Select(row => row.Game.Label).Distinct().OrderBy(label => label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>RetroArch's video driver, for every platform: a line of the Default tab.</summary>
    private void AddVideoDriver(StackPanel top)
    {
        var driverLine = new StackPanel { Orientation = Orientation.Horizontal };
        driverLine.Children.Add(new TextBlock { Text = t["VideoDriver"], FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var drivers = new ComboBox { MinWidth = 180, Margin = new Thickness(10, 0, 0, 0) };
        string DriverLabel(string driver) => driver switch
        {
            "vulkan" => "Vulkan", "d3d11" => "Direct3D 11", "d3d12" => "Direct3D 12", "glcore" => "OpenGL (glcore)", _ => driver
        };
        drivers.Items.Add(new ComboBoxItem { Content = t["ChoiceLeave"], Tag = "" });
        foreach (var driver in RetroArchVideo.Drivers.Concat(RetroArchVideo.Drivers.Contains(videoDriver) || videoDriver.Length == 0 ? [] : new[] { videoDriver }))
            drivers.Items.Add(new ComboBoxItem { Content = DriverLabel(driver), Tag = driver });
        drivers.SelectedItem = drivers.Items.Cast<ComboBoxItem>().First(item => (string)item.Tag == videoDriver);
        drivers.SelectionChanged += (_, _) => videoDriver = (string)((ComboBoxItem)drivers.SelectedItem).Tag;
        driverLine.Children.Add(drivers);
        top.Children.Add(driverLine);
        top.Children.Add(Note(t["VideoDriver.Detail"], new Thickness(22, 2, 0, 10)));
    }

    /// <summary>
    /// Per LaunchBox RetroArch platform: the shader, 3D resolution and integer scaling. The
    /// help and the table's column names stay in place; only the table's rows scroll.
    /// </summary>
    private FrameworkElement BuildRetroArchPlatforms()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        var page = new DockPanel();
        Grid.SetIsSharedSizeScope(page, true);
        DockPanel.SetDock(panel, Dock.Top);
        page.Children.Add(panel);
        panel.Children.Add(new TextBlock { Text = t["ShaderHeading"], FontWeight = FontWeights.SemiBold });
        panel.Children.Add(Note(t["ShaderHelp"], new Thickness(0, 2, 0, 6)));
        if (RetroArchFolder() is not { } retroArch)
        {
            panel.Children.Add(Note(t["RetroArchNotFound"], new Thickness(0, 0, 0, 0)));
            return Scroll(page);
        }
        // LaunchBox's RetroArch platforms with the cores they use (the emulator's own command line when the platform
        // has none). A platform's shader is written as its core's preset before each of its games.
        var platforms = new SortedDictionary<string, (SortedSet<string> Names, bool Resolution)>(StringComparer.CurrentCultureIgnoreCase);
        var known = InLaunchBoxPlatforms();
        foreach (var emulator in InLaunchBox(GameControls.RetroArch))
            foreach (var platform in emulator.GetAllEmulatorPlatforms() ?? [])
                if (!string.IsNullOrWhiteSpace(platform.Platform) && known(platform.Platform)
                    && Lightgun.CorePath(string.IsNullOrWhiteSpace(platform.CommandLine) ? emulator.CommandLine : platform.CommandLine, retroArch) is { } path)
                {
                    if (!platforms.TryGetValue(platform.Platform, out var entry))
                        entry = (new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase), false);
                    entry.Names.Add(RetroArchVideo.CoreName(retroArch, path) ?? RetroArchVideo.CoreId(path));
                    platforms[platform.Platform] = (entry.Names, entry.Resolution || RetroArchResolution.Supports(RetroArchVideo.CoreId(path)));
                }
        panel.Children.Add(Note(t["ResolutionHelp"], new Thickness(0, 0, 0, 6)));

        // The column names in a grid of their own above the scrolling rows; shared sizes keep the columns aligned,
        // and the names leave room for the rows' scroll bar.
        Grid Columns()
        {
            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var group in new[] { "Choose", "Resolution", "Integer" })
                columns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = group });
            return columns;
        }
        var heads = Columns();
        heads.Margin = new Thickness(0, 0, SystemParameters.VerticalScrollBarWidth, 0);
        heads.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (text, column, help) in new[] { (t["ColumnPlatform"], 0, (string?)null), (t["ColumnShader"], 1, t["ShaderHelp"]),
            (t["ColumnResolution"], 3, t["ResolutionHelp"]), (t["ColumnInteger"], 4, t["ResolutionHelp"]) })
        {
            var head = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(column >= 3 ? 10 : 0, 0, 0, 4),
                ToolTip = help is null ? null : new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 } };
            Grid.SetColumn(head, column);
            heads.Children.Add(head);
        }
        var line = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = heads };
        line.SetResourceReference(Border.BorderBrushProperty, NoteBrushKey);
        DockPanel.SetDock(line, Dock.Top);
        page.Children.Add(line);
        var grid = Columns();
        // A platform with no shader of its own gets the one for every platform, or RetroArch's when that has none too.
        string Unset(bool every) => !every && shaderChoices.GetValueOrDefault(RetroArchVideo.AllCores, "") is { Length: > 0 } shared
            ? t.Format("ShaderOfAll", ShaderName(shared)) : ShaderName("");
        var refresh = new List<Action>();
        void Row(Dictionary<string, string> store, string key, string name, string? detail, string? platform = null, bool resolution = false)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new StackPanel { Margin = new Thickness(0, 4, 10, 4) };
            label.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(detail))
            {
                var platforms = Note(detail, new Thickness(0));
                platforms.MaxHeight = 34;
                platforms.TextTrimming = TextTrimming.CharacterEllipsis;
                platforms.ToolTip = detail;
                label.Children.Add(platforms);
            }
            var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
            void Show()
            {
                var choice = store.GetValueOrDefault(key, "");
                value.Text = choice.Length == 0 ? Unset(key == RetroArchVideo.AllCores) : ShaderName(choice);
                value.ToolTip = choice.Length == 0 || choice == RetroArchVideo.None ? value.Text : choice;
            }
            Show();
            refresh.Add(Show);
            var choose = new Button { Content = t["ShaderChoose"], Padding = new Thickness(8, 2, 8, 2), VerticalAlignment = VerticalAlignment.Center };
            choose.Click += (_, _) =>
            {
                if (PickShader(retroArch, name, store.GetValueOrDefault(key, ""), Unset(key == RetroArchVideo.AllCores)) is not { } picked)
                    return;
                store[key] = picked;
                refresh.ForEach(show => show());
            };
            var cells = new List<(UIElement, int)> { (label, 0), (value, 1), (choose, 2) };
            if (platform is not null && resolution)
            {
                // Automatic (no entry), the screen's size or native.
                var modes = new ComboBox { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MinWidth = 110 };
                foreach (var (mode, text) in new[] { ("", t["ResolutionAuto"]), (RetroArchResolution.Screen, t["ResolutionScreen"]), (RetroArchResolution.Native, t["ResolutionNative"]) })
                    modes.Items.Add(new ComboBoxItem { Content = text, Tag = mode });
                var current = platformModes.GetValueOrDefault(platform, "");
                modes.SelectedItem = modes.Items.Cast<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == current) ?? modes.Items[0];
                modes.SelectionChanged += (_, _) => platformModes[platform] = (string)((ComboBoxItem)modes.SelectedItem).Tag;
                cells.Add((modes, 3));
            }
            if (platform is not null)
            {
                // Three states: on, off, or RetroArch's own setting (no entry).
                var integer = new CheckBox { IsThreeState = true, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, ToolTip = t["ColumnInteger"] };
                integer.IsChecked = platformInteger.GetValueOrDefault(platform) switch { "true" => true, "false" => false, _ => null };
                void Store(object sender, RoutedEventArgs e) =>
                    platformInteger[platform] = integer.IsChecked switch { true => "true", false => "false", _ => "" };
                integer.Checked += Store;
                integer.Unchecked += Store;
                integer.Indeterminate += Store;
                cells.Add((integer, 4));
            }
            foreach (var (element, column) in cells)
            {
                Grid.SetRow(element, row);
                Grid.SetColumn(element, column);
                grid.Children.Add(element);
            }
        }
        Row(shaderChoices, RetroArchVideo.AllCores, t["ShaderAllCores"], null);
        foreach (var (platform, entry) in platforms)
            Row(platformShaders, platform, platform, string.Join(", ", entry.Names), platform, entry.Resolution);
        // Platforms no longer on RetroArch, and the per-core choices of earlier versions, while they hold a choice.
        foreach (var platform in platformShaders.Keys.Where(key => !platforms.ContainsKey(key)).Order(StringComparer.CurrentCultureIgnoreCase).ToList())
            Row(platformShaders, platform, platform, null, platform);
        foreach (var id in shaderChoices.Keys.Where(id => id != RetroArchVideo.AllCores).Order(StringComparer.Ordinal).ToList())
            Row(shaderChoices, id, t.Format("ShaderCoreRow", RetroArchVideo.CoreName(retroArch, id) ?? id), null);
        page.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Visible });
        return page;
    }

    /// <summary>
    /// The shader picker: what applies with no choice, "none" and every preset RetroArch's shader folder has for the video driver,
    /// narrowed by the search box (each word must be in the path). Null when cancelled.
    /// </summary>
    private string? PickShader(string retroArch, string core, string current, string unset)
    {
        var driver = RetroArchVideo.Driver(retroArch, videoDriver);
        var presets = RetroArchVideo.Presets(retroArch, driver);
        var dialog = new Window
        {
            Title = t.Format("ShaderPickTitle", core), Owner = this, Width = 720, Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = Background, Foreground = Foreground
        };
        dialog.Resources.MergedDictionaries.Add(Resources);
        var layout = new DockPanel { Margin = new Thickness(10) };
        var searchBar = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        searchBar.Children.Add(new TextBlock { Text = t["Search"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var search = new TextBox();
        searchBar.Children.Add(search);
        DockPanel.SetDock(searchBar, Dock.Top);
        var ok = new Button { Content = "OK", Width = 100, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = t["Close"], Width = 100, IsCancel = true };
        var buttons = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = true };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(ok);
        right.Children.Add(cancel);
        DockPanel.SetDock(right, Dock.Right);
        buttons.Children.Add(right);
        buttons.Children.Add(Note(t.Format("ShaderCount", presets.Count, RetroArchVideo.ShaderDirectory(retroArch)), new Thickness(0)));
        DockPanel.SetDock(buttons, Dock.Bottom);
        var list = new ListBox();
        layout.Children.Add(searchBar);
        layout.Children.Add(buttons);
        layout.Children.Add(list);
        dialog.Content = layout;

        void Fill()
        {
            var words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            list.Items.Clear();
            list.Items.Add(new ListBoxItem { Content = unset, Tag = "", FontWeight = FontWeights.SemiBold });
            list.Items.Add(new ListBoxItem { Content = t["ShaderNone"], Tag = RetroArchVideo.None, FontWeight = FontWeights.SemiBold });
            foreach (var preset in presets.Where(preset => words.All(word => preset.Contains(word, StringComparison.OrdinalIgnoreCase))))
                list.Items.Add(new ListBoxItem { Content = preset, Tag = preset });
            list.SelectedItem = list.Items.Cast<ListBoxItem>().FirstOrDefault(item => (string)item.Tag == current);
            if (list.SelectedItem is not null)
                list.ScrollIntoView(list.SelectedItem);
        }
        Fill();
        search.TextChanged += (_, _) => Fill();
        string? picked = null;
        void Accept()
        {
            if (list.SelectedItem is not ListBoxItem { Tag: string tag })
                return;
            picked = tag;
            dialog.DialogResult = true;
        }
        ok.Click += (_, _) => Accept();
        list.MouseDoubleClick += (_, _) => Accept();
        dialog.Loaded += (_, _) => search.Focus();
        return dialog.ShowDialog() == true ? picked : null;
    }

    /// <summary>The title of a group of options: plain text (the options' own names are the bold ones) over a thin line.</summary>
    private static Border SectionTitle(string text, bool first = false) => new()
    {
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, 0x80, 0x80, 0x80)), BorderThickness = new Thickness(0, 0, 0, 1),
        Margin = new Thickness(0, first ? 0 : 10, 8, 8), Padding = new Thickness(0, 0, 0, 3),
        Child = new TextBlock { Text = text, FontSize = 13 }
    };

    private CheckBox OptionBox(string key, string text)
    {
        if (!switches.TryGetValue(key, out var box))
            switches[key] = box = new CheckBox { Content = t[text], IsChecked = settings.Get(key), FontWeight = FontWeights.SemiBold };
        if (box.Parent is Panel parent)
            parent.Children.Remove(box);
        return box;
    }

    private UIElement EmulatorPage(string kind, Action refresh)
    {
        var top = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var options = EmulatorOptions.For(kind)!.Options;
        var whole = new DockPanel();
        var header = EmulatorHeader(kind);
        DockPanel.SetDock(header, Dock.Top);
        whole.Children.Add(header);
        foreach (var group in options.GroupBy(option => option.Group).OrderBy(group => group.Key))
        {
            top.Children.Add(SectionTitle(t["Group." + group.Key], first: top.Children.Count == 0));
            foreach (var option in group)
            {
                top.Children.Add(OptionBox(option.Key, option.Text));
                top.Children.Add(Note(t[option.Text + ".Detail"], new Thickness(22, 2, 0, 10)));
            }
            if (group.Key == OptionGroup.Picture && kind == GameControls.RetroArch)
                AddVideoDriver(top);
            if (group.Key == OptionGroup.Picture && kind == GameControls.Model2)
                AddNoWideScript();
            if (group.Key == OptionGroup.Controller && kind is GameControls.Model2 or GameControls.Supermodel)
                top.Children.Add(Note(t[kind == GameControls.Model2 ? "Model2SdlDigital" : "SupermodelSdlDigital"], new Thickness(0, 0, 0, 10)));
        }
        void AddNoWideScript()
        {
            if (Model2NoWideScript() is { Count: > 0 } noScript)
            {
                var line = Note(t.Format("Model2NoWideScript", string.Join(", ", noScript)), new Thickness(0, 0, 0, 10));
                line.MaxHeight = 70;
                line.TextTrimming = TextTrimming.CharacterEllipsis;
                line.ToolTip = string.Join(Environment.NewLine, noScript);
                top.Children.Add(line);
            }
        }
        top.Children.Add(Note(t["AppliesNextGame"], new Thickness(0, 0, 0, 10)));
        top.Children.Add(RestoreSection(kind, refresh));
        // What the plugin told the player about this emulator's games, and its problems no setting fixes.
        var notices = KnownIssues.Recent(directory).Where(notice => notice.Emulator == kind).ToList();
        if (notices.Count > 0)
        {
            top.Children.Add(SectionTitle(t["KnownIssues"]));
            foreach (var notice in notices)
            {
                var line = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
                line.Inlines.Add(new System.Windows.Documents.Run($"{notice.When:dd/MM HH:mm} · {notice.Game}: ") { FontWeight = FontWeights.SemiBold });
                line.Inlines.Add(new System.Windows.Documents.Run(notice.Text));
                top.Children.Add(line);
            }
        }
        if (KnownIssues.LimitsFor(kind) is { Count: > 0 } limits)
        {
            top.Children.Add(SectionTitle(t["KnownLimits"]));
            foreach (var limit in limits)
                top.Children.Add(new TextBlock { Text = t[limit], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        }
        var perGame = options.Where(option => option.PerGame).ToList();
        if (kind == GameControls.RetroArch)
        {
            // RetroArch has no per-game options of the usual kind: its platforms and games choose shaders and sizes.
            var retroArchTabs = new TabControl();
            retroArchTabs.Items.Add(new TabItem { Header = t["EmulatorDefaults"], Content = Scroll(top) });
            retroArchTabs.Items.Add(new TabItem { Header = t["EmulatorPerPlatform"], Content = BuildRetroArchPlatforms() });
            retroArchTabs.Items.Add(new TabItem { Header = t["EmulatorPerGame"], Content = BuildRetroArchGames() });
            whole.Children.Add(retroArchTabs);
            return whole;
        }
        if (perGame.Count == 0)
        {
            whole.Children.Add(Scroll(top));
            return whole;
        }
        // The default's label follows the box above.
        foreach (var option in perGame)
        {
            var box = switches[option.Key];
            // One handler per box: the page is rebuilt on each change, and each build has its own Refresh.
            if (refreshers.Remove(option.Key, out var previous))
            {
                box.Checked -= previous;
                box.Unchecked -= previous;
            }
            box.Checked += Refresh;
            box.Unchecked += Refresh;
            refreshers[option.Key] = Refresh;
        }
        var head = new StackPanel();
        head.Children.Add(Note(t["EmulatorPerGameHelp"], new Thickness(0, 0, 0, 6)));
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 6), MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var searchBar = new StackPanel { Orientation = Orientation.Horizontal };
        searchBar.Children.Add(new TextBlock { Text = t["Search"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 6) });
        searchBar.Children.Add(search);
        head.Children.Add(searchBar);

        var rows = new ObservableCollection<GameRow>(gameRows.Where(row => row.Game.Kind == kind));
        var table = new DataGrid
        {
            ItemsSource = rows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        table.Columns.Add(new DataGridTextColumn
        {
            Header = t["ColumnGame"], Binding = new System.Windows.Data.Binding(nameof(GameRow.Label)), IsReadOnly = true,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 180
        });
        table.Columns.Add(new DataGridTextColumn
        {
            Header = t["ColumnPlatform"], Binding = new System.Windows.Data.Binding(nameof(GameRow.Platform)), IsReadOnly = true,
            Width = DataGridLength.Auto, MaxWidth = 170
        });
        foreach (var option in perGame)
        {
            var choices = new List<ComboItem>
            {
                new("", t.Format("OptionDefault", switches[option.Key].IsChecked == true ? t[option.On] : t[option.Off])),
                new("1", t[option.On]), new("0", t[option.Off]),
                // Shown only by games that cannot change the option; never offered in the list.
                new(FixedValue, t["Model2GunFourThree.Short"], Hidden: true)
            };
            var itemStyle = new Style(typeof(ComboBoxItem));
            var hidden = new DataTrigger { Binding = new System.Windows.Data.Binding(nameof(ComboItem.Hidden)), Value = true };
            hidden.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
            itemStyle.Triggers.Add(hidden);
            var combo = new FrameworkElementFactory(typeof(ComboBox));
            combo.SetValue(ItemsControl.ItemsSourceProperty, choices);
            combo.SetValue(ItemsControl.DisplayMemberPathProperty, nameof(ComboItem.Label));
            combo.SetValue(ItemsControl.ItemContainerStyleProperty, itemStyle);
            combo.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding($"Editable[{option.Key}]") { FallbackValue = true });
            combo.SetBinding(ToolTipProperty, new System.Windows.Data.Binding($"Why[{option.Key}]"));
            combo.SetValue(ToolTipService.ShowOnDisabledProperty, true);
            combo.SetValue(System.Windows.Controls.Primitives.Selector.SelectedValuePathProperty, nameof(ComboItem.Value));
            combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty,
                new System.Windows.Data.Binding($"Values[{option.Key}]")
                {
                    Mode = System.Windows.Data.BindingMode.TwoWay,
                    UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged,
                    TargetNullValue = "",
                    FallbackValue = ""
                });
            table.Columns.Add(new DataGridTemplateColumn
            {
                Header = t[option.Text + ".Column"], CellTemplate = new DataTemplate { VisualTree = combo },
                // As wide as its text: the theme's boxes cut "Default (Screen)" in a fixed column.
                Width = DataGridLength.Auto, MinWidth = 110
            });
        }
        var button = new FrameworkElementFactory(typeof(Button));
        button.SetValue(ContentControl.ContentProperty, t["ControlsButton"]);
        button.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding(nameof(GameRow.HasControls)));
        button.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is FrameworkElement { DataContext: GameRow row })
                EditControls(row.Game);
        }));
        table.Columns.Add(new DataGridTemplateColumn
        {
            Header = t["ColumnControls"], CellTemplate = new DataTemplate { VisualTree = button }, Width = 110
        });

        var view = System.Windows.Data.CollectionViewSource.GetDefaultView(rows);
        search.TextChanged += (_, _) => view.Filter = search.Text.Trim() is { Length: > 0 } text
            ? entry => ((GameRow)entry).Label.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || ((GameRow)entry).Platform.Contains(text, StringComparison.CurrentCultureIgnoreCase) : null;

        var panel = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(head, Dock.Top);
        panel.Children.Add(head);
        if (rows.Count == 0)
        {
            var empty = Note(t["EmulatorNoGames"], new Thickness(0, 4, 0, 0));
            DockPanel.SetDock(empty, Dock.Top);
            panel.Children.Add(empty);
        }
        panel.Children.Add(table);
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = t["EmulatorDefaults"], Content = Scroll(top) });
        tabs.Items.Add(new TabItem { Header = t["EmulatorPerGame"], Content = panel });
        whole.Children.Add(tabs);
        return whole;

        void Refresh(object sender, RoutedEventArgs e) => refresh();
    }

    /// <summary>
    /// Restore originals: the files of this emulator's folders go back to their .original copies and the emulator is
    /// paused (see <see cref="EmulatorRestore"/>); a paused one only offers to be turned back on.
    /// </summary>
    private StackPanel RestoreSection(string kind, Action refresh)
    {
        var name = EmulatorOptions.For(kind)!.Name;
        var section = new StackPanel { Margin = new Thickness(0, 6, 0, 10) };
        section.Children.Add(SectionTitle(t["RestoreTitle"]));
        var paused = EmulatorRestore.IsPaused(directory, kind);
        section.Children.Add(Note(paused ? t["PausedNote"] : t["RestoreHelp"], new Thickness(0, 0, 0, 6)));
        var button = new Button
        {
            Content = paused ? t["ResumeButton"] : t["RestoreButton"], HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 3, 12, 3)
        };
        button.Click += (_, _) =>
        {
            try
            {
                if (paused)
                    EmulatorRestore.SetPaused(directory, kind, false);
                else if (!Restore(kind, name))
                    return;
                DiagnosticLog.Write($"Settings: {name} {(paused ? "turned back on" : "paused")}.");
                refresh();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, t.Format("RestoreFailed", ex.Message), Title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };
        section.Children.Add(button);
        return section;
    }

    /// <summary>Asks, then restores this emulator's originals and pauses it; false when nothing was done.</summary>
    private bool Restore(string kind, string name)
    {
        var executables = ExecutablesOf(kind);
        if (executables.Select(Path.GetFileNameWithoutExtension).Any(process =>
            {
                var running = Process.GetProcessesByName(process);
                foreach (var each in running)
                    each.Dispose();
                return running.Length > 0;
            }))
        {
            MessageBox.Show(this, t.Format("RestoreRunning", name), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var root = Path.GetFullPath(Path.Combine(directory, "..", ".."));
        var folders = InLaunchBox(kind).Select(emulator => emulator.ApplicationPath!)
            .Select(path => Path.GetDirectoryName(Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(root, path))))
            .OfType<string>().ToList();
        var pairs = EmulatorRestore.Find(folders);
        var list = string.Join(Environment.NewLine, pairs.Take(15).Select(pair => pair.Target))
            + (pairs.Count > 15 ? Environment.NewLine + "…" : "");
        var question = pairs.Count == 0 ? t.Format("RestoreNone", name)
            : t.Format("RestoreConfirm", pairs.Count, name, Environment.NewLine, list);
        if (MessageBox.Show(this, question, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return false;
        var restored = EmulatorRestore.Restore(pairs);
        EmulatorRestore.SetPaused(directory, kind, true);
        foreach (var file in restored)
            DiagnosticLog.Write($"Settings: {name} original restored: {file}.");
        MessageBox.Show(this, t.Format("RestoreDone", restored.Count, name), Title, MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    /// <summary>LaunchBox's games on the emulators the plugin sets up, with the controls each game has.</summary>
    private List<EmulatorGame> FindEmulatorGames()
    {
        var root = Path.GetFullPath(Path.Combine(directory, "..", ".."));
        var emulators = PluginHelper.DataManager?.GetAllEmulators() ?? [];
        string Full(string path) => Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(root, path));
        // Every emulator each platform lists, the default first: a game can be started in any of them (a Model 2 game
        // in RetroArch's FBNeo by default and in the Model 2 Emulator from its menu).
        var byPlatform = new Dictionary<string, List<IEmulator>>(StringComparer.OrdinalIgnoreCase);
        foreach (var emulator in emulators)
            foreach (var platform in emulator.GetAllEmulatorPlatforms() ?? [])
                if (platform.Platform is { } name)
                {
                    if (!byPlatform.TryGetValue(name, out var list))
                        byPlatform[name] = list = [];
                    if (!list.Contains(emulator))
                    {
                        if (platform.IsDefault)
                            list.Insert(0, emulator);
                        else
                            list.Add(emulator);
                    }
                }

        var games = new List<EmulatorGame>();
        var seen = new HashSet<string>();
        var gamesXml = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in (PluginHelper.DataManager?.GetAllGames() ?? []).OrderBy(game => game.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var own = string.IsNullOrEmpty(game.EmulatorId) ? null : PluginHelper.DataManager?.GetEmulatorById(game.EmulatorId);
            var candidates = (own is null ? [] : new[] { own })
                .Concat(game.Platform is { } platform && byPlatform.TryGetValue(platform, out var listed) ? listed : []);
            foreach (var emulator in candidates)
            {
                if (emulator?.ApplicationPath is not { Length: > 0 } application || GameControls.EmulatorFor(application) is not { } kind
                    || Path.GetFileNameWithoutExtension(game.ApplicationPath) is not { Length: > 0 } rom
                    || !seen.Add(GameControls.Key(kind, rom)))
                    continue;
                IReadOnlyList<(string Id, string[] Names)> controls;
                if (kind == GameControls.Model2)
                    controls = Model2Input.Controls(rom);
                else if (kind == GameControls.Pcsx2)
                    controls = Pcsx2Input.Controls();
                else if (kind == GameControls.Ryujinx)
                    controls = RyujinxInput.Controls();
                else if (kind == GameControls.Cemu)
                    controls = CemuInput.Controls();
                else if (kind == GameControls.Eden)
                    controls = EdenInput.Controls();
                else if (kind == GameControls.Dolphin)
                    controls = DolphinInput.Controls(game.Platform?.Contains("Wii", StringComparison.OrdinalIgnoreCase) == true);
                else
                {
                    var folder = Path.GetDirectoryName(Full(application))!;
                    if (!gamesXml.TryGetValue(folder, out var xml))
                        gamesXml[folder] = xml = ReadText(Path.Combine(folder, "Config", "Games.xml"));
                    controls = xml is null ? [] : SupermodelProfile.Controls(xml, rom);
                }
                games.Add(new EmulatorGame(GameControls.Key(kind, rom), kind, rom, game.Title ?? rom, game.Platform ?? "", controls));
            }
        }
        return games;
    }

    /// <summary>
    /// A game's controls, like RetroArch's game remaps: each control the game has, on the RetroPad input RetroArch's
    /// layout gives it, can be moved to another input. The pad button and the keyboard key follow.
    /// </summary>
    private void EditControls(EmulatorGame game)
    {
        var keyboard = keyboardKeys ?? RetroPad.DefaultKeyboard;
        var rows = new ObservableCollection<ControlRow>();
        var top = new StackPanel { Margin = new Thickness(12, 12, 12, 8) };
        top.Children.Add(new TextBlock { Text = game.Label, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        top.Children.Add(Note(t["GameControlsHelp"], new Thickness(0, 0, 0, 8)));
        var reset = new Button { Content = t["GameControlsReset"], Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left };
        top.Children.Add(reset);
        var grid = new DataGrid
        {
            ItemsSource = rows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserSortColumns = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            Margin = new Thickness(12, 0, 12, 6)
        };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = t["ColumnControl"], Binding = new System.Windows.Data.Binding(nameof(ControlRow.Control)), IsReadOnly = true,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        grid.Columns.Add(Choice(t["ColumnPressWith"], nameof(ControlRow.Options), nameof(ControlRow.Input), 260));
        var close = new Button { Content = t["Close"], Width = 100, IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 0, 12, 12) };
        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(close, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(close);
        panel.Children.Add(grid);
        var dialog = new Window
        {
            Title = Title, Owner = this, Width = 640, Height = 560, Content = panel, Background = Background,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dialog.Resources[NoteBrushKey] = Resources[NoteBrushKey];
        reset.Click += (_, _) =>
        {
            gameControls!.Remove(game.Key);
            Fill();
        };
        Fill();
        dialog.ShowDialog();

        void Fill()
        {
            rows.Clear();
            var map = gameControls!.GetValueOrDefault(game.Key) ?? [];
            foreach (var (id, names) in game.Controls)
            {
                var options = (RetroPad.IsAxis(id) ? RetroPad.Axes : RetroPad.Buttons.Concat(RetroPad.StickDirections))
                    .Select(option => new ComboItem(option, PadLabel(option, keyboard))).ToList();
                var row = new ControlRow
                {
                    Id = id,
                    Control = PadLabel(id, null) + (names.Length > 0 ? "  —  " + string.Join(", ", names) : ""),
                    Options = options,
                    Changed = value =>
                    {
                        var changes = gameControls!.TryGetValue(game.Key, out var existing) ? existing : gameControls[game.Key] = [];
                        if (value == id)
                            changes.Remove(id);
                        else
                            changes[id] = value;
                    }
                };
                row.Load(map.GetValueOrDefault(id) ?? id);
                rows.Add(row);
            }
        }
    }

    /// <summary>
    /// The keyboard for the emulators that copy RetroArch's controls (Model 2, Supermodel): one key per pad button,
    /// RetroArch's default keys unless changed here. A game's control changes move the key with the button.
    /// </summary>
    private DockPanel BuildKeyboard()
    {
        keyboardKeys = KeyboardKeys.Read(Path.Combine(directory, KeyboardKeys.FileName));
        var rows = new ObservableCollection<ControlRow>();
        var options = new[] { new ComboItem("", t["KeyNone"]) }
            .Concat(RetroPad.KeyNames.Select(key => new ComboItem(key, RetroPad.KeyLabel(key)))).ToList();

        var top = new StackPanel { Margin = new Thickness(12, 12, 12, 8) };
        top.Children.Add(Note(t["KeyboardHelp"], new Thickness(0, 0, 0, 8)));
        var reset = new Button { Content = t["KeyboardReset"], Padding = new Thickness(8, 2, 8, 2), HorizontalAlignment = HorizontalAlignment.Left };
        top.Children.Add(reset);
        var grid = new DataGrid
        {
            ItemsSource = rows,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserSortColumns = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            Margin = new Thickness(12, 0, 12, 6)
        };
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = t["ColumnPadButton"], Binding = new System.Windows.Data.Binding(nameof(ControlRow.Control)), IsReadOnly = true,
            Width = new DataGridLength(1, DataGridLengthUnitType.Star)
        });
        grid.Columns.Add(Choice(t["ColumnKey"], nameof(ControlRow.Options), nameof(ControlRow.Input), 220));
        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(grid);

        reset.Click += (_, _) =>
        {
            keyboardKeys = RetroPad.DefaultKeyboard.ToDictionary(entry => entry.Key, entry => entry.Value);
            Fill();
        };
        Fill();
        return panel;

        void Fill()
        {
            rows.Clear();
            foreach (var id in KeyboardKeys.Inputs)
            {
                var row = new ControlRow
                {
                    Id = id,
                    Control = PadLabel(id, null),
                    Options = options,
                    Changed = value =>
                    {
                        if (value.Length == 0)
                            keyboardKeys!.Remove(id);
                        else
                            keyboardKeys![id] = value;
                    }
                };
                row.Load(keyboardKeys!.GetValueOrDefault(id) ?? "");
                rows.Add(row);
            }
        }
    }

    /// <summary>A RetroPad input as the window shows it, with its key in the plugin's keyboard when given.</summary>
    private string PadLabel(string id, IReadOnlyDictionary<string, string>? keyboard)
    {
        var label = id switch
        {
            "b" => "B (↓)", "a" => "A (→)", "y" => "Y (←)", "x" => "X (↑)",
            "l" => "L", "r" => "R", "l2" => "L2", "r2" => "R2", "l3" => "L3", "r3" => "R3",
            "select" => "Select", "start" => "Start",
            "up" => t["PadDpad"] + " ↑", "down" => t["PadDpad"] + " ↓", "left" => t["PadDpad"] + " ←", "right" => t["PadDpad"] + " →",
            "l_x_minus" => t["PadLeftStick"] + " ←", "l_x_plus" => t["PadLeftStick"] + " →",
            "l_y_minus" => t["PadLeftStick"] + " ↑", "l_y_plus" => t["PadLeftStick"] + " ↓",
            "r_x_minus" => t["PadRightStick"] + " ←", "r_x_plus" => t["PadRightStick"] + " →",
            "r_y_minus" => t["PadRightStick"] + " ↑", "r_y_plus" => t["PadRightStick"] + " ↓",
            "l_x" => t["PadLeftStick"] + " ↔", "l_y" => t["PadLeftStick"] + " ↕",
            "r_x" => t["PadRightStick"] + " ↔", "r_y" => t["PadRightStick"] + " ↕",
            "l2_axis" => "L2 " + t["PadAnalog"], "r2_axis" => "R2 " + t["PadAnalog"],
            _ => id
        };
        return keyboard is not null && keyboard.TryGetValue(id, out var key) ? $"{label}   [{RetroPad.KeyLabel(key)}]" : label;
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static DataGridTemplateColumn Choice(string header, string items, string value, double width)
    {
        var combo = new FrameworkElementFactory(typeof(ComboBox));
        combo.SetBinding(ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(items));
        combo.SetValue(ItemsControl.DisplayMemberPathProperty, nameof(ComboItem.Label));
        combo.SetValue(System.Windows.Controls.Primitives.Selector.SelectedValuePathProperty, nameof(ComboItem.Value));
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty, new System.Windows.Data.Binding(value)
        {
            Mode = System.Windows.Data.BindingMode.TwoWay,
            UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
        });
        return new DataGridTemplateColumn { Header = header, CellTemplate = new DataTemplate { VisualTree = combo }, Width = width };
    }

    private sealed record ComboItem(string Value, string Label, bool Hidden = false);

    /// <summary>The table value of an option a game cannot change; saved as no choice.</summary>
    private const string FixedValue = "fixed";

    private sealed class ControlRow
    {
        private string input = "";

        public string Id { get; init; } = "";
        public string Control { get; init; } = "";
        public List<ComboItem> Options { get; init; } = [];
        public Action<string>? Changed { get; init; }

        public string Input
        {
            get => input;
            set
            {
                if (value is null || value == input)
                    return;
                input = value;
                Changed?.Invoke(value);
            }
        }

        public void Load(string value) => input = value;
    }

    private sealed class SpeedRow
    {
        public string Game { get; set; } = "";
        public float Speed { get; init; }
        public int Percent { get; set; }

        public float Value => Percent == GyroAim.ToPercent(Speed) ? Speed : GyroAim.FromPercent(Percent);
    }
}

/// <summary>Adds the plugin window, named in LaunchBox's language, to the Tools menu.</summary>
public sealed class SettingsMenuPlugin : ISystemMenuItemPlugin
{
    public string Caption => (Path.GetDirectoryName(typeof(SettingsMenuPlugin).Assembly.Location) is { Length: > 0 } dir
        ? Texts.ForPluginDirectory(dir)["Title"] : "Unified Emulator Setup") + "…";

    // A gamepad, embedded in the plugin; LaunchBox shows the caption alone when there is no icon.
    private static readonly Lazy<System.Drawing.Image?> Icon = new(() =>
    {
        try
        {
            using var stream = typeof(SettingsMenuPlugin).Assembly.GetManifestResourceStream("UnifiedEmulatorSetup.menu-icon.png");
            return stream is null ? null : new System.Drawing.Bitmap(System.Drawing.Image.FromStream(stream));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    });

    public System.Drawing.Image IconImage => Icon.Value!;

    public bool ShowInLaunchBox => true;

    public bool ShowInBigBox => false;

    public bool AllowInBigBoxWhenLocked => false;

    public void OnSelected()
    {
        var directory = Path.GetDirectoryName(typeof(SettingsMenuPlugin).Assembly.Location);
        if (string.IsNullOrEmpty(directory))
            return;
        try
        {
            new SettingsWindow(directory) { Owner = Application.Current?.MainWindow }.ShowDialog();
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            MessageBox.Show(Texts.ForPluginDirectory(directory).Format("OpenFailed", ex.Message),
                "Unified Emulator Setup", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
