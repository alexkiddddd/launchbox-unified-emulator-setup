using UnifiedEmulatorSetup.Core;

const string guid = "03000000aabb0000ccdd000000000000";
const string emulatorId = "test-emulator";
var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures");
var directory = Directory.CreateTempSubdirectory("unified-emulator-setup-");
var cases = new (string Name, Action Run)[]
{
    ("Plugin updates: the latest release, checked, kept waiting and swapped in whole, never the player's files", () =>
    {
        const string repo = "https://github.com/alexkiddddd/launchbox-unified-emulator-setup/releases/";
        True(PluginUpdate.Compare("1.2.0", "1.1.0+abc") > 0 && PluginUpdate.Compare("1.2.0", "1.1.0 (3be9ba3)") > 0
            && PluginUpdate.Compare("1.2.0", "1.2.0 (3be9ba3)") == 0 && PluginUpdate.Compare("1.2.0", "1.2.0-dev (abc)") > 0
            && PluginUpdate.Compare("1.1.0", "1.2.0-dev+abc") < 0 && PluginUpdate.Compare("1.2.0", "1.2.0+a-b") == 0
            && PluginUpdate.Compare("1.10.0", "1.9.0") > 0 && PluginUpdate.Compare("?", "1.0.0") == 0);
        byte[] Zip(params string[] names)
        {
            using var stream = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
                foreach (var name in names)
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open()))
                        writer.Write("new");
            return stream.ToArray();
        }
        string Json(byte[] zip, string url, string? sha = null) => $$"""
            {"tag_name":"v1.2.0","html_url":"{{repo}}tag/v1.2.0","body":"## Notes\n- **One**","assets":[{"name":"notes.txt"},
            {"name":"UnifiedEmulatorSetup-v1.2.0.zip","size":{{zip.Length}},"digest":"sha256:{{sha ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(zip))}}","browser_download_url":"{{url}}"}]}
            """;
        const string f = "UnifiedEmulatorSetup/";
        string[] whole = [f + "UnifiedEmulatorSetup.LaunchBox.dll", f + "UnifiedEmulatorSetup.Core.dll", f + "UnifiedEmulatorSetup.PadHelper.exe",
            f + "art/snes.svg", f + "LICENSE.txt", f + "unified-emulator-setup.json", f + "system-controls.json", f + "UnifiedEmulatorSetup.x/../../out.dll", f + "../evil.txt", "other.dll"];
        var good = Zip(whole);
        var url = repo + "download/v1.2.0/UnifiedEmulatorSetup-v1.2.0.zip";
        True(PluginUpdate.Parse(Json(good, "https://example.com/x.zip")) is null);
        var release = PluginUpdate.Parse(Json(good, url))!;
        True(release.Version == "1.2.0" && release.Size == good.Length && PluginUpdate.PlainNotes(release.Notes) == "Notes" + Environment.NewLine + "• One");

        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "update", "Plugins", "UnifiedEmulatorSetup")).FullName;
        string At(string name) => Path.Combine(plugin, name);
        foreach (var name in new[] { "UnifiedEmulatorSetup.LaunchBox.dll", "UnifiedEmulatorSetup.Core.dll", "UnifiedEmulatorSetup.PadHelper.exe", "unified-emulator-setup.json" })
            File.WriteAllText(At(name), "old");
        using var http = new HttpClient(new Answers(good));
        // A file that is not the one GitHub describes never waits.
        Throws<InvalidDataException>(() => PluginUpdate.DownloadAsync(http, release with { Sha256 = "00" }, plugin).GetAwaiter().GetResult());
        True(PluginUpdate.Pending(plugin) is null && PluginUpdate.Install(plugin) is null);
        PluginUpdate.DownloadAsync(http, release, plugin).GetAwaiter().GetResult();
        True(PluginUpdate.Pending(plugin) == "1.2.0" && File.ReadAllText(At("UnifiedEmulatorSetup.Core.dll")) == "old");
        PluginUpdate.Cancel(plugin);
        True(PluginUpdate.Pending(plugin) is null && !File.Exists(At(PluginUpdate.ZipName)));

        // A file in use: everything goes back, and the update still waits.
        PluginUpdate.DownloadAsync(http, release, plugin).GetAwaiter().GetResult();
        using (File.Open(At("UnifiedEmulatorSetup.PadHelper.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Throws<IOException>(() => PluginUpdate.Install(plugin));
        True(File.ReadAllText(At("UnifiedEmulatorSetup.LaunchBox.dll")) == "old" && File.ReadAllText(At("UnifiedEmulatorSetup.PadHelper.exe")) == "old"
            && !Directory.GetFiles(plugin, "*" + PluginUpdate.OldSuffix).Any() && PluginUpdate.Pending(plugin) == "1.2.0");
        True(PluginUpdate.Install(plugin) == "1.2.0" && PluginUpdate.Pending(plugin) is null);
        True(new[] { "UnifiedEmulatorSetup.LaunchBox.dll", "UnifiedEmulatorSetup.Core.dll", "UnifiedEmulatorSetup.PadHelper.exe", "LICENSE.txt" }.All(name => File.ReadAllText(At(name)) == "new")
            && File.Exists(At(Path.Combine("art", "snes.svg"))));
        True(File.ReadAllText(At("unified-emulator-setup.json")) == "old" && !File.Exists(At("system-controls.json")) && !File.Exists(At("other.dll"))
            && !File.Exists(Path.Combine(plugin, "..", "evil.txt")) && !File.Exists(Path.Combine(plugin, "..", "out.dll"))
            && !Directory.GetFiles(plugin, "*" + PluginUpdate.OldSuffix).Any() && !File.Exists(At(PluginUpdate.ZipName)));

        // A zip that is not the whole plugin changes nothing.
        var part = Zip(f + "UnifiedEmulatorSetup.Core.dll");
        using var partial = new HttpClient(new Answers(part));
        PluginUpdate.DownloadAsync(partial, PluginUpdate.Parse(Json(part, url))!, plugin).GetAwaiter().GetResult();
        Throws<InvalidDataException>(() => PluginUpdate.Install(plugin));
        True(Texts.Supported.All(language => Texts.For(language)["UpdateReady"].Contains("{0}")));
    }),
    ("RetroArch on a new install: any RetroArch, --appendconfig added once, the overlay emptied while off", () =>
    {
        const string overlay = @"D:\LB\Plugins\UnifiedEmulatorSetup\unified-emulator-setup.input.cfg";
        True(RetroArchCommandLine.WithOverlay("-L \"cores\\fbneo_libretro.dll\" -f", overlay)
            == $"-L \"cores\\fbneo_libretro.dll\" -f --appendconfig \"{overlay}\"");
        True(RetroArchCommandLine.WithOverlay(null, overlay) == $"--appendconfig \"{overlay}\"");
        var done = RetroArchCommandLine.WithOverlay("-L x.dll", overlay);
        True(RetroArchCommandLine.HasOverlay(done, overlay) && RetroArchCommandLine.WithOverlay(done, overlay) == done);
        // The overlay from another LaunchBox folder is replaced; another appended file stays.
        True(RetroArchCommandLine.WithOverlay(@"-L x.dll --appendconfig ""C:\Old\Plugins\UnifiedEmulatorSetup\unified-emulator-setup.input.cfg"" -f", overlay)
            == $"-L x.dll --appendconfig \"{overlay}\" -f");
        True(RetroArchCommandLine.WithOverlay(@"-L x.dll --appendconfig C:\mine.cfg", overlay)
            == $"-L x.dll --appendconfig \"C:\\mine.cfg|{overlay}\"");
        True(!RetroArchCommandLine.HasOverlay("-L x.dll", overlay));

        // Settings that name no emulator (a new install with only "Enabled") work for any RetroArch.
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "retroarch-anywhere")).FullName;
        var json = Path.Combine(plugin, PluginSettings.FileName);
        var output = Path.Combine(plugin, LaunchPreparation.OverlayName);
        File.WriteAllText(json, """{"Enabled":true,"RetroBatHotkeys":true}""");
        True(LaunchPreparation.TryPrepare(plugin, "any-id", "retroarch.exe", readSlots: () => [1]));
        var lines = File.ReadAllLines(output);
        True(lines.Contains("input_player1_joypad_index = \"1\"") && lines.Contains("input_exit_emulator_btn = \"nul\""));
        // Naming another RetroArch, or off: RetroArch's own configuration, not the last game's pad.
        File.WriteAllText(json, """{"Enabled":true,"EmulatorId":"other"}""");
        True(!LaunchPreparation.TryPrepare(plugin, "any-id", "retroarch.exe", readSlots: () => [1]));
        True(!File.ReadAllText(output).Contains("input_player1"));
        File.WriteAllText(json, """{"Enabled":false}""");
        True(!LaunchPreparation.TryPrepare(plugin, "any-id", "retroarch.exe", readSlots: () => [1]));
        True(!File.ReadAllText(output).Contains("input_player1"));
        // Big Box navigation follows any RetroArch too.
        File.WriteAllText(json, """{"Enabled":true,"RetroArchSdlFallback":true}""");
        True(BigBoxNavigation.ReadEmulatorId(plugin) == "");
    }),
    ("Restore originals: every .original goes back over its file, and the emulator is paused until turned on", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "restore-plugin")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "restore-eden", "user", "config")).FullName;
        var config = Path.Combine(emulator, "qt-config.ini");
        File.WriteAllText(config, "plugin's");
        File.WriteAllText(config + ".original", "player's");
        File.WriteAllText(Path.Combine(emulator, "made-by-plugin.ini"), "new");
        var found = EmulatorRestore.Find([Path.Combine(directory.FullName, "restore-eden"), Path.Combine(directory.FullName, "missing")]);
        True(found.Count == 1 && found[0].Target == config);
        True(EmulatorRestore.Restore(found).SequenceEqual([config]));
        True(File.ReadAllText(config) == "player's" && !File.Exists(config + ".original") && File.Exists(Path.Combine(emulator, "made-by-plugin.ini")));
        True(EmulatorRestore.Find([Path.Combine(directory.FullName, "restore-eden")]).Count == 0);
        // Paused: kept in the plugin folder, one emulator at a time.
        True(!EmulatorRestore.IsPaused(plugin, GameControls.Eden));
        EmulatorRestore.SetPaused(plugin, GameControls.Eden, true);
        EmulatorRestore.SetPaused(plugin, GameControls.RetroArch, true);
        True(EmulatorRestore.IsPaused(plugin, GameControls.Eden) && EmulatorRestore.IsPaused(plugin, GameControls.RetroArch));
        EmulatorRestore.SetPaused(plugin, GameControls.Eden, false);
        True(!EmulatorRestore.IsPaused(plugin, GameControls.Eden) && EmulatorRestore.IsPaused(plugin, GameControls.RetroArch));
        True(EmulatorRestore.KindOf(@"C:\x\RetroArch.exe") == GameControls.RetroArch && EmulatorRestore.KindOf(@"C:\x\eden.exe") == GameControls.Eden
            && EmulatorRestore.KindOf(@"C:\x\other.exe") is null);
        // A paused RetroArch: nothing set up, and the last game's pad emptied from the overlay.
        File.WriteAllText(Path.Combine(plugin, LaunchPreparation.OverlayName), "input_player1_joypad_index = \"0\"\n");
        True(LaunchPreparation.Paused(plugin, @"C:\x\retroarch.exe") && !LaunchPreparation.Paused(plugin, @"C:\x\eden.exe"));
        True(!File.ReadAllText(Path.Combine(plugin, LaunchPreparation.OverlayName)).Contains("joypad_index"));
        File.WriteAllText(Path.Combine(plugin, EmulatorRestore.FileName), "not json");
        True(EmulatorRestore.Paused(plugin).Count == 0);
    }),
    ("Plugin version: the version and the commit it was built from", () =>
    {
        True(PluginVersion.Describe("1.2.0-dev+9bc5e96aabbccdd") == "1.2.0-dev (9bc5e96)");
        True(PluginVersion.Describe("1.2.0") == "1.2.0" && PluginVersion.Describe(null) == "?");
        True(char.IsDigit(PluginVersion.Current[0]));
        True(Texts.Supported.All(language => Texts.For(language)["PluginVersion"] != "PluginVersion"));
    }),
    ("Buttons tab callouts: two columns beside the pad, lines that do not cross or go over other buttons", () =>
    {
        True(CalloutPlacement.SideOf(250, 600) == CalloutSide.Left && CalloutPlacement.SideOf(350, 600) == CalloutSide.Right);
        // A diamond of face buttons, a stick and Start, as on most pads.
        CalloutButton[] pad = [new(450, 100, 16, 16), new(415, 135, 16, 16), new(485, 135, 16, 16), new(450, 170, 16, 16),
            new(390, 230, 34, 34), new(340, 135, 9, 9), new(470, 30, 40, 12)];
        CalloutButton[] elsewhere = [new(150, 135, 34, 34)];
        var links = CalloutPlacement.Column(pad, elsewhere, 646, 34, 10, 0, 400);
        for (var i = 0; i < pad.Length; i++)
        {
            True(links[i].Line[0] == (646, links[i].Start + 17));
            var (x, y) = links[i].Line[^1];
            True(Math.Abs(Math.Pow((x - pad[i].X) / pad[i].RadiusX, 2) + Math.Pow((y - pad[i].Y) / pad[i].RadiusY, 2) - 1) < 0.01); // ends on its edge
            True(!pad.Where((_, j) => j != i).Concat(elsewhere).Any(other => CalloutPlacement.Touches(links[i].Line, other)));
            for (var j = 0; j < i; j++)
                True(!CalloutPlacement.Cross(links[i].Line, links[j].Line) && Math.Abs(links[i].Start - links[j].Start) >= 44 - 0.001);
        }
        // Two rows of three (a fighting panel): the inner buttons' lines go through the gaps.
        CalloutButton[] panel = [new(287, 95, 37, 13), new(377, 95, 37, 13), new(275, 175, 25, 25), new(350, 158, 25, 25),
            new(425, 158, 25, 25), new(275, 248, 25, 25), new(350, 231, 25, 25), new(425, 231, 25, 25)];
        var lines = CalloutPlacement.Column(panel, [new(120, 200, 56, 56)], 646, 36, 10, 0, 335).Select(link => link.Line).ToList();
        for (var i = 0; i < panel.Length; i++)
            True(!panel.Where((_, j) => j != i).Any(other => CalloutPlacement.Touches(lines[i], other))
                && !lines.Take(i).Any(other => CalloutPlacement.Cross(lines[i], other)));
        True(CalloutPlacement.Column([], elsewhere, 646, 34, 10, 0, 400).Count == 0);
        // Boxes keep their order, never overlap and stay in range while they fit.
        var spread = CalloutPlacement.Spread([50, 55, 60], [30, 30, 30], 10, 0, 200);
        True(spread.Length == 3 && spread[0] >= 0 && spread[1] >= spread[0] + 40 && spread[2] >= spread[1] + 40);
        var pushedUp = CalloutPlacement.Spread([190, 195], [30, 30], 10, 0, 200);
        True(pushedUp[1] + 30 <= 200 && pushedUp[0] + 40 <= pushedUp[1]);
        True(CalloutPlacement.Spread([100], [30], 10, 0, 200) is [85]);
        var crowded = CalloutPlacement.Spread([10, 10, 10, 10], [80, 80, 80, 80], 10, 0, 200);
        True(crowded[0] == 0 && crowded[3] == 270); // too many to fit: they run past the end, still apart
        True(Texts.Supported.All(language => Texts.For(language) is var texts
            && new[] { "ButtonsSystems", "ButtonsNotUsed", "ButtonsPress", "ButtonsPressNone", "ButtonsNoPad", "ButtonsFixed", "ButtonsSaved", "ButtonsReset" }.All(key => texts[key] != key)));
    }),
    ("System button changes: pressing a pad button for a console button swaps the two, per system", () =>
    {
        var ps = ButtonLayouts.Consoles.First(layout => layout.Name == "PlayStation");
        True(SystemControls.Key(ps) == "playstation" && ButtonLayouts.Arcade.All(panel => SystemControls.Key(panel) == "arcade"));
        // Cross is pressed by A (bottom); pressing RB for it swaps: Cross on RB, R1 on A.
        var changed = SystemControls.Assign(new Dictionary<string, string>(), "a", "rb");
        True(changed.Count == 2 && changed["b"] == "r" && changed["r"] == "b");
        True(SystemControls.Actual(changed, "a") == "rb" && SystemControls.Actual(changed, "rb") == "a");
        // Pressing A again for Cross puts both back.
        True(SystemControls.Assign(changed, "a", "a").Count == 0 && SystemControls.Assign(changed, "a", "rb").Count == 2);
        True(SystemControls.Assign(changed, "rb", "rb").Count == 0);
        // Sticks, the d-pad and analogue pedals stay; L3/R3 as buttons can move.
        True(SystemControls.CanChange(ps, "cro", "a") && SystemControls.CanChange(ps, "l3", "ls"));
        True(!SystemControls.CanChange(ps, "dpad", "dpad"));
        var n64 = ButtonLayouts.Consoles.First(layout => layout.Name == "Nintendo 64");
        True(!SystemControls.CanChange(n64, "stick", "ls") && !SystemControls.CanChange(n64, "cu", "rs"));
        True(!SystemControls.CanChange(ButtonLayouts.Arcade.First(layout => layout.Art == "arcade-drive"), "gas", "rt"));
        // Which system a launch belongs to.
        True(SystemControls.SystemFor("Super Nintendo Entertainment System", "retroarch.exe") == "snes");
        True(SystemControls.SystemFor("Nintendo Entertainment System", "retroarch.exe") == "nes");
        True(SystemControls.SystemFor("Sega Genesis", "retroarch.exe") == "mega drive");
        True(SystemControls.SystemFor("Sony Playstation 2", "pcsx2-qt.exe") == "playstation 2");
        True(SystemControls.SystemFor("Sony Playstation", "retroarch.exe") == "playstation");
        True(SystemControls.SystemFor("Nintendo Wii U", "cemu.exe") is null);
        True(SystemControls.SystemFor("Sega Model 2", "emulator_multicpu.exe") == "arcade");
        True(SystemControls.SystemFor("Arcade", "retroarch.exe") == "arcade");
        // Saved per system; unknown or non-button entries are dropped; a game's own changes win.
        var file = Path.Combine(directory.FullName, SystemControls.FileName);
        SystemControls.WriteAll(file, new Dictionary<string, Dictionary<string, string>> { ["playstation"] = changed, ["snes"] = new() { ["b"] = "l_x" } });
        True(SystemControls.Read(file, "playstation")["b"] == "r" && SystemControls.Read(file, "snes").Count == 0);
        var merged = SystemControls.Merge(SystemControls.Read(file, "playstation"), new Dictionary<string, string> { ["r"] = "l" });
        True(merged["b"] == "r" && merged["r"] == "l");
        // RetroArch: RetroPad B takes the binds R had, and R takes B's.
        const string overlay = "input_player1_b_btn = \"0\"\ninput_player1_b_axis = \"nul\"\ninput_player1_r_btn = \"5\"\ninput_player1_r_axis = \"nul\"\ninput_hold_fast_forward_btn = \"5\"\n";
        var swapped = RetroArchOverlay.ApplyRemap(overlay, changed);
        True(swapped.Contains("input_player1_b_btn = \"5\"") && swapped.Contains("input_player1_r_btn = \"0\"")
            && swapped.Contains("input_hold_fast_forward_btn = \"5\""));
        True(RetroArchOverlay.ApplyRemap(overlay, new Dictionary<string, string>()) == overlay);
        // The pad's own names: a Switch-mode pad's bottom button is B, a PlayStation pad's is the cross.
        True(PadNames.Of("nintendo", "a") == "B" && PadNames.Of("nintendo", "b") == "A" && PadNames.Of("nintendo", "lt") == "ZL");
        True(PadNames.Of("playstation", "a") == "✕" && PadNames.Of("xbox", "a") == "A" && PadNames.Of(null, "view") == "View");
        True(PadNames.FromHelper("button rb") == "rb" && PadNames.FromHelper("button none") is null && PadNames.FromHelper("kind nintendo") is null);
    }),
    ("Plugin shortcuts per emulator, from the tables written into each emulator", () =>
    {
        var art = new HashSet<string> { "a", "b", "x", "y", "lb", "rb", "lt", "rt", "ls", "rs", "dpad", "view", "menu" };
        foreach (var emulator in EmulatorOptions.Emulators)
        {
            var shortcuts = PadShortcuts.For(emulator.Kind);
            // Select + Start closes every emulator; every button is on the picture; every text in every language.
            True(shortcuts[0].Buttons.SequenceEqual(["select", "start"]) && shortcuts[0].Text == "ShortcutExit");
            True(shortcuts.All(shortcut => shortcut.Buttons.All(button => art.Contains(PadShortcuts.ArtId(button)))));
            True(shortcuts.All(shortcut => Texts.Supported.All(language => Texts.For(language)[shortcut.Text] != shortcut.Text)));
        }
        var supermodel = PadShortcuts.For(GameControls.Supermodel);
        True(supermodel.Any(shortcut => shortcut.Buttons.SequenceEqual(["select", "a"]) && shortcut.Text == "ShortcutPause" && shortcut.NeedsSelectShortcuts));
        True(supermodel.Any(shortcut => shortcut.Buttons.SequenceEqual(["start"]) && shortcut.Text == "ShortcutTest")
            && supermodel.Any(shortcut => shortcut.Buttons.SequenceEqual(["b"]) && shortcut.Text == "ShortcutService"));
        // RetroArch's RetroPad B is the bottom button: Select + A (Xbox) opens its menu.
        True(PadShortcuts.For(GameControls.RetroArch).Any(shortcut => shortcut.Buttons.SequenceEqual(["select", "a"]) && shortcut.Text == "ShortcutMenu"));
        True(PadShortcuts.For(GameControls.Pcsx2).Count(shortcut => shortcut.NeedsSelectShortcuts) == 9);
        True(PadShortcuts.For(GameControls.Eden).Count == 1 && PadShortcuts.For(GameControls.Ryujinx).Count == 1);
        foreach (var key in new[] { "ShortcutsMode", "ShortcutsEmulator", "ShortcutsHint", "ShortcutsSelectOff", "ShortcutsSelectOn",
                     "RestoreTitle", "RestoreHelp", "RestoreButton", "RestoreConfirm", "RestoreNone", "RestoreRunning", "RestoreDone",
                     "RestoreFailed", "PausedNote", "ResumeButton" })
            True(Texts.Supported.All(language => Texts.For(language)[key] != key));
    }),
    ("Eden anywhere: player 1 on the pad by position (HIDAPI order or SDL's mapping), the keyboard without one", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "eden-plugin")).FullName;
        File.WriteAllText(Path.Combine(plugin, "SDL3.dll"), "");
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "eden-anywhere")).FullName;
        var exe = Path.Combine(emulator, "eden.exe");
        File.WriteAllText(exe, "");
        True(GameControls.EmulatorFor(exe) == GameControls.Eden);
        // Portable "user" folder, but no settings file yet: nothing happens.
        var config = Directory.CreateDirectory(Path.Combine(emulator, "user", "config")).FullName;
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => []));
        var ini = Path.Combine(config, "qt-config.ini");
        const string original = "[Controls]\r\nenable_raw_input\\default=true\r\nenable_raw_input=false\r\nplayer_0_type\\default=true\r\nplayer_0_type=0\r\nplayer_0_button_a\\default=false\r\nplayer_0_button_a=\"engine:keyboard,code:67,toggle:0\"\r\nplayer_1_button_a\\default=false\r\nplayer_1_button_a=\"engine:keyboard,code:67,toggle:0\"\r\n\r\n[Renderer]\r\nresolution_setup\\default=true\r\nresolution_setup=3\r\n";
        File.WriteAllText(ini, original);
        // A Bluetooth Switch-mode pad as SDL3 lists it: Eden names it by its SDL2 GUID (USB bus, CRC zeroed), as Eden wrote it.
        const string pro = "0500b7e67e0500000920000000006803\t0\tNintendo Switch Pro Controller\t0500b7e67e0500000920000000006803,*,a:b0,b:b1,back:b4,dpdown:h0.4,dpleft:h0.8,dpright:h0.2,dpup:h0.1";
        True(EdenInput.EdenGuid("0500b7e67e0500000920000000006803") == "030000007e0500000920000000006803");
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => [pro]));
        var lines = File.ReadAllLines(ini);
        const string device = "engine:sdl,port:0,guid:030000007e0500000920000000006803";
        True(lines.Contains($"player_0_button_a=\"{device},button:1\"") && lines.Contains($"player_0_button_b=\"{device},button:0\""));
        True(lines.Contains($"player_0_button_x=\"{device},button:3\"") && lines.Contains($"player_0_button_y=\"{device},button:2\""));
        True(lines.Contains($"player_0_button_dup=\"{device},button:11\"") && lines.Contains($"player_0_button_plus=\"{device},button:6\""));
        True(lines.Contains($"player_0_button_zr=\"{device},axis:5,threshold:0.500000,invert:+\""));
        True(lines.Contains($"player_0_lstick=\"{device},axis_x:0,axis_y:1,invert_x:+,invert_y:+,deadzone:0.150000\""));
        True(lines.Contains("player_0_motionleft=\"engine:sdl,motion:0,port:0,guid:030000007e0500000920000000006803\""));
        True(lines.Contains("player_0_type\\default=false") && lines.Contains("player_0_button_a\\default=false") && lines.Contains("player_0_connected=true"));
        True(lines.Count(line => line.StartsWith("player_0_button_a=")) == 1 && lines.Count(line => line.StartsWith("player_0_button_a\\default")) == 1);
        True(lines.Contains("player_1_button_a=\"engine:keyboard,code:67,toggle:0\"") && lines.Contains("enable_raw_input=false") && lines.Contains("resolution_setup=3"));
        True(File.ReadAllText(ini + ".original") == original);
        var once = File.ReadAllText(ini);
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => [pro]) && File.ReadAllText(ini) == once);
        // Newer Eden builds use SDL3, which keeps the Bluetooth bus in the GUID and numbers this pad as SDL's mapping does.
        True(!EdenInput.UsesSdl3(exe));
        File.WriteAllText(exe, new string('x', (1 << 20) - 10) + "SDL_JOYSTICK_ENHANCED_REPORTS" + "yy");
        True(EdenInput.UsesSdl3(exe) && !EdenInput.UsesSdl3(exe + ".missing"));
        const string pro3 = "0500b7e67e0500000920000000006803\t0\tNintendo Switch Pro Controller\t0500b7e67e0500000920000000006803,*,a:b0,b:b1,back:b4,dpdown:h0.4,dpleft:h0.8,dpright:h0.2,dpup:h0.1,guide:b5,leftshoulder:b9,leftstick:b7,lefttrigger:a4,leftx:a0,lefty:a1,rightshoulder:b10,rightstick:b8,righttrigger:a5,rightx:a2,righty:a3,start:b6,x:b2,y:b3,misc1:b11,crc:e6b7,";
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => [pro3]));
        var lines3 = File.ReadAllLines(ini);
        const string device3 = "engine:sdl,port:0,guid:050000007e0500000920000000006803";
        True(lines3.Contains($"player_0_button_a=\"{device3},button:1\"") && lines3.Contains($"player_0_button_y=\"{device3},button:2\"")
            && lines3.Contains($"player_0_button_r=\"{device3},button:10\"") && lines3.Contains($"player_0_button_plus=\"{device3},button:6\""));
        True(lines3.Contains($"player_0_button_dup=\"{device3},hat:0,direction:up\"") && lines3.Contains($"player_0_button_dleft=\"{device3},hat:0,direction:left\""));
        True(lines3.Contains($"player_0_button_zl=\"{device3},axis:4,threshold:0.500000,invert:+\""));
        True(lines3.Contains($"player_0_rstick=\"{device3},axis_x:2,axis_y:3,invert_x:+,invert_y:+,deadzone:0.150000\""));
        True(lines3.Contains("player_0_motionleft=\"engine:sdl,motion:0,port:0,guid:050000007e0500000920000000006803\""));
        // The same pad by cable and by Bluetooth: two GUIDs in SDL3 (port 0 each), one in SDL2 (ports 0 and 1).
        True(EdenInput.Choose([pro.Replace("0500b7e6", "0300b7e6"), pro3.Replace("\t0\t", "\t1\t")], 1, sdl3: true) is { Port: 0 }
            && EdenInput.Choose([pro.Replace("0500b7e6", "0300b7e6"), pro3.Replace("\t0\t", "\t1\t")], 1) is { Port: 1 });
        File.WriteAllText(exe, "");
        // Any other pad takes SDL's mapping: buttons, the d-pad on a hat, triggers on axes, sticks on the mapped axes.
        const string xbox = "03000000de2800000512000000007800\t1\tXbox pad\t03000000de2800000512000000007800,Xbox,a:b0,b:b1,x:b2,y:b3,back:b6,start:b7,leftshoulder:b4,rightshoulder:b5,leftstick:b8,rightstick:b9,dpup:h0.1,dpdown:h0.4,dpleft:h0.8,dpright:h0.2,lefttrigger:a2,righttrigger:a5,leftx:a0,lefty:a1,rightx:a3,righty:a4";
        var xpad = EdenInput.Choose([pro, xbox], 1);
        True(xpad is { Hidapi: false, Port: 0 } && xpad.Value.Guid == "03000000de2800000512000000007800");
        var xlines = EdenInput.Render("[Controls]\n", xpad).Split('\n');
        const string xdev = "engine:sdl,port:0,guid:03000000de2800000512000000007800";
        True(xlines.Contains($"player_0_button_a=\"{xdev},button:1\"") && xlines.Contains($"player_0_button_plus=\"{xdev},button:7\""));
        True(xlines.Contains($"player_0_button_dleft=\"{xdev},hat:0,direction:left\"") && xlines.Contains($"player_0_button_zl=\"{xdev},axis:2,threshold:0.500000,invert:+\""));
        True(xlines.Contains($"player_0_rstick=\"{xdev},axis_x:3,axis_y:4,invert_x:+,invert_y:+,deadzone:0.150000\""));
        // Two identical pads: the second is port 1. A game's change follows.
        True(EdenInput.Choose([pro, pro], null) is { Port: 0 } && EdenInput.Choose([pro, pro.Replace("\t0\t", "\t1\t")], 1) is { Port: 1 });
        var swap = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["a"] = "b" });
        True(EdenInput.Render("[Controls]\n", EdenInput.Choose([pro], null), swap).Split('\n').Contains($"player_0_button_a=\"{device},button:0\""));
        // No pad: the plugin's keyboard, Qt key codes; sticks from keys with nested binds escaped.
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => []));
        var keys = File.ReadAllLines(ini);
        True(keys.Contains("player_0_button_b=\"engine:keyboard,code:90,toggle:0\"") && keys.Contains("player_0_button_dup=\"engine:keyboard,code:16777235,toggle:0\""));
        True(keys.Any(line => line.StartsWith("player_0_lstick=\"engine:analog_from_button,up:engine$0keyboard$1code$016777235$1toggle$00,")));
        True(EdenInput.QtKey("f1") == 0x01000030 && EdenInput.QtKey("enter") == 0x01000004 && EdenInput.QtKey("num5") == '5');
        // Display: resolution for the screen (2x on 4K) and stopping without asking.
        var shown = EdenInput.Display(original, 2160, fullscreen: true, sharp: true, quietExit: true).Replace("\r\n", "\n").Split('\n');
        True(shown.Contains("resolution_setup=6") && shown.Contains("resolution_setup\\default=false") && shown.Contains("[UI]") && shown.Contains("confirmStop=2"));
        // Eden's full screen (from -f) borderless, at the desktop's resolution; its start-in-full-screen setting untouched.
        True(shown.Contains("fullscreen_mode=0") && shown.Contains("fullscreen_mode\\default=false") && !shown.Contains("fullscreen=true"));
        var windowed = EdenInput.Display(original, 2160, fullscreen: false, sharp: false, quietExit: false);
        True(windowed.Contains("resolution_setup=3") && !windowed.Contains("fullscreen_mode\\default=false"));
        // Always starts docked (a docked Switch's higher resolution), even after Home + X or F10 switched it to handheld.
        var handheld = EdenInput.SetKeys(original, "System", [("use_docked_mode", "0")]);
        var docked = EdenInput.Display(handheld, 1080, fullscreen: true, sharp: true, quietExit: true).Replace("\r\n", "\n").Split('\n');
        True(docked.Contains("[System]") && docked.Contains("use_docked_mode=1") && !docked.Contains("use_docked_mode=0"));
        // Eden's scaling filter stays the player's (F8 or its settings).
        var bilinear = EdenInput.SetKeys(original, "Renderer", [("scaling_filter", "1")]);
        True(EdenInput.Display(bilinear, 1080, true, true, true).Replace("\r\n", "\n").Split('\n').Contains("scaling_filter=1"));
        True(EmulatorOptions.Display(PluginSettings.Load(plugin), new Dictionary<string, bool>(), GameControls.Eden).Docked);
        // A game set to handheld starts handheld.
        var handheldGame = EmulatorOptions.Display(PluginSettings.Load(plugin), new Dictionary<string, bool> { ["EdenDocked"] = false }, GameControls.Eden);
        True(!handheldGame.Docked && EdenInput.Display(original, 1080, true, true, true, docked: false).Replace("\r\n", "\n").Split('\n').Contains("use_docked_mode=0"));
        File.WriteAllText(Path.Combine(plugin, "unified-emulator-setup.eden.json"), """{"Enabled":false}""");
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => [pro]));
    }),
    ("PCSX2 anywhere: player 1 by position on the pad and the plugin's keyboard, hotkeys added once", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "pcsx2-plugin")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "pcsx2-anywhere")).FullName;
        var exe = Path.Combine(emulator, "pcsx2-qt.exe");
        File.WriteAllText(exe, "");
        // Not portable and no settings file of its own: nothing happens (Documents is the player's).
        File.WriteAllText(Path.Combine(emulator, "portable.txt"), "");
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [1]));
        var inis = Directory.CreateDirectory(Path.Combine(emulator, "inis")).FullName;
        var ini = Path.Combine(inis, "PCSX2.ini");
        const string original = "[UI]\nSettingsVersion = 1\n\n[InputSources]\nSDL = true\nXInput = false\n\n[Pad1]\nType = DualShock2\nCross = SDL-0/FaceSouth\nDeadzone = 0.2\n\n[Hotkeys]\nOpenPauseMenu = Keyboard/Escape\n";
        File.WriteAllText(ini, original);
        var swap = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["b"] = "a" });
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [1, 2]));
        var lines = File.ReadAllLines(ini);
        True(lines.Contains("Cross = Keyboard/Z") && lines.Contains("Cross = XInput-1/A") && !lines.Contains("Cross = SDL-0/FaceSouth"));
        True(lines.Contains("Start = Keyboard/Return") && lines.Contains("Select = Keyboard/Shift") && lines.Contains("Select = XInput-1/Back"));
        True(lines.Contains("LUp = Keyboard/Up") && lines.Contains("LUp = XInput-1/-LeftY") && lines.Contains("R2 = XInput-1/+RightTrigger"));
        True(lines.Contains("Deadzone = 0.2") && lines.Contains("XInput = true") && lines.Contains("SDL = true") && lines.Contains("SettingsVersion = 1"));
        True(!lines.Contains("OpenPauseMenu = Keyboard/Escape") && lines.Contains("OpenPauseMenu = XInput-1/Back & XInput-1/A"));
        True(lines.Contains("ShutdownVM = Keyboard/Escape") && !lines.Any(line => line.StartsWith("ShutdownVM = XInput"))); // Back + Start held: the plugin closes it
        True(File.ReadAllText(ini + ".original") == original);
        var once = File.ReadAllText(ini);
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => []));
        var noPad = File.ReadAllLines(ini);
        True(noPad.Contains("Cross = XInput-0/A") && noPad.Count(line => line.StartsWith("OpenPauseMenu")) == 1 && noPad.Count(line => line.StartsWith("ShutdownVM")) == 1);
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [1]));
        True(File.ReadAllText(ini) == once);
        True(Pcsx2Input.Render(once, 1, swap).Split('\n').Contains("Cross = Keyboard/X"));
        True(Pcsx2Input.Key("keypad5") == "Numpad5" && Pcsx2Input.Key("num1") == "1" && Pcsx2Input.Key("f12") == "F12");
        File.WriteAllText(Path.Combine(plugin, "unified-emulator-setup.pcsx2.json"), """{"Enabled":false}""");
        File.WriteAllText(ini, original);
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [1]) && File.ReadAllText(ini) == original);
    }),
    ("Dolphin and PCSX2 open full screen, sharp for the screen and stop without asking", () =>
    {
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-display")).FullName;
        File.WriteAllText(Path.Combine(emulator, "Dolphin.exe"), "");
        File.WriteAllText(Path.Combine(emulator, "portable.txt"), "");
        var config = Directory.CreateDirectory(Path.Combine(emulator, "User", "Config")).FullName;
        File.WriteAllText(Path.Combine(config, "Dolphin.ini"), "[General]\nISOPaths = 0\n[Display]\nFullscreen = False\n");
        var changed = DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay());
        True(changed.Count == 2);
        var ini = File.ReadAllLines(Path.Combine(config, "Dolphin.ini"));
        True(ini.Contains("Fullscreen = True") && ini.Contains("[Interface]") && ini.Contains("ConfirmStop = False") && ini.Contains("ISOPaths = 0"));
        var gfx = File.ReadAllLines(Path.Combine(config, "GFX.ini"));
        True(gfx.Contains("InternalResolution = 3") && gfx.Contains("[Hardware]") && gfx.Contains("VSync = True"));
        True(DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay()).Count == 0);
        True(DisplayResolution.Prepare(Path.Combine(emulator, "Dolphin.exe"), 1920, 1080).Count == 0);
        // Switched off: window, asks, no VSync; the sharp picture is left as it was.
        DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay(false, false, false, false));
        var off = File.ReadAllLines(Path.Combine(config, "Dolphin.ini")).Concat(File.ReadAllLines(Path.Combine(config, "GFX.ini"))).ToList();
        True(off.Contains("Fullscreen = False") && off.Contains("ConfirmStop = True") && off.Contains("VSync = False") && off.Contains("InternalResolution = 1"));
        True(DisplayResolution.Upscale(2160) == 6 && DisplayResolution.Upscale(1440) == 4 && DisplayResolution.Upscale(600) == 1);

        var ps2 = Directory.CreateDirectory(Path.Combine(directory.FullName, "pcsx2-display")).FullName;
        File.WriteAllText(Path.Combine(ps2, "pcsx2-qt.exe"), "");
        File.WriteAllText(Path.Combine(ps2, "portable.txt"), "");
        var inis = Directory.CreateDirectory(Path.Combine(ps2, "inis")).FullName;
        File.WriteAllText(Path.Combine(inis, "PCSX2.ini"), "[UI]\nConfirmShutdown = true\nStartFullscreen = false\n\n[EmuCore/GS]\nupscale_multiplier = 1\n");
        True(DisplayResolution.PrepareConsole(Path.Combine(ps2, "pcsx2-qt.exe"), 1440, null, new ConsoleDisplay()).Count == 1);
        var lines = File.ReadAllLines(Path.Combine(inis, "PCSX2.ini"));
        True(lines.Contains("ConfirmShutdown = false") && lines.Contains("StartFullscreen = true") && lines.Contains("upscale_multiplier = 4") && lines.Contains("VsyncEnable = true"));
        True(lines.Contains("EnableWideScreenPatches = false"));
        DisplayResolution.PrepareConsole(Path.Combine(ps2, "pcsx2-qt.exe"), 1440, null, new ConsoleDisplay(Widescreen: true));
        True(File.ReadAllLines(Path.Combine(inis, "PCSX2.ini")).Contains("EnableWideScreenPatches = true"));

        // GameCube widescreen: the code Dolphin ships for the game, found by the disc's id (ISO and RVZ).
        var sys = Directory.CreateDirectory(Path.Combine(emulator, "Sys", "GameSettings")).FullName;
        File.WriteAllText(Path.Combine(sys, "GZLE01.ini"), "[Gecko]\n$60fps\n04000000 00000000\n$16:9 Widescreen [Ralf]\n04000000 00000000\n$16:9 Widescreen\n04000000 00000000\n");
        var iso = Path.Combine(directory.FullName, "zelda.iso");
        File.WriteAllBytes(iso, System.Text.Encoding.ASCII.GetBytes("GZLE01").Concat(new byte[64]).ToArray());
        var rvz = Path.Combine(directory.FullName, "zelda.rvz");
        var rvzBytes = new byte[0x80];
        System.Text.Encoding.ASCII.GetBytes("RVZ\u0001").CopyTo(rvzBytes, 0);
        System.Text.Encoding.ASCII.GetBytes("GZLE01").CopyTo(rvzBytes, 0x58);
        File.WriteAllBytes(rvz, rvzBytes);
        True(DolphinInput.GameId(iso) == "GZLE01" && DolphinInput.GameId(rvz) == "GZLE01" && DolphinInput.GameId(Path.Combine(emulator, "Dolphin.exe")) is null);
        var gameIni = Path.Combine(emulator, "User", "GameSettings", "GZLE01.ini");
        DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay(Widescreen: false), rvz);
        True(!File.Exists(gameIni));
        DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay(Widescreen: true), rvz);
        True(File.ReadAllText(gameIni).StartsWith("[Gecko_Enabled]\n$16:9 Widescreen\n") && File.ReadAllText(gameIni).Contains("AspectRatio = 1") && File.ReadAllLines(Path.Combine(config, "Dolphin.ini")).Contains("EnableCheats = True"));
        True(DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay(Widescreen: true), iso).Count == 0);
        File.WriteAllText(gameIni, "[Gecko_Enabled]\n$Infinite Health\n$16:9 Widescreen\n");
        DisplayResolution.PrepareConsole(Path.Combine(emulator, "Dolphin.exe"), 1080, null, new ConsoleDisplay(), iso);
        True(File.ReadAllText(gameIni).StartsWith("[Gecko_Enabled]\n$Infinite Health\n") && !File.ReadAllText(gameIni).Contains("$16:9")
            && File.ReadAllText(gameIni).Contains("AspectRatio = 0"));
    }),
    ("Dolphin anywhere: GameCube pad and Wii Remote by position with the keyboard; hotkey chords added once", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-plugin")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-anywhere")).FullName;
        var exe = Path.Combine(emulator, "Dolphin.exe");
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(emulator, "portable.txt"), "");
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [0]));
        var config = Directory.CreateDirectory(Path.Combine(emulator, "User", "Config")).FullName;
        var hotkeys = Path.Combine(config, "Hotkeys.ini");
        File.WriteAllText(hotkeys, "[Hotkeys]\nDevice = DInput/0/Keyboard Mouse\nGeneral/Exit = `ESCAPE`\nGeneral/Toggle Fullscreen = @(Alt+RETURN)\n");
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [2]));
        var gc = File.ReadAllLines(Path.Combine(config, "GCPadNew.ini"));
        True(gc.Contains("[GCPad1]") && gc.Contains("Device = XInput/2/Gamepad"));
        True(gc.Contains("Buttons/A = `Button A` | `DInput/0/Keyboard Mouse:Z`"));
        True(gc.Contains("Buttons/Start = `Start` | `DInput/0/Keyboard Mouse:RETURN`"));
        True(gc.Contains("Main Stick/Up = `Left Y+` | `DInput/0/Keyboard Mouse:UP`"));
        True(gc.Contains("Triggers/R-Analog = `Trigger R` | `DInput/0/Keyboard Mouse:R`"));
        var wii = File.ReadAllLines(Path.Combine(config, "WiimoteNew.ini"));
        True(wii.Contains("[Wiimote1]") && wii.Contains("Extension = Nunchuk") && wii.Contains("Source = 1"));
        True(wii.Contains("Buttons/- = `Back` | `DInput/0/Keyboard Mouse:RSHIFT`"));
        var keys = File.ReadAllText(hotkeys);
        True(keys.Contains("General/Exit = `ESCAPE`") && !keys.Contains(":Start`")); // Back + Start held: the plugin closes Dolphin
        True(keys.Contains("General/Toggle Fullscreen = (@(Alt+RETURN)) | (`XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Thumb L`)"));
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [0]));
        // An exit chord from an earlier version of the plugin goes; the player's own Esc stays.
        File.WriteAllText(hotkeys, File.ReadAllText(hotkeys).Replace("General/Exit = `ESCAPE`", "General/Exit = (`ESCAPE`) | (`XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Start`)"));
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [0]));
        True(File.ReadAllText(hotkeys).Contains("General/Exit = `ESCAPE`") && !File.ReadAllText(hotkeys).Contains(":Start`"));
        var swap = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["b"] = "a" });
        True(DolphinInput.Render(0, false, swap)["Buttons/A"] == "`Button B` | `DInput/0/Keyboard Mouse:X`");
        // Triforce: Select and the coin key insert a coin; Test and Service on 0 and 9; the Wii Remote has none.
        var triforce = DolphinInput.Render(1, false);
        True(triforce["Triforce/Coin"] == "`Back` | `DInput/0/Keyboard Mouse:RSHIFT`" && triforce["Triforce/Test"] == "`DInput/0/Keyboard Mouse:0`"
            && triforce["Triforce/Service"] == "`DInput/0/Keyboard Mouse:9`" && !DolphinInput.Render(1, true).ContainsKey("Triforce/Coin")
            && triforce["Options/Always Connected"] == "True" && !DolphinInput.Render(1, true).ContainsKey("Options/Always Connected"));
        // Virtua Striker 2002 moves with the D-pad only: the left stick is added there, for it alone.
        var striker = DolphinInput.Render(0, false, stickMovesDpad: true);
        True(striker["D-Pad/Up"] == "`Pad N` | `DInput/0/Keyboard Mouse:UP` | `Left Y+`" && striker["D-Pad/Left"].EndsWith("| `Left X-`")
            && triforce["D-Pad/Up"] == "`Pad N` | `DInput/0/Keyboard Mouse:UP`" && striker["Main Stick/Up"] == triforce["Main Stick/Up"]
            && DolphinInput.StickMovesDpad("GEYP6E") && DolphinInput.StickMovesDpad("GEYJ6E") && !DolphinInput.StickMovesDpad("GJAP6E")
            && !DolphinInput.StickMovesDpad(null));
        // Triforce games go by the ID DolphinTool reports, not the disc header's.
        True(DolphinInput.ToolGameId("Internal Name: Virtua Striker 2002\r\nRevision: 0\r\nGame ID: GEYP6E\r\nRegion: PAL") == "GEYP6E"
            && DolphinInput.ToolGameId("error") is null);
        // A widescreen code on forces the game's picture to 16:9; off puts it back to automatic.
        var wideGame = DisplayResolution.DolphinWideGame("", ("Gecko", "$Widescreen"), true);
        True(wideGame.Contains("[Gecko_Enabled]") && wideGame.Contains("$Widescreen") && wideGame.Contains("[Video_Settings]")
            && wideGame.Contains("AspectRatio = 1") && DisplayResolution.DolphinWideGame(wideGame, ("Gecko", "$Widescreen"), false) is var narrow
            && !narrow.Contains("$Widescreen\n") && narrow.Contains("AspectRatio = 0") && !narrow.Contains("wideScreenHack"));
        // The Widescreen Hack: for games without a code (16:9 too), not over a code that is on; off writes False.
        var hacked = DisplayResolution.DolphinWideGame("", null, false, hack: true);
        True(hacked.Contains("wideScreenHack = True") && hacked.Contains("AspectRatio = 1")
            && DisplayResolution.DolphinWideGame(hacked, null, false) is var unhacked && unhacked.Contains("wideScreenHack = False") && unhacked.Contains("AspectRatio = 0")
            && DisplayResolution.DolphinWideGame("", ("Gecko", "$Widescreen"), true, hack: true) is var both && both.Contains("wideScreenHack = False") && both.Contains("$Widescreen"));
        // A Switch-mode pad (not XInput): Dolphin's SDL device by SDL3's name, the first non-XInput pad; same buttons.
        var sdlName = DolphinInput.SdlDevice(["error	x	y", "0300a	0	Xbox Series Controller", "0300b	-1	Nintendo Switch Pro Controller"]);
        True(sdlName == "SDL/0/Nintendo Switch Pro Controller" && DolphinInput.SdlDevice([]) is null
            && DolphinInput.SdlDevice(["0300a	0	Xbox Series Controller"]) == "SDL/0/Xbox Series Controller");
        var sdlPad = DolphinInput.Render(0, false, null, sdlName);
        True(sdlPad["Device"] == sdlName && sdlPad["Buttons/A"] == triforce["Buttons/A"] && sdlPad["Triggers/R-Analog"] == triforce["Triggers/R-Analog"] && sdlPad["Triggers/R-Analog"].StartsWith("`Trigger R`"));
        // Its GameCube stick has a softer centre; the C-stick, the Wii Nunchuk and XInput keep the plain axis.
        True(sdlPad["Main Stick/Up"] == "pow(`Left Y+`, 1.5) | `DInput/0/Keyboard Mouse:UP`" && sdlPad["C-Stick/Up"] == triforce["C-Stick/Up"]
            && triforce["Main Stick/Up"].StartsWith("`Left Y+`") && !DolphinInput.Render(0, true, null, sdlName)["Nunchuk/Stick/Up"].Contains("pow"));
        var sdlKeys = DolphinInput.Hotkeys(DolphinInput.Hotkeys(DolphinInput.DefaultHotkeys(), 0), 0, sdlName);
        True(sdlKeys.Contains("`SDL/0/Nintendo Switch Pro Controller:Back` & `SDL/0/Nintendo Switch Pro Controller:")
            && !sdlKeys.Contains("XInput/") && DolphinInput.Hotkeys(sdlKeys, 0, sdlName) == sdlKeys);
        // --user on the command line wins.
        var other = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-user-flag")).FullName;
        True(DolphinInput.UserDirectory(emulator, $"--user=\"{other}\" -b -e") == other);
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [0], commandLine: $"-u \"{other}\" -e")
            && File.Exists(Path.Combine(other, "Config", "GCPadNew.ini")));
        // A fresh Dolphin (no Hotkeys.ini) gets its own defaults plus the chords.
        var fresh = File.ReadAllLines(Path.Combine(other, "Config", "Hotkeys.ini"));
        True(fresh.Contains("General/Stop = ESCAPE") && fresh.Contains("Load State/Load State Slot 3 = F3"));
        True(!fresh.Any(line => line.StartsWith("General/Exit") && line.Contains("XInput")) && fresh.Any(line => line.Contains("Gamepad:Thumb L")));
        True(!File.Exists(Path.Combine(other, "Config", "Hotkeys.ini.original")));
        True(DolphinInput.Key("keypad2") == "NUMPAD2" && DolphinInput.Key("pageup") == "PRIOR" && DolphinInput.Key("shift") == "LSHIFT");
    }),
    ("Ryujinx anywhere: SDL3 pad id, pad by position with the keyboard profile, other players and settings kept", () =>
    {
        // Ryujinx's text for an Xbox One S pad on XInput (SDL3 GUID bytes 0300fa67...).
        True(RyujinxInput.GamepadId("0300fa675e040000200b000022057801") == "0-00000003-045e-0000-200b-000022057801");
        True(RyujinxInput.GamepadId("00000000000000000000000000000000") is null && RyujinxInput.GamepadId("xyz") is null);
        var pads = RyujinxInput.ReadPads(["0300fa675e040000200b000022057801\t0\tXbox One S Controller",
            "0300aaaa5e040000200b000022057801\t1\tXbox One S Controller", "error\tnothing"]);
        True(pads.Count == 2 && pads[1].Id == "1-00000003-045e-0000-200b-000022057801" && pads[1].Player == 1);
        True(RyujinxInput.Choose(pads, 1)?.Id == pads[1].Id && RyujinxInput.Choose(pads, 3)?.Id == pads[0].Id && RyujinxInput.Choose([], 0) is null);

        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "ryujinx-plugin")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "ryujinx-anywhere")).FullName;
        var exe = Path.Combine(emulator, "Ryujinx.exe");
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(emulator, "SDL3.dll"), "");
        var portable = Directory.CreateDirectory(Path.Combine(emulator, "portable")).FullName;
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [0], readSdlPads: _ => ["0300fa675e040000200b000022057801\t0\tPad"]));
        var config = Path.Combine(portable, "Config.json");
        File.WriteAllText(config, """
            {
              "version": 73,
              "game_dirs": ["C:\\Games\\Switch"],
              "start_fullscreen": false,
              "show_confirm_exit": true,
              "input_config": [
                { "backend": "WindowKeyboard", "id": "0", "player_index": "Player1" },
                { "backend": "WindowKeyboard", "id": "0", "player_index": "Player2" }
              ],
              "player_input_assignments": [
                { "player_index": "Player1", "enable_dynamic_input_swap": false, "devices": [] },
                { "player_index": "Player2", "enable_dynamic_input_swap": false, "devices": [] }
              ]
            }
            """);
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [0],
            readSdlPads: _ => ["0300fa675e040000200b000022057801\t0\tXbox One S Controller"]));
        var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(config))!;
        True((int)root["version"]! == 73 && (string)root["game_dirs"]![0]! == "C:\\Games\\Switch");
        var inputs = root["input_config"]!.AsArray();
        True(inputs.Count == 2 && (string)inputs[1]!["player_index"]! == "Player2");
        var pad = inputs[0]!;
        True((string)pad["backend"]! == "GamepadSDL3" && (string)pad["id"]! == "0-00000003-045e-0000-200b-000022057801");
        // By position: Switch A (right button) is the pad's right button, SDL's B.
        True((string)pad["right_joycon"]!["button_a"]! == "B" && (string)pad["right_joycon"]!["button_b"]! == "A");
        True((string)pad["left_joycon"]!["button_minus"]! == "Minus" && (string)pad["left_joycon_stick"]!["joystick"]! == "Left");
        True((bool)pad["rumble"]!["enable_rumble"]! && (bool)pad["enable_dynamic_gamepad_swap"]!);
        var assignment = root["player_input_assignments"]![0]!;
        True((bool)assignment["enable_dynamic_input_swap"]! && root["player_input_assignments"]!.AsArray().Count == 2);
        True((string)assignment["devices"]![0]!["profile_name"]! == RyujinxInput.ProfileName
            && (string)assignment["devices"]![1]!["id"]! == "0-00000003-045e-0000-200b-000022057801");
        var profile = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(portable, "profiles", "keyboard", "UnifiedEmulatorSetup.json")))!;
        True((string)profile["right_joycon"]!["button_a"]! == "X" && (string)profile["right_joycon"]!["button_b"]! == "Z");
        True((string)profile["right_joycon"]!["button_plus"]! == "Enter" && (string)profile["left_joycon"]!["button_minus"]! == "ShiftRight");
        True((string)profile["left_joycon_stick"]!["stick_up"]! == "Up" && (string)profile["right_joycon_stick"]!["stick_left"]! == "J");
        True(File.Exists(config + ".original"));
        // No pad: the keyboard alone on player 1.
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => []));
        var keyboard = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(config))!["input_config"]![0]!;
        True((string)keyboard["backend"]! == "WindowKeyboard" && (string)keyboard["right_joycon"]!["button_a"]! == "X");
        // A game's change follows on the pad and the keyboard.
        var swap = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["a"] = "b" });
        True((string)RyujinxInput.Gamepad("id", "n", swap)["right_joycon"]!["button_a"]! == "A");
        // Display: full screen without the console window, no exit question, scale for the screen.
        var shown = System.Text.Json.Nodes.JsonNode.Parse(RyujinxInput.Display(File.ReadAllText(config), 2160, true, true, true))!;
        True((bool)shown["start_fullscreen"]! && !(bool)shown["show_console"]! && !(bool)shown["show_confirm_exit"]! && (int)shown["res_scale"]! == 2);
        True((int)System.Text.Json.Nodes.JsonNode.Parse(RyujinxInput.Display(File.ReadAllText(config), 1200, true, true, true))!["res_scale"]! == 1);
        True(RyujinxInput.Key("num1") == "Number1" && RyujinxInput.Key("rshift") == "ShiftRight" && RyujinxInput.Key("equals") == "Plus");
        True(GameControls.EmulatorFor(exe) == GameControls.Ryujinx);
    }),
    ("Back + Start closes an emulator only when held 1.5 s, never from a press held at the start", () =>
    {
        var hold = new ExitHold();
        True(!hold.Update(true, 0) && !hold.Update(true, 5000));        // held when watching starts: ignored
        True(!hold.Update(false, 5100) && !hold.Update(true, 5200));    // let go, pressed again
        True(!hold.Update(true, 6600) && hold.Update(true, 6700));      // fires at 1.5 s, once
        True(!hold.Update(true, 9000));                                 // still held: no second exit
        True(!hold.Update(false, 9100) && !hold.Update(true, 9200) && !hold.Update(false, 9500) && !hold.Update(true, 9600)
            && !hold.Update(true, 11000));                              // a tap, then a hold timed from its own start
        var quick = new ExitHold(releaseFirst: false);
        True(!quick.Update(true, 0) && quick.Update(true, 1500));
    }),
    ("A pad without a gyro aims Model 2 light guns with the left stick: speed by tilt, nothing in the dead zone", () =>
    {
        var stick = new StickAim { Speed = GyroAim.DefaultSpeed };
        True(stick.Update(0, 0, 1) == (0, 0) && stick.Update(3000, -3000, 1) == (0, 0));      // dead zone
        var (x, y) = stick.Update(32767, 0, 1);                                                    // full right, 1 s
        True(x == (int)(GyroAim.DefaultSpeed * StickAim.PixelsPerSpeed) && y == 0);
        var (_, down) = stick.Update(0, 32767, 0.5f);                                              // SDL's Y grows downwards
        True(down == (int)(GyroAim.DefaultSpeed * StickAim.PixelsPerSpeed * 0.5f));
        var (half, _) = stick.Update(16384, 0, 1);                                                 // half way: slower than half speed
        True(half > 0 && half < x / 2);
        var moved = 0;                                                                             // small steps add up
        for (var i = 0; i < 100; i++)
            moved += stick.Update(32767, 0, 0.004f).X;
        True(Math.Abs(moved - x * 0.4f) <= 1);
        var faster = new StickAim { Speed = GyroAim.DefaultSpeed * 2 };
        True(faster.Update(-32768, 0, 1).X == -2 * x);                                              // R3 + d-pad speed applies too
    }),
    ("Once the test menu is open, the right face button presses Service, as in RetroArch; it stops 30 s after the menu's last use", () =>
    {
        var hold = new TestHold(releaseFirst: false);
        True(!hold.Service(false, true, 0) && !hold.Service(false, false, 10));      // menu not opened: a game button
        True(!hold.Update(true, false, 0) && hold.Update(true, false, 2000) && !hold.Update(false, false, 2100));
        True(!hold.Service(false, false, 2200) && !hold.Service(false, true, 2300) && hold.Service(false, false, 2400)); // tap: on release
        True(!hold.Service(false, true, 3000) && !hold.Service(true, true, 3100) && !hold.Service(false, false, 3200)); // with Start: no
        True(!hold.Service(false, true, 4000) && hold.Service(false, false, 4100) && !hold.Service(false, false, 4200));
        True(!hold.Service(false, true, 34000) && hold.Service(false, false, 34050)); // each Service keeps the menu open
        True(!hold.Service(false, true, 64100) && !hold.Service(false, false, 64200)); // 30 s unused: back to the game
        True(!hold.Update(true, false, 70000) && hold.Update(true, false, 72000)    // Test again: the menu is back
            && !hold.Service(false, true, 72100) && hold.Service(false, false, 72200));
        // In the open menu a short press of Start chooses (Test), on release; each keeps the menu open.
        True(!hold.Update(false, false, 72300) && !hold.Update(true, false, 73000) && hold.Update(false, false, 73150)
            && !hold.Update(false, false, 73200));
        True(!hold.Update(true, false, 102000) && hold.Update(false, false, 102100));
        // Held in the menu: once, not again when let go.
        True(!hold.Update(true, false, 103000) && hold.Update(true, false, 105000) && !hold.Update(false, false, 105100));
        // The exit's chord is never Test, and a coin closes the menu: Start is the game's again until held.
        True(!hold.Update(true, false, 106000) && !hold.Update(true, true, 106100) && !hold.Update(false, true, 106200) && !hold.Update(false, false, 106300));
        True(!hold.Update(true, false, 107000) && !hold.Update(false, false, 107100)
            && !hold.Service(false, true, 107200) && !hold.Service(false, false, 107300));
        True(!hold.Update(true, false, 108000) && hold.Update(true, false, 110000) && !hold.Update(false, false, 110100));
        True(!hold.Update(true, false, 140200) && !hold.Update(false, false, 140300)); // 30 s unused
        var fresh = new TestHold();
        True(!fresh.Update(false, false, 0) && !fresh.Update(true, false, 100) && !fresh.Update(false, false, 200)); // no menu: a game Start
        True(TestHold.ServiceKey == 0x0A);                                           // 9, in all three emulators
    }),
    ("Start held 2 s alone opens an arcade game's test menu, once per hold; with Select it is the exit's", () =>
    {
        var hold = new TestHold();
        True(!hold.Update(true, false, 0) && !hold.Update(true, false, 5000));     // held when watching starts: ignored
        True(!hold.Update(false, false, 5100) && !hold.Update(true, false, 5200));
        True(!hold.Update(true, false, 7100) && hold.Update(true, false, 7200));   // fires at 2 s, once
        True(!hold.Update(true, false, 9000));
        True(!hold.Update(false, false, 9100) && !hold.Update(true, false, 9200) && !hold.Update(true, true, 9400)
            && !hold.Update(true, false, 9500) && !hold.Update(true, false, 12000)); // Select joined: not until let go
        True(!hold.Update(false, false, 12100) && !hold.Update(true, false, 12200) && hold.Update(true, false, 14200));
        True(EmulatorOptions.Emulators.Single(emulator => emulator.Kind == GameControls.Model2).Options.Any(option => option.Key == "Model2TestHold" && option.Default)
            && EmulatorOptions.Emulators.Single(emulator => emulator.Kind == GameControls.Supermodel).Options.Any(option => option.Key == "SupermodelTestHold" && option.Default)
            && EmulatorOptions.Emulators.Single(emulator => emulator.Kind == GameControls.Dolphin).Options.Any(option => option.Key == "DolphinTestHold" && option.Default)
            && !EmulatorOptions.Emulators.Single(emulator => emulator.Kind == GameControls.Pcsx2).Options.Any(option => option.Key.EndsWith("TestHold")));
        True(EmulatorOptions.TestHoldKey("supermodel.exe") == "SupermodelTestHold" && EmulatorOptions.TestHoldKey("emulator_multicpu.exe") == "Model2TestHold"
            && EmulatorOptions.TestHoldKey("Dolphin.exe") == "DolphinTestHold" && EmulatorOptions.TestHoldKey("retroarch.exe") is null);
        // One press per hold even when two watchers see it; the gate opens again soon after.
        True(TestHold.TryTakeGate() && !TestHold.TryTakeGate());
        Thread.Sleep(600);
        True(TestHold.TryTakeGate());
    }),
    ("Cemu gets the Wii U GamePad on the XInput slot or on an SDL pad with motion", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "cemu-plugin")).FullName;
        var cemu = Directory.CreateDirectory(Path.Combine(directory.FullName, "cemu")).FullName;
        var exe = Path.Combine(cemu, "Cemu.exe");
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(plugin, "SDL3.dll"), "");
        var portable = Directory.CreateDirectory(Path.Combine(cemu, "portable")).FullName;
        True(CemuInput.DataDirectory(cemu) == portable);
        // Nothing until Cemu has made its settings.
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [1]));
        File.WriteAllText(Path.Combine(portable, "settings.xml"), "<content/>");
        var profile = Path.Combine(portable, "controllerProfiles", "controller0.xml");
        // An XInput pad by its slot: A on the right button (bit 13), B on the bottom one (bit 12), stick up is Y+.
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [1], readSdlPads: _ => throw new Exception("XInput first")));
        var x = System.Xml.Linq.XDocument.Load(profile).Root!;
        var c = x.Element("controller")!;
        True((string?)x.Element("type") == "Wii U GamePad" && (string?)c.Element("api") == "XInput" && (string?)c.Element("uuid") == "1");
        int Button(System.Xml.Linq.XElement controller, int mapping) => (int)controller.Element("mappings")!.Elements("entry")
            .Single(entry => (int)entry.Element("mapping")! == mapping).Element("button")!;
        True(Button(c, 1) == 13 && Button(c, 2) == 12 && Button(c, 3) == 15 && Button(c, 9) == 4 && Button(c, 7) == 42 && Button(c, 17) == 39);
        True(c.Element("motion") is null);
        // No XInput pad: the Switch-mode pad SDL sees (not the XInput one), with its gyro; identical pads are numbered.
        var guid = "03008fe17e0500000920000000006800";
        True(LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [],
            readSdlPads: _ => [$"{guid}	0	Xbox", $"{guid}	-1	Pro Controller"]));
        c = System.Xml.Linq.XDocument.Load(profile).Root!.Element("controller")!;
        True((string?)c.Element("api") == "SDLController" && (string?)c.Element("uuid") == "1_" + guid
            && (string?)c.Element("display_name") == "Pro Controller" && (string?)c.Element("motion") == "true");
        // A Nintendo pad on HIDAPI: SDL2 numbers its face buttons by label, so the Wii U A (right) is SDL's button 0.
        True(Button(c, 1) == 0 && Button(c, 2) == 1 && Button(c, 3) == 2 && Button(c, 4) == 3
            && Button(c, 10) == 4 && Button(c, 17) == 45 && Button(c, 21) == 47);
        // Any other SDL pad keeps SDL's position order (east = 1 is the Wii U A).
        var other = System.Xml.Linq.XElement.Parse(CemuInput.Render("", null, ("0_03000000c82d00000631000000006800", "8BitDo"))).Element("controller")!;
        True(Button(other, 1) == 1 && Button(other, 2) == 0 && Button(other, 3) == 3 && Button(other, 4) == 2);
        True(CemuInput.NintendoLabels("0_0300b7e67e0500000920000000006803") && !CemuInput.NintendoLabels("0_030000007e0500000920000000007701"));
        // SDL3 sees a Bluetooth HIDAPI pad on bus 0x05; Cemu's SDL2 puts every HIDAPI pad on USB (0x03).
        True(CemuInput.SdlPad(["0500b7e67e0500000920000000006803\t0\tNintendo Switch Pro Controller"])
            is ("0_0300b7e67e0500000920000000006803", "Nintendo Switch Pro Controller"));
        True(CemuInput.Sdl2Guid("05000000de2800000512000000007800") == "05000000de2800000512000000007800");
        // A game's change follows; the screen toggle the player chose stays; no pad leaves the file alone.
        var swap = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["a"] = "b" });
        var kept = CemuInput.Render("<toggle_display>1</toggle_display>", null, ("0_" + guid, "Pad"), swap);
        True(kept.Contains("<toggle_display>1</toggle_display>") && Button(System.Xml.Linq.XElement.Parse(kept).Element("controller")!, 1) == 1);
        // No pad: the plugin's keyboard (Windows key codes; right Shift is Select, Enter is Start, arrows on the stick too).
        True(!LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => [], readSdlPads: _ => []));
        c = System.Xml.Linq.XDocument.Load(profile).Root!.Element("controller")!;
        True((string?)c.Element("api") == "Keyboard" && (string?)c.Element("uuid") == "keyboard");
        True(Button(c, 1) == 'X' && Button(c, 2) == 'Z' && Button(c, 10) == 0xA1 && Button(c, 9) == 0x0D && Button(c, 11) == 0x26
            && Button(c, 17) == 0x26 && Button(c, 21) == 'I');
        True(CemuInput.VirtualKey("num1") == '1' && CemuInput.VirtualKey("f12") == 0x7B && CemuInput.VirtualKey("keypad5") == 0x65
            && CemuInput.VirtualKey("nope") is null);
        // Display: full screen, and VSync on (a buffering the player chose stays) or off.
        const string cemuSettings = "<content><fullscreen>false</fullscreen><fullscreen_menubar>false</fullscreen_menubar><Graphic><VSync>0</VSync></Graphic></content>";
        var shown = CemuInput.Display(cemuSettings, true, true);
        True(shown.Contains("<fullscreen>true</fullscreen>") && shown.Contains("<fullscreen_menubar>false</fullscreen_menubar>") && shown.Contains("<VSync>1</VSync>"));
        True(CemuInput.Display(shown.Replace("<VSync>1</VSync>", "<VSync>2</VSync>"), true, true).Contains("<VSync>2</VSync>"));
        True(CemuInput.Display(shown, true, false).Contains("<VSync>0</VSync>"));
        File.WriteAllText(Path.Combine(portable, "settings.xml"), cemuSettings);
        True(DisplayResolution.PrepareConsole(exe, 1080, null, new ConsoleDisplay()).Count == 1
            && File.ReadAllText(Path.Combine(portable, "settings.xml")).Contains("<VSync>1</VSync>"));
        True(GameControls.EmulatorFor(exe) == GameControls.Cemu && CemuInput.Controls().Count == 16);
    }),
    ("Cemu's resolution graphic packs get the screen's 16:9 size, or their default for Native", () =>
    {
        const string plain = "[Definition]\ntitleIds = 0005000010184D00\nname = Resolution\nversion = 4\n\n[Preset]\nname = 1280x720 (Default)\n$width = 1280\n\n"
            + "[Preset]\nname = 1920x1080\n\n[Preset]\nname = 2560x1080 (21:9)\n\n[Preset]\nname = 2560x1440\n\n[Preset]\nname = 3840x2160\n";
        var yoshi = CemuGraphicPacks.Read("graphicPacks\\downloadedGraphicPacks\\Yoshi_Resolution\\rules.txt", plain)!;
        True(yoshi.Category == "" && yoshi.Presets.Count == 5);
        True(CemuGraphicPacks.Choose(yoshi, 1080, true) == "1920x1080" && CemuGraphicPacks.Choose(yoshi, 1200, true) == "1920x1080"
            && CemuGraphicPacks.Choose(yoshi, 2160, true) == "3840x2160" && CemuGraphicPacks.Choose(yoshi, 600, true) == "1280x720 (Default)"
            && CemuGraphicPacks.Choose(yoshi, 2160, false) == "1280x720 (Default)" && CemuGraphicPacks.Choose(yoshi, 0, true) == "1280x720 (Default)");
        // A pack with categories: the TV's resolution, not the GamePad's; a default = 1 preset is Native.
        const string categories = "[Definition]\nname = \"Graphics\"\npath = \"Game/Graphics/Resolution\"\nversion = 6\n"
            + "[Preset]\ncategory = Gamepad Resolution\nname = 854x480\n[Preset]\ncategory = TV Resolution\nname = 1280x720 (HD)\ndefault = 1\n"
            + "[Preset]\ncategory = TV Resolution\nname = 1920x1080 (Full HD)\n[Preset]\ncategory = Anti-Aliasing\nname = Off\n";
        var tv = CemuGraphicPacks.Read("graphicPacks\\Game\\rules.txt", categories)!;
        True(tv.Category == "TV Resolution" && tv.Presets.Count == 2 && CemuGraphicPacks.Choose(tv, 2160, false) == "1280x720 (HD)");
        True(CemuGraphicPacks.Read("x", "[Definition]\nname = Shadow Resolution\n[Preset]\nname = 1920x1080\n") is null
            && CemuGraphicPacks.Read("x", "[Definition]\nname = 60FPS\n[Preset]\nname = 60\n") is null
            && CemuGraphicPacks.Read("x", "[Definition]\nname = Graphics\n[Preset]\nname = 1920x1080\n") is null);
        // Breath of the Wild: a "Graphics" pack whose Resolution category sits beside shadow ones.
        var botw = CemuGraphicPacks.Read("x", "[Definition]\nname = Graphics\n[Preset]\nname = 1280x720 (HD, Default)\ncategory = Resolution\n"
            + "default = 1\n[Preset]\nname = 3840x2160\ncategory = Resolution\n[Preset]\nname = 2048x2048\ncategory = Shadow Resolution\n")!;
        True(botw.Category == "Resolution" && CemuGraphicPacks.Choose(botw, 2160, true) == "3840x2160"
            && CemuGraphicPacks.Choose(botw, 2160, false) == "1280x720 (HD, Default)");
        // settings.xml: the pack's choice, enabled; another pack and the pack's other categories stay.
        const string settings = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<content>\n\t<GraphicPack>\n"
            + "\t\t<Entry filename=\"graphicPacks\\Other\\rules.txt\" />\n"
            + "\t\t<Entry filename=\"graphicPacks/Game/rules.txt\" disabled=\"true\">\n\t\t\t<Preset>\n\t\t\t\t<category>Anti-Aliasing</category>\n\t\t\t\t<preset>Off</preset>\n\t\t\t</Preset>\n"
            + "\t\t\t<Preset>\n\t\t\t\t<category>TV Resolution</category>\n\t\t\t\t<preset>1280x720 (HD)</preset>\n\t\t\t</Preset>\n\t\t</Entry>\n\t</GraphicPack>\n</content>";
        var applied = System.Xml.Linq.XDocument.Parse(CemuGraphicPacks.Apply(settings, [yoshi, tv], 1080, true)).Root!.Element("GraphicPack")!;
        var entries = applied.Elements("Entry").ToList();
        True(entries.Count == 3 && (string?)entries[0].Attribute("filename") == "graphicPacks\\Other\\rules.txt");
        True(entries[1].Attribute("disabled") is null && entries[1].Elements("Preset").Count() == 2
            && entries[1].Elements("Preset").Any(preset => (string?)preset.Element("preset") == "1920x1080 (Full HD)")
            && entries[1].Elements("Preset").Any(preset => (string?)preset.Element("preset") == "Off"));
        True((string?)entries[2].Element("Preset")!.Element("preset") == "1920x1080" && entries[2].Element("Preset")!.Element("category") is null);
        // Packs on disk are found with their path from Cemu's folder.
        var data = Directory.CreateDirectory(Path.Combine(directory.FullName, "cemu-packs")).FullName;
        True(!CemuGraphicPacks.HasPacks(data));
        var pack = Directory.CreateDirectory(Path.Combine(data, "graphicPacks", "downloadedGraphicPacks", "Yoshi_Resolution")).FullName;
        File.WriteAllText(Path.Combine(pack, "rules.txt"), plain);
        True(CemuGraphicPacks.HasPacks(data) && CemuGraphicPacks.Find(data).Single().RulesPath
            == Path.Combine("graphicPacks", "downloadedGraphicPacks", "Yoshi_Resolution", "rules.txt"));
    }),
    ("Neo Geo games are known by platform or romset, so FBNeo's Modern switch leaves them alone", () =>
    {
        True(NeoGeo.IsGame("SNK Neo Geo AES", null) && NeoGeo.IsGame("SNK Neo Geo CD", @"C:\g\x.cue") && !NeoGeo.IsGame("SNK Neo Geo Pocket Color", @"C:\g\x.ngc"));
        True(NeoGeo.IsGame("Arcade", @"..\Roms\KOF98.zip") && NeoGeo.IsGame("Arcade", "mslug.7z") && NeoGeo.IsGame(null, "garou.zip"));
        True(!NeoGeo.IsGame("Arcade", "sf2.zip") && !NeoGeo.IsGame("Arcade", "hsf2.zip") && !NeoGeo.IsGame("Arcade", null) && !NeoGeo.IsGame(null, ""));
    }),
    ("A Nintendo pad's A is OK in RetroArch's menu; another pad gets the player's own choice back", () =>
    {
        const string pad = "input_joypad_driver = \"sdl2\"\n", west = "menu_swap_ok_cancel_buttons = \"true\"\n", east = "menu_swap_ok_cancel_buttons = \"false\"\n";
        static string? Menu(string text) => text.Split('\n').Where(line => line.StartsWith("menu_swap_ok_cancel_buttons = "))
            .Select(line => line.Split('"')[1]).SingleOrDefault();
        var first = MenuLetters.Apply(pad, "", west, byLetter: true);
        True(Menu(first) == "false" && first.StartsWith(pad));
        // RetroArch saved it on exit (or was killed and did not): the same again, then the player's own with another pad.
        foreach (var saved in new[] { east, west })
        {
            True(MenuLetters.Apply(pad, first, saved, byLetter: true) == first);
            True((Menu(MenuLetters.Apply(pad, first, saved, byLetter: false)) ?? Menu(saved)) == "true");
        }
        // Restored but not saved: still remembered. Saved: nothing left to do.
        var back = MenuLetters.Apply(pad, first, east, byLetter: false);
        True(Menu(MenuLetters.Apply(pad, back, east, byLetter: false)) == "true" && MenuLetters.Apply(pad, back, west, byLetter: false) == pad);
        // The player's own is A already, or RetroArch never saved its settings: nothing to change.
        True(MenuLetters.Apply(pad, "", east, true) == pad && MenuLetters.Apply(pad, "", east, false) == pad && MenuLetters.Apply(pad, "", "", true) == pad);
        // A and B exchanged for the system: the pad's A is the RetroPad's B.
        var exchanged = new Dictionary<string, string> { ["a"] = "b", ["b"] = "a" };
        True(MenuLetters.Apply(pad, "", west, true, exchanged) == pad && Menu(MenuLetters.Apply(pad, "", east, true, exchanged)) == "true");
        // Through a launch: the Switch-mode pad, then an XInput one.
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "retroarch-letters")).FullName;
        var overlay = Path.Combine(root, LaunchPreparation.OverlayName);
        var exe = Path.Combine(root, "retroarch.exe");
        File.WriteAllText(Path.Combine(root, "retroarch.cfg"), west);
        var json = Path.Combine(root, "unified-emulator-setup.json");
        const string on = """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroArchSdlFallback":true}""";
        File.WriteAllText(json, on);
        void Launch(bool nintendo) => LaunchPreparation.TryPrepare(root, emulatorId, exe, readSlots: () => nintendo ? [] : [0],
            readSdlGamepad: () => new SdlGamepad(0, NintendoLabels: true));
        Launch(true);
        True(Menu(File.ReadAllText(overlay)) == "false");
        File.WriteAllText(Path.Combine(root, "retroarch.cfg"), east);
        Launch(false);
        True(Menu(File.ReadAllText(overlay)) == "true");
        File.WriteAllText(json, on.Replace("}", ",\"MenuNintendoLetters\":false}"));
        Launch(true);
        True(Menu(File.ReadAllText(overlay)) == "true");
    }),
    ("RetroArch selects SDL2 only as an enabled fallback and preserves physical hotkey positions", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "retroarch-sdl2")).FullName;
        var settings = Path.Combine(root, "unified-emulator-setup.json");
        var overlay = Path.Combine(root, LaunchPreparation.OverlayName);
        const string configuration = """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroBatHotkeys":true,"RetroArchDirectExit":true,"RetroArchCoinOnSelectRelease":true,"RetroArchSdlFallback":true}""";
        File.WriteAllText(settings, configuration);

        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [1],
            readSdlGamepad: () => throw new Exception("XInput already selected")));
        var xinput = File.ReadAllLines(overlay);
        True(xinput.Contains("input_joypad_driver = \"xinput\""));
        True(xinput.Contains("input_player1_joypad_index = \"1\""));
        True(xinput.Contains("input_enable_hotkey_btn = \"7\""));

        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [],
            observeRetroArchCoin: _ => throw new Exception("SDL uses native Select"),
            readSdlGamepad: () => new SdlGamepad(2, NintendoLabels: true)));
        var switchLines = File.ReadAllLines(overlay);
        foreach (var (key, value) in new (string, string)[]
        {
            ("input_joypad_driver", "sdl2"), ("input_player1_joypad_index", "2"),
            ("input_player1_b_btn", "1"), ("input_player1_a_btn", "0"),
            ("input_player1_y_btn", "3"), ("input_player1_x_btn", "2"),
            ("input_player1_up_btn", "11"), ("input_player1_l_y_minus_axis", "-1"),
            ("input_enable_hotkey_btn", "4"), ("input_menu_toggle_btn", "1"),
            ("input_exit_emulator_btn", "nul"), ("input_save_state_btn", "3"),
            ("input_load_state_btn", "2"), ("quit_press_twice", "false")
        })
            True(switchLines.Contains($"{key} = \"{value}\""));
        True(switchLines.Contains("input_player1_select_btn = \"4\""));
        True(!switchLines.Any(line => line.Contains("f13") || line.StartsWith("input_hotkey_block_delay")));

        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [],
            readSdlGamepad: () => new SdlGamepad(0, NintendoLabels: false)));
        True(File.ReadAllLines(overlay).Contains("input_menu_toggle_btn = \"0\""));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [],
            readSdlGamepad: () => new SdlGamepad(16, NintendoLabels: true)));
        True(!File.ReadAllText(overlay).Contains("input_joypad_driver"));

        File.WriteAllText(settings, configuration.Replace("\"RetroArchSdlFallback\":true", "\"RetroArchSdlFallback\":false"));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [],
            readSdlGamepad: () => throw new Exception("SDL fallback disabled")));
        True(File.ReadAllText(overlay).StartsWith("# No XInput"));
    }),
    ("Big Box navigation maps the frontend keys LaunchBox stores to virtual keys", () =>
    {
        True(FrontendKeys.ToVirtualKey(103) == 0x7D); // F14
        True(FrontendKeys.ToVirtualKey(7) == 0x13 && FrontendKeys.ToVirtualKey(44) == 0x41 && FrontendKeys.ToVirtualKey(90) == 0x70);
        True(FrontendKeys.ToVirtualKey(120) == 0);
    }),
    ("Model 2 gun games cannot have widescreen, with the reason", () =>
    {
        True(EmulatorOptions.Fixed(GameControls.Model2, "hotd", "Model2Widescreen") == "Model2GunFourThree");
        True(EmulatorOptions.Fixed(GameControls.Model2, "vcopa", "Model2Widescreen") == "Model2GunFourThree");
        True(EmulatorOptions.Fixed(GameControls.Model2, "daytona", "Model2Widescreen") is null);
        True(EmulatorOptions.Fixed(GameControls.Supermodel, "hotd", "SupermodelWidescreen") is null);
        True(EmulatorOptions.Fixed(GameControls.Supermodel, "lostwsga", "SupermodelWidescreen") == "SupermodelGunFourThree");
        True(EmulatorOptions.Fixed(GameControls.Supermodel, "OceanHun", "SupermodelWidescreen") == "SupermodelGunFourThree");
        True(EmulatorOptions.Fixed(GameControls.Supermodel, "scud", "SupermodelWidescreen") is null);
        True(Texts.For("pt")["SupermodelGunFourThree"].Contains("4:3") && Texts.For("en")["SupermodelSdlDigital"].Contains("XInput"));
    }),
    ("Supermodel plays pads that are not XInput on keys and aims gun games with the gyro helper", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "supermodel-sdl")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "sdl", "Supermodel")).FullName;
        var config = Directory.CreateDirectory(Path.Combine(emulator, "Config")).FullName;
        var executable = Path.Combine(emulator, "supermodel.exe");
        var ini = Path.Combine(config, "Supermodel.ini");
        File.WriteAllText(ini, "[ Global ]\nInputStart1 = \"KEY_RETURN,JOY1_BUTTON8\"\nInputAnalogGunX = \"MOUSE_XAXIS,JOY1_XAXIS\"\n");
        File.WriteAllText(Path.Combine(config, "Games.xml"), "<games>"
            + "<game name=\"srally2\"><inputs><input type=\"common\" /><input type=\"vehicle\" /><input type=\"handbrake\" /></inputs></game>"
            + "<game name=\"lostwsga\"><inputs><input type=\"common\" /><input type=\"analog_gun1\" /></inputs></game></games>");
        IReadOnlyDictionary<string, byte>? sdl = null, gyro = null;
        void Launch(string game, int[] slots) => LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => slots,
            readGamePath: () => game, observeModel2Gyro: keys => gyro = keys, observeModel2SdlPad: keys => sdl = keys);

        // No XInput pad: no pad bindings (a Switch pad would be read through DirectInput), the helper presses the keys.
        Launch(@"Games\srally2.zip", []);
        var text = File.ReadAllText(ini);
        True(gyro is null && sdl is not null && !text.Contains("JOY1_BUTTON8") && text.Contains("InputStart1 = \"KEY_RETURN\""));
        True(sdl!.ContainsKey("l_x_minus") && sdl.ContainsKey("l_x_plus") && sdl.ContainsKey("r2_axis") && sdl.ContainsKey("start")
            && sdl.ContainsKey("select") && sdl.ContainsKey("b") && !sdl.ContainsKey("l_x"));
        // An XInput pad: pad bindings, no helper.
        sdl = null;
        Launch(@"Games\srally2.zip", [0]);
        True(sdl is null && File.ReadAllText(ini).Contains("InputStart1 = \"KEY_RETURN,JOY1_BUTTON8\""));
        // A gun game: the gyro helper with or without an XInput pad; the stick, RT/B and RB/A aim and fire, the mouse stays.
        Launch(@"Games\lostwsga.zip", [0]);
        text = File.ReadAllText(ini);
        True(gyro is not null && gyro.ContainsKey("start") && sdl is null && text.Contains("InputAnalogGunX = \"JOY1_XAXIS,MOUSE_XAXIS\"")
            && text.Contains("InputAnalogTriggerLeft = \"") && text.Contains("JOY1_RZAXIS_POS") && text.Contains("Crosshairs = 1"));
        gyro = null;
        Launch(@"Games\lostwsga.zip", []);
        True(gyro is not null && sdl is null && File.ReadAllText(ini).Contains("InputAnalogGunX = \"MOUSE_XAXIS\""));
        // Star Wars Trilogy: the gyro helper moves its stick through the mouse, the same way round as the pad's stick
        // (the mouse Y the other way round from the pad binding, as Supermodel reads them), whatever mouse axes the file had; the mouse buttons fire and press Event.
        File.WriteAllText(Path.Combine(config, "Games.xml"), File.ReadAllText(Path.Combine(config, "Games.xml")).Replace("</games>",
            "<game name=\"swtrilgy\"><inputs><input type=\"common\" /><input type=\"analog_joystick\" /></inputs></game></games>"));
        File.WriteAllText(ini, "[ Global ]\nInputAnalogJoyX = \"MOUSE_XAXIS_INV\"\nInputAnalogJoyY = \"MOUSE_YAXIS_INV\"\n");
        gyro = null;
        Launch(@"Games\swtrilgy.zip", []);
        text = File.ReadAllText(ini);
        True(gyro is not null && gyro.ContainsKey("start") && text.Contains("InputAnalogJoyX = \"MOUSE_XAXIS\"")
            && !text.Contains("MOUSE_XAXIS_INV") && text.Contains("InputAnalogJoyY = \"MOUSE_YAXIS\"") && text.Contains("MOUSE_LEFT_BUTTON\"")
            && text.Contains("MOUSE_RIGHT_BUTTON\""));
        Launch(@"Games\swtrilgy.zip", [0]);
        text = File.ReadAllText(ini);
        True(text.Contains("JOY1_XAXIS,MOUSE_XAXIS\"") && text.Contains("JOY1_YAXIS_INV,MOUSE_YAXIS\"") && text.Contains("InputAnalogJoyY = \"JOY1_YAXIS_INV,MOUSE_YAXIS\""));
        True(SupermodelProfile.AimsWithGyro("swtrilgy") && !SupermodelProfile.IsGun("swtrilgy") && SupermodelProfile.AimsWithGyro("lostwsga"));
        // Sega Bass Fishing: no gyro; the rod stays on the stick (a mouse left on it from the gyro build goes). Without an
        // XInput pad the reel also reads the lower half of the mouse's Y, which the helper parks where the reel is still.
        True(!SupermodelProfile.AimsWithGyro("getbass") && !SupermodelProfile.AimsWithGyro("bassdx") && SupermodelProfile.GyroOptions("bassdx") == "");
        File.WriteAllText(Path.Combine(config, "Games.xml"), File.ReadAllText(Path.Combine(config, "Games.xml")).Replace("</games>",
            "<game name=\"bassdx\"><inputs><input type=\"common\" /><input type=\"fishing\" /></inputs></game></games>"));
        File.WriteAllText(ini, "[ Global ]\nInputFishingRodX = \"MOUSE_XAXIS\"\nInputFishingRodY = \"MOUSE_YAXIS_INV\"\n");
        string? gyroOptions = null, sdlOptions = null;
        gyro = null;
        void Bass(int[] slots) => LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => slots,
            readGamePath: () => @"Games\bassdx.zip", observeSupermodelGyro: (found, options) => (gyro, gyroOptions) = (found, options),
            observeSupermodelSdlPad: (found, options) => (sdl, sdlOptions) = (found, options));
        Bass([]);
        text = File.ReadAllText(ini);
        True(gyro is null && sdlOptions == "--reel on" && sdl!.ContainsKey("r2_axis") && !text.Contains("InputFishingRodX = \"MOUSE")
            && System.Text.RegularExpressions.Regex.IsMatch(text, "InputFishingReel = \"[^\"]*,MOUSE_YAXIS_POS\"") && !System.Text.RegularExpressions.Regex.IsMatch(text, "InputFishingRod[XY] = \"[^\"]*MOUSE"));
        Bass([0]);
        text = File.ReadAllText(ini);
        True(text.Contains("InputFishingRodX = \"") && text.Contains("JOY1_XAXIS\"") && !System.Text.RegularExpressions.Regex.IsMatch(text, "InputFishing(Reel|Rod[XY]) = \"[^\"]*MOUSE"));
        // Without clicks the trigger and reload keep their own keys too.
        var both = new Dictionary<string, byte> { ["r2"] = 0x10, ["r"] = 0x11 };
        True(Model2GunPad.Keys(both, ["r2", "r"], gyro: true, mouseButtons: false).SetEquals([0x10, 0x11])
            && Model2GunPad.Keys(both, ["r2", "r"]).Count == 0);
        // A sight the player set is kept.
        File.WriteAllText(ini, "[ Global ]\nCrosshairs = 0\n");
        Launch(@"Games\lostwsga.zip", [0]);
        True(File.ReadAllText(ini).Contains("Crosshairs = 0") && !File.ReadAllText(ini).Contains("Crosshairs = 1"));
    }),
    ("Supermodel steers pads that are not XInput through the cursor and rumbles them from the drive board commands", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "supermodel-steer")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "steer", "Supermodel")).FullName;
        var config = Directory.CreateDirectory(Path.Combine(emulator, "Config")).FullName;
        var executable = Path.Combine(emulator, "supermodel.exe");
        var ini = Path.Combine(config, "Supermodel.ini");
        File.WriteAllText(ini, "[ Global ]\nInputSteering = \"JOY1_XAXIS\"\nForceFeedback = 1\n");
        File.WriteAllText(Path.Combine(config, "Games.xml"), "<games>"
            + "<game name=\"lemans24\"><inputs><input type=\"common\" /><input type=\"vehicle\" /></inputs></game>"
            + "<game name=\"srally2\"><inputs><input type=\"common\" /><input type=\"vehicle\" /></inputs></game>"
            + "<game name=\"vf3\"><inputs><input type=\"common\" /><input type=\"fighting\" /></inputs></game></games>");
        string? options = null;
        IReadOnlyDictionary<string, byte>? keys = null;
        void Launch(string game, int[] slots) => LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => slots,
            readGamePath: () => game, observeSupermodelSdlPad: (found, extra) => (keys, options) = (found, extra));

        // No XInput pad: the cursor steers (analog), Windows outputs carry the force feedback to the helper.
        Launch(@"Games\lemans24.zip", []);
        var text = File.ReadAllText(ini);
        True(options == "--steer l_x --rumble 1" && keys!.ContainsKey("l_x_minus"));
        True(text.Contains("InputSteering = \"MOUSE_XAXIS\"") && text.Contains("Outputs = win") && text.Contains("ForceFeedback = 1"));
        // Sega Rally 2 steers the same way; its drive board speaks another language.
        Launch(@"Games\srally2.zip", []);
        True(options == "--steer l_x --rumble rally");
        Launch(@"Games\vf3.zip", []);
        True(options == "");
        // An XInput pad: the stick steers again, the mouse goes (it would pull the wheel); outputs stay as set.
        options = null;
        Launch(@"Games\lemans24.zip", [0]);
        text = File.ReadAllText(ini);
        True(options is null && text.Contains("InputSteering = \"JOY1_XAXIS\""));
        // Network outputs the player chose stay.
        File.WriteAllText(ini, "[ Global ]\nOutputs = net\n");
        Launch(@"Games\lemans24.zip", []);
        True(File.ReadAllText(ini).Contains("Outputs = net") && !File.ReadAllText(ini).Contains("Outputs = win"));
        // Steering moved to the right stick by the game's changes follows it.
        True(SupermodelProfile.HelperOptions(File.ReadAllText(Path.Combine(config, "Games.xml")), "lemans24",
            ControlSetup.Default with { Remap = new Dictionary<string, string> { ["l_x"] = "r_x" } }) == "--steer r_x --rumble 1");

        // Drive board commands: each is a pulse that fades. A wheel force above a floor shakes the strong motor for
        // a moment, a vibration both motors for about a second; 0x80 stops at once.
        var rumble = new DriveRumble();
        True(rumble.Motors(0) == (0, 0));
        rumble.Feed(0x51, 0);
        True(rumble.Motors(0) == (0, 0));
        rumble.Feed(0x6F, 1000);
        True(rumble.Motors(1100).Low > 40000 && rumble.Motors(1100).High == 0);
        True(rumble.Motors(1300).Low < rumble.Motors(1100).Low && rumble.Motors(1600) == (0, 0));
        rumble.Feed(0x3F, 2000);
        True(rumble.Motors(2500).Low == ushort.MaxValue && rumble.Motors(2500).High > 30000 && rumble.Motors(3400) == (0, 0));
        rumble.Feed(0x3F, 4000);
        rumble.Feed(0x80, 4010);
        True(rumble.Motors(4020) == (0, 0));
        // The game's own axis saturation in Supermodel.ini narrows the cursor's travel (Le Mans 24 at 160 %).
        var games = File.ReadAllText(Path.Combine(config, "Games.xml"));
        True(SupermodelProfile.HelperOptions(games, "lemans24", null, "[ Global ]@InputJoy1XSaturation = 100@[ lemans24 ]@InputJoy1XSaturation = 160@[ scud ]@x = 1@".Replace("@", Environment.NewLine))
            == "--steer l_x --steer-range 0.625 --rumble 1");
        True(SupermodelProfile.HelperOptions(games, "srally2", null, "[ Global ]@InputJoy1XSaturation = 100@[ lemans24 ]@InputJoy1XSaturation = 160@".Replace("@", "\n"))
            == "--steer l_x --rumble rally");
        // Magical Truck: the left stick pumps the lever through the cursor y.
        var truck = "<games><game name=\"magtruck\"><inputs><input type=\"common\" /><input type=\"magtruck\" /></inputs></game></games>";
        True(SupermodelProfile.HelperOptions(truck, "magtruck") == "--steer-y l_y"
            && System.Text.RegularExpressions.Regex.IsMatch(SupermodelProfile.Render("[ Global ]\n", hotkeys: false, pad: false), "InputMagicalLever1 = \"[^\"]*MOUSE_YAXIS\""));
        // Ski Champ: the left stick swings and the right one tilts, both through the cursor; the mouse axes are bound
        // without an XInput pad only.
        var ski = "<games><game name=\"skichamp\"><inputs><input type=\"common\" /><input type=\"ski\" /></inputs></game></games>";
        True(SupermodelProfile.HelperOptions(ski, "skichamp") == "--steer l_x --steer-y r_x --rumble ski");
        var skiIni = SupermodelProfile.Render("[ Global ]\n", hotkeys: false, pad: false);
        True(System.Text.RegularExpressions.Regex.IsMatch(skiIni, "InputSkiX = \"[^\"]*MOUSE_XAXIS\"")
            && System.Text.RegularExpressions.Regex.IsMatch(skiIni, "InputSkiY = \"[^\"]*MOUSE_YAXIS\"")
            && !SupermodelProfile.Render("[ Global ]\n", hotkeys: false, pad: true).Contains("InputSkiX = \"MOUSE"));
        True(DriveRumble.For("scudplus") == DriveRumble.CommandSet.ScudRace && DriveRumble.For("dayto2pe") == DriveRumble.CommandSet.Scud
            && DriveRumble.For("srally2") == DriveRumble.CommandSet.Rally && DriveRumble.For("harley") is null);
        True(DriveRumble.Parse(DriveRumble.Argument(DriveRumble.CommandSet.Rally)) == DriveRumble.CommandSet.Rally
            && DriveRumble.Parse("1") == DriveRumble.CommandSet.Scud
            && DriveRumble.Parse(DriveRumble.Argument(DriveRumble.CommandSet.ScudRace)) == DriveRumble.CommandSet.ScudRace);
        // Ski Champ's pad: 0x4F shakes both motors; the game pulses it with 0x10 or 0x40 between, which only lets it fade.
        var skiPad = new DriveRumble(DriveRumble.CommandSet.Ski);
        skiPad.Feed(0x4F, 0);
        skiPad.Feed(0x10, 20);
        skiPad.Feed(0x40, 40);
        var shaking = skiPad.Motors(50);
        True(DriveRumble.For("skichamp") == DriveRumble.CommandSet.Ski && shaking.Low > 60000 && shaking.High > 30000
            && skiPad.Motors(2000) == (0, 0) && DriveRumble.Parse(DriveRumble.Argument(DriveRumble.CommandSet.Ski)) == DriveRumble.CommandSet.Ski);
        // Dirt Devils: 0x2F shakes until 0x27; Star Wars Trilogy's joystick rumbles (gyro helper); any other wheel or
        // joystick board game gets the Daytona USA 2 commands by default (a clone through its parent), the billboard none.
        var dirt = new DriveRumble(DriveRumble.CommandSet.DirtDevils);
        dirt.Feed(0x2F, 0);
        var roughGround = dirt.Motors(5000);
        dirt.Feed(0x27, 5010);
        True(DriveRumble.For("dirtdvls") == DriveRumble.CommandSet.DirtDevils && roughGround.Low > 30000 && dirt.Motors(5020) == (0, 0)
            && DriveRumble.Parse(DriveRumble.Argument(DriveRumble.CommandSet.DirtDevils)) == DriveRumble.CommandSet.DirtDevils);
        var dirtGame = "<games><game name=\"dirtdvls\"><inputs><input type=\"common\" /><input type=\"vehicle\" /></inputs></game></games>";
        True(SupermodelProfile.HelperOptions(dirtGame, "dirtdvls") == "--steer l_x --steer-range 0.6 --rumble dirt");
        True(SupermodelProfile.HelperOptions(dirtGame.Replace("dirtdvls", "dayto2pe"), "dayto2pe") == "--steer l_x --steer-range 0.6 --rumble 1");
        True(SupermodelProfile.GyroOptions("swtrilgy") == "--rumble 1" && SupermodelProfile.GyroOptions("lostwsga") == "");
        var boards = "<games><game name=\"newrace\"><hardware><drive_board>Wheel</drive_board></hardware><inputs><input type=\"common\" /></inputs></game>"
            + "<game name=\"newracej\" parent=\"newrace\"><inputs><input type=\"common\" /></inputs></game>"
            + "<game name=\"fighter\"><hardware><drive_board>Billboard</drive_board></hardware><inputs><input type=\"common\" /></inputs></game></games>";
        True(SupermodelProfile.HelperOptions(boards, "newrace") == "--rumble 1" && SupermodelProfile.HelperOptions(boards, "newracej") == "--rumble 1"
            && SupermodelProfile.HelperOptions(boards, "fighter") == "");
        // Scud Race's light knocks (0x50, 0x63) still rumble clearly; 0x67 is full.
        var scudRace = new DriveRumble(DriveRumble.CommandSet.ScudRace);
        scudRace.Feed(0x50, 0);
        var lightKnock = scudRace.Motors(0).Low;
        scudRace.Feed(0x67, 1000);
        True(lightKnock >= (ushort)(0.35 * 0.75 * ushort.MaxValue) - 1 && scudRace.Motors(1000).Low == (ushort)Math.Round(0.75 * ushort.MaxValue));
        // Sega Rally 2: 0x01-0x3F right, 0x41-0x7F left, strength in the low six bits; light pulls are ignored.
        var rally = new DriveRumble(DriveRumble.CommandSet.Rally);
        rally.Feed(0x03, 0);
        True(rally.Motors(0) == (0, 0));
        rally.Feed(0x3F, 100);
        True(rally.Motors(100).Low > 45000 && rally.Motors(100).High == 0);
        rally.Feed(0x7F, 200);
        True(rally.Motors(200) == rally.Motors(100) && rally.Motors(800) == (0, 0));
        rally.Feed(0x40, 900);
        True(rally.Motors(900) == (0, 0));
    }),
    ("Zero Gunner gets only Shot and Bomb: its third and fourth inputs pause the game", () =>
    {
        var pad = Model2Input.Render("zerogun", 0)!;
        True(pad[16] != 0 && pad[20] != 0 && pad.Skip(24).Take(8).All(value => value == 0));
        var keyboard = Model2Input.RenderKeyboard("zerogunj")!;
        True(keyboard[16] != 0 && keyboard[20] != 0 && keyboard[24] == 0 && keyboard[28] == 0);
        True(Model2Input.Controls("zerogun").Count == Model2Input.Controls("vstriker").Count - 2);
        True(Model2Input.Render("vstriker", 0)![24] != 0);
    }),
    ("Analog Model 2 games play on keys for SDL pads: digital records, analog flags off", () =>
    {
        // Wave Runner: handle and throttle on their digital records, the axes and analog flags cleared.
        var keyboard = Model2Input.RenderKeyboard("waverunr")!;
        True(keyboard[0] != 0 && keyboard[4] != 0 && keyboard[8] != 0 && keyboard[12] != 0 && keyboard[16] != 0);
        True(keyboard.Skip(20).Take(12).All(value => value == 0));
        True(keyboard.Skip(64).All(value => value == 0));
        True(Model2PadKeys.For("waverunr") is null);
        var keys = Model2PadKeys.For("waverunr", analog: true)!;
        True(keys.ContainsKey("r_x_minus") && keys.ContainsKey("l_x_plus") && keys.ContainsKey("r2") && keys.ContainsKey("start"));
        // Driving games keep their own keyboard layout (pedals on the analog triggers' keys).
        var daytona = Model2PadKeys.For("daytona", analog: true)!;
        True(daytona.ContainsKey("r2_axis") && daytona.ContainsKey("l_x_minus"));
        // The SDL pad reports the right stick and the triggers as pedals too.
        var pressed = Model2GunPad.Pressed(0, leftTrigger: false, rightTrigger: true, gyro: false, rightX: -30000);
        True(pressed.SetEquals(["r2", "r2_axis", "r_x_minus"]));
        True(Model2GunPad.Keys(keys, pressed, gyro: false).SetEquals([keys["r_x_minus"], keys["r2"]]));
        // Button-only games keep their file.
        True(Model2Input.RenderKeyboard("vf2")!.SequenceEqual(Model2Input.RenderKeyboard("vf2")!));
    }),
    ("Big Box navigation turns SDL pads into the frontend keys by physical position", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "bigbox-navigation")).FullName;
        var json = Path.Combine(root, "unified-emulator-setup.json");
        const string configuration = """{"Enabled":true,"EmulatorId":"ra","GenericXInput":true,"RetroArchSdlFallback":true}""";
        File.WriteAllText(json, configuration);
        True(BigBoxNavigation.ReadEmulatorId(root) == "ra");
        File.WriteAllText(json, configuration.Replace("}", ",\"BigBoxSdlNavigation\":false}"));
        True(BigBoxNavigation.ReadEmulatorId(root) is null);
        File.WriteAllText(json, configuration.Replace("\"RetroArchSdlFallback\":true", "\"RetroArchSdlFallback\":false"));
        True(BigBoxNavigation.ReadEmulatorId(root) is null);
        File.WriteAllText(json, "{");
        True(BigBoxNavigation.ReadEmulatorId(root) is null && BigBoxNavigation.ReadEmulatorId(Path.Combine(root, "x")) is null);

        // Missing files fall back to Big Box defaults: arrows, Enter, Escape, PageUp/PageDown on A, B, LB, RB.
        var defaults = BigBoxNavigation.ReadMap(Path.Combine(root, "none.xml"), Path.Combine(root, "none.xml"), nintendoLabels: true);
        True(defaults.Up == 0x26 && defaults.Down == 0x28 && defaults.Left == 0x25 && defaults.Right == 0x27);
        True(defaults.Buttons.SequenceEqual(new[] { (1, 0x0Du), (0, 0x1Bu), (9, 0x21u), (10, 0x22u) }));
        // By letter: the button SDL2 names A selects and B goes back; the shoulders do not change. Other pads are the same.
        var letters = BigBoxNavigation.ReadMap(Path.Combine(root, "none.xml"), Path.Combine(root, "none.xml"), nintendoLabels: true, byLetter: true);
        True(letters.Buttons.Select(entry => entry.Button).SequenceEqual([0, 1, 9, 10])
            && defaults.Buttons.Select(entry => entry.Button).SequenceEqual([1, 0, 9, 10])
            && letters.Buttons.Select(entry => entry.Key).SequenceEqual(defaults.Buttons.Select(entry => entry.Key)));
        True(BigBoxNavigation.ReadMap(Path.Combine(root, "none.xml"), Path.Combine(root, "none.xml"), nintendoLabels: false, byLetter: true)
            .Buttons.Select(entry => entry.Button).SequenceEqual([0, 1, 9, 10]));
        var xbox = BigBoxNavigation.ReadMap(Path.Combine(root, "none.xml"), Path.Combine(root, "none.xml"), nintendoLabels: false);
        True(xbox.Buttons[0] == (0, 0x0Du) && xbox.Buttons[1] == (1, 0x1Bu));

        var settings = Path.Combine(root, "BigBoxSettings.xml");
        var bindings = Path.Combine(root, "InputBindings.xml");
        File.WriteAllText(settings, "<LaunchBox><BigBoxSettings><KeyboardSelect>18</KeyboardSelect><KeyboardPageUp>0</KeyboardPageUp></BigBoxSettings></LaunchBox>");
        File.WriteAllText(bindings, """
            <LaunchBox>
              <InputBinding><InputAction>BigBoxSelect</InputAction><ControllerHoldBinding>None</ControllerHoldBinding><ControllerBinding>Button3</ControllerBinding></InputBinding>
              <InputBinding><InputAction>BigBoxBack</InputAction><ControllerHoldBinding>Button7</ControllerHoldBinding><ControllerBinding>Button2</ControllerBinding></InputBinding>
              <InputBinding><InputAction>BigBoxPageDown</InputAction><ControllerHoldBinding>None</ControllerHoldBinding><ControllerBinding>Button7</ControllerBinding></InputBinding>
            </LaunchBox>
            """);
        var custom = BigBoxNavigation.ReadMap(settings, bindings, nintendoLabels: true);
        // Select on the left button sends Space; held combos, Select itself and disabled keys are skipped.
        True(custom.Buttons.SequenceEqual(new[] { (3, 0x20u) }));
        File.WriteAllText(settings, "<LaunchBox>");
        True(BigBoxNavigation.ReadMap(settings, bindings, true).Up == 0x26);

        // LaunchBox's Pause Screen follows LaunchBoxSelect/LaunchBoxBack and default keys.
        File.WriteAllText(bindings, """
            <LaunchBox>
              <InputBinding><InputAction>LaunchBoxSelect</InputAction><ControllerHoldBinding>None</ControllerHoldBinding><ControllerBinding>Button4</ControllerBinding></InputBinding>
              <InputBinding><InputAction>BigBoxSelect</InputAction><ControllerHoldBinding>None</ControllerHoldBinding><ControllerBinding>Button3</ControllerBinding></InputBinding>
            </LaunchBox>
            """);
        var launchBox = BigBoxNavigation.ReadMap(Path.Combine(root, "none.xml"), bindings, nintendoLabels: false, "LaunchBox");
        True(launchBox.Buttons.SequenceEqual(new[] { (3, 0x0Du), (1, 0x1Bu), (9, 0x21u), (10, 0x22u) }));

        var repeater = new NavigationRepeater(defaults);
        static SdlPadState Pad(params int[] buttons) => new(buttons.Sum(b => 1 << b), 0, 0);
        True(repeater.Update(Pad(1), 0).Count == 0);                       // held when watching starts
        True(repeater.Update(Pad(), 10).Count == 0);
        True(repeater.Update(Pad(1), 20).SequenceEqual(new[] { 0x0Du }));
        True(repeater.Update(Pad(1), 2000).Count == 0);                    // buttons do not repeat
        True(repeater.Update(Pad(BigBoxNavigation.SdlDown), 2010).SequenceEqual(new[] { 0x28u }));
        True(repeater.Update(Pad(BigBoxNavigation.SdlDown), 2010 + NavigationRepeater.RepeatDelay - 1).Count == 0);
        True(repeater.Update(Pad(BigBoxNavigation.SdlDown), 2010 + NavigationRepeater.RepeatDelay).SequenceEqual(new[] { 0x28u }));
        True(repeater.Update(Pad(BigBoxNavigation.SdlDown), 2010 + NavigationRepeater.RepeatDelay + NavigationRepeater.RepeatInterval).Count == 1);
        True(repeater.Update(new SdlPadState(0, 0, short.MinValue), 3000).SequenceEqual(new[] { 0x26u })); // left stick up
        True(repeater.Update(new SdlPadState(0, short.MaxValue, 0), 3010).SequenceEqual(new[] { 0x27u }));
        True(repeater.Update(Pad(FrontendKeys.SdlBackButton, 0), 3020).Count == 0); // Select chords belong to hotkeys
        True(repeater.Update(Pad(0), 3030).Count == 0);                             // released Select does not leak
        True(repeater.Update(Pad(), 3040).Count == 0);
        True(repeater.Update(Pad(0, 9), 3050).SequenceEqual(new[] { 0x1Bu, 0x21u }));
        True(BigBoxNavigation.SdlButton(8, true) == 6 && BigBoxNavigation.SdlButton(11, true) == -1);
    }),
    ("RetroArch grants one credit on a solo Select release and consumes chords", () =>
    {
        const ushort select = 0x0020, south = 0x1000, east = 0x2000, start = 0x0010;
        var tap = new ArcadeCoinTap();
        True(!tap.Update(select)); // A game can gain focus while Select is held.
        True(!tap.Update(0));
        True(!tap.Update(select));
        True(!tap.Update(select));
        True(tap.Update(0));
        True(!tap.Update(0));

        foreach (var shortcut in new[] { south, east, start })
        {
            True(!tap.Update(select));
            True(!tap.Update((ushort)(select | shortcut)));
            True(!tap.Update(select)); // Releasing the second button first still consumes Select.
            True(!tap.Update(0));
            True(!tap.Update((ushort)(select | shortcut)));
            True(!tap.Update(shortcut)); // So does releasing Select first.
            True(!tap.Update(0));
        }

        True(!tap.Update(select));
        True(!tap.Update(select, triggerPressed: true));
        True(!tap.Update(0));
        True(!tap.Update(select));
        tap.Reset();
        True(!tap.Update(0));
        True(!tap.Update(select));
        True(tap.Update(0));
    }),
    ("RetroArch uses the release-only coin binding only when the host can observe the pad", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "retroarch-coin")).FullName;
        var settings = Path.Combine(root, "unified-emulator-setup.json");
        var overlay = Path.Combine(root, LaunchPreparation.OverlayName);
        File.WriteAllText(settings, """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroBatHotkeys":true,"RetroArchCoinOnSelectRelease":true}""");
        var watchedSlot = -1;
        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [3, 1],
            observeRetroArchCoin: slot => watchedSlot = slot));
        var lines = File.ReadAllLines(overlay);
        True(watchedSlot == 1);
        True(lines.Contains("input_player1_select_btn = \"nul\""));
        True(lines.Contains("input_player1_select = \"f13\""));
        True(lines.Contains("input_enable_hotkey_btn = \"7\""));
        True(lines.Contains("input_hotkey_block_delay = \"0\""));
        True(lines.Contains("input_menu_toggle_btn = \"0\""));

        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [1]));
        True(File.ReadAllLines(overlay).Contains("input_player1_select_btn = \"7\""));
        True(!File.ReadAllText(overlay).Contains("input_hotkey_block_delay"));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [],
            observeRetroArchCoin: _ => throw new Exception("No pad to observe")));
    }),
    ("Generic XInput selects the same physical layout for every emulator and preserves hotkeys", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "generic-xinput")).FullName;
        const string settings = """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true}""";
        foreach (var name in new[] { "unified-emulator-setup.json", "unified-emulator-setup.pcsx2.json", "unified-emulator-setup.dolphin-wii.json" })
            File.WriteAllText(Path.Combine(root, name), settings);

        var retroBase = Path.Combine(root, "retroarch.cfg");
        const string retroHotkeys = "input_joypad_driver = \"xinput\"\ninput_enable_hotkey_btn = \"7\"\ninput_menu_toggle_btn = \"3\"\ninput_exit_emulator_btn = \"6\"\n";
        File.WriteAllText(retroBase, retroHotkeys);
        var retroOverlay = Path.Combine(root, LaunchPreparation.OverlayName);
        var pcsx2Dir = Directory.CreateDirectory(Path.Combine(root, "pcsx2-data", "PCSX2", "inputprofiles")).FullName;
        var pcsx2Profile = Path.Combine(pcsx2Dir, Pcsx2Profile.FileName);
        const string pcsx2Hotkeys = "[Pad]\r\nUseProfileHotkeyBindings = true\r\n[Hotkeys]\r\nOpenPauseMenu = Keyboard/F1\r\nShutdownVM = Keyboard/Escape\r\n[Pad2]\r\nType = None\r\n";
        File.WriteAllText(pcsx2Profile, "[Pad1]\r\nType = DualShock2\r\nCross = SDL-0/FaceSouth\r\nAxisScale = 1.25\r\n" + pcsx2Hotkeys);
        var dolphinDir = Directory.CreateDirectory(Path.Combine(root, "dolphin-wii-user", "Config")).FullName;
        var dolphinProfile = Path.Combine(dolphinDir, "WiimoteNew.ini");
        var dolphinHotkeys = Path.Combine(dolphinDir, "Hotkeys.ini");
        const string dolphinHotkeyConfig = "[Hotkeys]\nKeys/Stop = Escape\nKeys/Pause = F1\n";
        File.WriteAllText(dolphinHotkeys, dolphinHotkeyConfig);

        int[] slots = [3, 1];
        foreach (var executable in new[] { "retroarch.exe", "pcsx2-qt.exe", "Dolphin.exe" })
            True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => slots));

        var retro = File.ReadAllText(retroOverlay);
        True(retro.Contains("input_player1_joypad_index = \"1\"") && retro.Contains("input_player1_b_btn = \"0\""));
        True(retro.Contains("input_player1_select_btn = \"7\"") && retro.Contains("input_player1_up_btn = \"h0up\""));
        True(retro.Contains("input_player1_l_y_minus_axis = \"+1\"") && !retro.Contains("hotkey"));
        var ps2 = File.ReadAllText(pcsx2Profile);
        True(ps2.Contains("Cross = XInput-1/A\r\n") && ps2.Contains("LUp = XInput-1/-LeftY\r\n"));
        True(ps2.Contains("L2 = XInput-1/+LeftTrigger\r\n") && ps2.Contains("AxisScale = 1.25\r\n"));
        True(ps2.EndsWith(pcsx2Hotkeys) && !ps2.Contains("SDL-0/FaceSouth"));
        var wii = File.ReadAllText(dolphinProfile);
        True(wii.Contains("Device = XInput/1/Gamepad") && wii.Contains("Buttons/A = `Button A`"));
        True(wii.Contains("Nunchuk/Stick/Up = `Left Y+`"));

        File.Move(Path.Combine(root, "unified-emulator-setup.dolphin-wii.json"), Path.Combine(root, "unified-emulator-setup.dolphin.json"));
        True(LaunchPreparation.TryPrepare(root, emulatorId, "Dolphin.exe", readSlots: () => [2]));
        var gc = File.ReadAllText(Path.Combine(root, "dolphin-user", "Config", "GCPadNew.ini"));
        True(gc.Contains("Device = XInput/2/Gamepad") && gc.Contains("Buttons/A = `Button A`"));
        File.Move(Path.Combine(root, "unified-emulator-setup.dolphin.json"), Path.Combine(root, "unified-emulator-setup.dolphin-wii.json"));

        foreach (var executable in new[] { "retroarch.exe", "pcsx2-qt.exe", "Dolphin.exe" })
            True(!LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => []));
        True(!File.ReadAllText(retroOverlay).Contains("joypad_index") && File.ReadAllText(retroBase) == retroHotkeys);
        True(!File.ReadAllText(pcsx2Profile).Contains("XInput-1/") && File.ReadAllText(pcsx2Profile).EndsWith(pcsx2Hotkeys));
        True(File.ReadAllText(dolphinProfile).Contains("Device = UnifiedEmulatorSetup/0/Unassigned"));
        True(File.ReadAllText(dolphinHotkeys) == dolphinHotkeyConfig);
    }),
    ("RetroArch opt-in follows the current RetroBat controller hotkeys", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "retrobat-hotkeys")).FullName;
        var settings = Path.Combine(root, "unified-emulator-setup.json");
        var overlay = Path.Combine(root, LaunchPreparation.OverlayName);
        var baseline = Path.Combine(root, "retroarch.cfg");
        const string baseConfig = "video_vsync = \"false\"\ninput_screenshot = \"f8\"\ninput_hotkey_block_delay = \"5\"\nquit_press_twice = \"true\"\n";
        File.WriteAllText(baseline, baseConfig);
        const string optIn = """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroBatHotkeys":true}""";
        File.WriteAllText(settings, optIn);

        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [2]));
        var lines = File.ReadAllLines(overlay);
        foreach (var (key, value) in new (string, string)[]
        {
            ("input_player1_select_btn", "7"), ("input_player1_joypad_index", "2"),
            ("input_enable_hotkey_btn", "7"), ("input_exit_emulator_btn", "nul"),
            ("input_menu_toggle_btn", "0"), ("input_save_state_btn", "2"),
            ("input_load_state_btn", "3"), ("input_screenshot_btn", "9"),
            ("input_pause_toggle_btn", "8"), ("input_rewind_btn", "h0left"),
            ("input_hold_fast_forward_btn", "h0right"), ("input_state_slot_decrease_btn", "h0down"),
            ("input_state_slot_increase_btn", "h0up"), ("input_disk_eject_toggle_btn", "4"),
            ("input_disk_prev_btn", "nul"), ("input_disk_prev_axis", "+4"),
            ("input_disk_next_btn", "nul"), ("input_disk_next_axis", "+5"),
            ("input_ai_service_btn", "5"), ("input_menu_toggle_axis", "nul"),
            ("input_menu_toggle_gamepad_combo", "0"), ("input_quit_gamepad_combo", "0"),
            ("input_reset_btn", "nul"), ("input_reset_axis", "nul"),
            ("input_toggle_fast_forward_btn", "nul"), ("input_toggle_fast_forward_axis", "nul")
        })
            True(lines.Contains($"{key} = \"{value}\""));
        True(lines.Contains("quit_press_twice = \"false\"")); // Esc closes at once, like the held Select + Start
        True(!lines.Any(line => line.StartsWith("input_hotkey_block_delay")
            || line.StartsWith("input_screenshot =") || line.StartsWith("video_")));
        // Other players only get RetroArch's defaults back (undoing a gun game's saved port settings).
        True(lines.Where(line => line.StartsWith("input_player2_")).All(line =>
            line is "input_player2_joypad_index = \"1\"" or "input_player2_mouse_index = \"1\"" || line.EndsWith("= \"nul\"")));

        File.WriteAllText(settings, optIn.Replace("\"RetroBatHotkeys\":true", "\"RetroBatHotkeys\":true,\"RetroArchDirectExit\":true"));
        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [2]));
        True(File.ReadAllLines(overlay).Contains("quit_press_twice = \"false\""));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => []));
        True(!File.ReadAllText(overlay).Contains("input_enable_hotkey"));

        File.WriteAllText(settings, optIn.Replace("\"RetroBatHotkeys\":true", "\"RetroBatHotkeys\":false,\"RetroArchDirectExit\":true"));
        True(LaunchPreparation.TryPrepare(root, emulatorId, "retroarch.exe", readSlots: () => [0]));
        var disabled = File.ReadAllText(overlay);
        True(!disabled.Contains("input_enable_hotkey") && !disabled.Contains("quit_press_twice"));
        True(File.ReadAllText(baseline) == baseConfig);
    }),
    ("PCSX2 switches RetroBat shortcuts with the XInput slot and keeps keyboard and profile settings", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "pcsx2-hotkeys")).FullName;
        var data = Directory.CreateDirectory(Path.Combine(root, "pcsx2-data", "PCSX2", "inputprofiles")).FullName;
        var output = Path.Combine(data, Pcsx2Profile.FileName);
        var source = Path.Combine(data, "UnifiedEmulatorSetup.base.ini");
        var settings = Path.Combine(root, "unified-emulator-setup.pcsx2.json");
        const string optIn = """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroBatHotkeys":true}""";
        File.WriteAllText(settings, optIn);
        const string baseline = """
            [Pad]
            UseProfileHotkeyBindings = false
            [Hotkeys]
            OpenPauseMenu = Keyboard/Escape
            OpenPauseMenu = Keyboard/F1
            Screenshot = Keyboard/F8
            ToggleFullscreen = Keyboard/Alt & Keyboard/Return
            [Pad1]
            AxisScale = 1.25
            [Pad2]
            Type = None
            """;
        File.WriteAllText(source, baseline);

        True(LaunchPreparation.TryPrepare(root, emulatorId, "pcsx2-qt.exe", readSlots: () => [3, 1]));
        var initial = File.ReadAllText(output);
        var lines = File.ReadAllLines(output);
        foreach (var expected in new[]
        {
            "Cross = XInput-1/A", "UseProfileHotkeyBindings = true", "OpenPauseMenu = XInput-1/Back & XInput-1/A",
            "SaveStateToSlot = XInput-1/Back & XInput-1/X",
            "LoadStateFromSlot = XInput-1/Back & XInput-1/Y", "Screenshot = XInput-1/Back & XInput-1/RightStick",
            "NextSaveStateSlot = XInput-1/Back & XInput-1/DPadUp", "PreviousSaveStateSlot = XInput-1/Back & XInput-1/DPadDown",
            "HoldTurbo = XInput-1/Back & XInput-1/DPadRight", "ToggleSlowMotion = XInput-1/Back & XInput-1/DPadLeft",
            "TogglePause = XInput-1/Back & XInput-1/LeftStick", "OpenPauseMenu = Keyboard/Escape",
            "OpenPauseMenu = Keyboard/F1", "Screenshot = Keyboard/F8", "ToggleFullscreen = Keyboard/Alt & Keyboard/Return",
            "AxisScale = 1.25", "[Pad2]"
        })
            True(lines.Count(line => line == expected) == 1);
        True(LaunchPreparation.TryPrepare(root, emulatorId, "pcsx2-qt.exe", readSlots: () => [1]));
        True(File.ReadAllText(output) == initial);
        True(LaunchPreparation.TryPrepare(root, emulatorId, "pcsx2-qt.exe", readSlots: () => [3]));
        var reassigned = File.ReadAllText(output);
        True(!reassigned.Contains("XInput-1/") && reassigned.Contains("OpenPauseMenu = XInput-3/Back & XInput-3/A"));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, "pcsx2-qt.exe", readSlots: () => []));
        var noPad = File.ReadAllText(output);
        True(!noPad.Contains("XInput-") && noPad.Contains("UseProfileHotkeyBindings = false"));
        True(noPad.Contains("OpenPauseMenu = Keyboard/Escape") && noPad.Contains("OpenPauseMenu = Keyboard/F1"));
        File.WriteAllText(settings, optIn.Replace("\"RetroBatHotkeys\":true", "\"RetroBatHotkeys\":false"));
        True(LaunchPreparation.TryPrepare(root, emulatorId, "pcsx2-qt.exe", readSlots: () => [0]));
        var optedOut = File.ReadAllText(output);
        True(optedOut.Contains("Cross = XInput-0/A") && !optedOut.Contains("ShutdownVM = XInput-0/"));
        True(File.ReadAllText(source) == baseline);
    }),
    ("Dolphin opt-in adds device-qualified hotkeys without changing keyboard or the other console", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-hotkeys")).FullName;
        const string gcId = "gc";
        const string wiiId = "wii";
        var gc = Directory.CreateDirectory(Path.Combine(root, "dolphin-user", "Config")).FullName;
        var wii = Directory.CreateDirectory(Path.Combine(root, "dolphin-wii-user", "Config")).FullName;
        var gcBase = Path.Combine(gc, "Hotkeys.base.ini");
        var wiiBase = Path.Combine(wii, "Hotkeys.base.ini");
        var gcOutput = Path.Combine(gc, "Hotkeys.ini");
        var wiiOutput = Path.Combine(wii, "Hotkeys.ini");
        var wiiSettings = Path.Combine(root, "unified-emulator-setup.dolphin-wii.json");
        const string optIn = """{"Enabled":true,"EmulatorId":"gc","GenericXInput":true,"RetroBatHotkeys":true}""";
        File.WriteAllText(Path.Combine(root, "unified-emulator-setup.dolphin.json"), optIn);
        File.WriteAllText(wiiSettings, optIn.Replace("\"gc\"", "\"wii\""));
        const string baseline = "[Hotkeys]\nDevice = DInput/0/Keyboard Mouse\nGeneral/Toggle Pause = F10\nGeneral/Exit = Escape\nGeneral/Open = @(Ctrl+O)\n[Other]\nValue = 42\n";
        File.WriteAllText(gcBase, baseline);
        File.WriteAllText(wiiBase, baseline.Replace("F10", "F11"));

        True(LaunchPreparation.TryPrepare(root, gcId, "Dolphin.exe", readSlots: () => [2]));
        True(!File.Exists(wiiOutput));
        var mapped = File.ReadAllText(gcOutput);
        foreach (var expected in new[]
        {
            "Device = DInput/0/Keyboard Mouse", "General/Open = @(Ctrl+O)", "Value = 42",
            "General/Toggle Pause = (F10) | (`XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Button A`)",
            "General/Exit = Escape",
            "Save State/Save to Selected Slot = `XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Button X`",
            "Load State/Load from Selected Slot = `XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Button Y`",
            "General/Take Screenshot = `XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Thumb R`",
            "General/Eject Disc = `XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Shoulder L`",
            "General/Change Disc = `XInput/2/Gamepad:Back` & `XInput/2/Gamepad:Trigger L`"
        })
            True(File.ReadAllLines(gcOutput).Contains(expected));
        True(mapped.EndsWith("[Other]\nValue = 42\n") && !mapped.Contains(":Button B`"));
        True(LaunchPreparation.TryPrepare(root, wiiId, "Dolphin.exe", readSlots: () => [3]));
        True(File.ReadAllText(gcOutput) == mapped);
        True(File.ReadAllText(wiiOutput).Contains("General/Toggle Pause = (F11) | (`XInput/3/Gamepad:Back`"));
        True(LaunchPreparation.TryPrepare(root, wiiId, "Dolphin.exe", readSlots: () => [0]));
        True(!File.ReadAllText(wiiOutput).Contains("XInput/3/"));
        True(!LaunchPreparation.TryPrepare(root, wiiId, "Dolphin.exe", readSlots: () => []));
        True(File.ReadAllText(wiiOutput) == File.ReadAllText(wiiBase));
        File.WriteAllText(wiiSettings, optIn.Replace("\"gc\"", "\"wii\"").Replace("\"RetroBatHotkeys\":true", "\"RetroBatHotkeys\":false"));
        True(LaunchPreparation.TryPrepare(root, wiiId, "Dolphin.exe", readSlots: () => [0]));
        True(File.ReadAllText(wiiOutput) == File.ReadAllText(wiiBase));
        True(File.ReadAllText(gcBase) == baseline && File.ReadAllText(gcOutput) == mapped);

        var gcPad = Path.Combine(gc, "GCPadNew.ini");
        var originalPad = File.ReadAllText(gcPad);
        File.Delete(gcOutput);
        Directory.CreateDirectory(gcOutput);
        try
        {
            LaunchPreparation.TryPrepare(root, gcId, "Dolphin.exe", readSlots: () => [3]);
            throw new InvalidOperationException("Expected the hotkey output path to reject the write.");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        True(File.ReadAllText(gcPad) == originalPad);
    }),
    ("Supermodel generates an isolated input config with RetroArch's pad buttons and keys", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "supermodel")).FullName;
        var data = Directory.CreateDirectory(Path.Combine(root, "supermodel-data", "Config")).FullName;
        var executable = Path.Combine(root, "supermodel-data", "supermodel.exe");
        var settings = Path.Combine(root, "unified-emulator-setup.supermodel.json");
        const string optIn = """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroBatHotkeys":true}""";
        File.WriteAllText(settings, optIn);
        const string baseline = "; preferences\r\n[ Global ]\r\nFullScreen = 1\r\nInputCoin1 = \"KEY_7,JOY2_BUTTON9\"\r\nInputUIExit = \"KEY_Q\"\r\n[daytona2]\r\nForceFeedback = 1\r\n";
        var source = Path.Combine(data, "Supermodel.base.ini");
        var output = Path.Combine(data, "Supermodel.ini");
        File.WriteAllText(source, baseline);

        True(!LaunchPreparation.TryPrepare(root, emulatorId, Path.Combine(root, "supermodel.exe"), readSlots: () => [0]));
        True(!File.Exists(output));
        var observed = 0;
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0],
            observeSupermodelHotkeys: () => observed++));
        True(observed == 1);
        var mapped = File.ReadAllText(output);
        foreach (var expected in new[]
        {
            "InputCoin1 = \"KEY_RIGHTSHIFT,KEY_F13\"",
            "InputStart1 = \"KEY_RETURN,JOY1_BUTTON8+!JOY1_BUTTON7\"",
            "InputJoyLeft = \"KEY_LEFT,JOY1_XAXIS_NEG,JOY1_POV1_LEFT\"",
            "InputSteering = \"JOY1_XAXIS\"", "InputSteeringLeft = \"KEY_LEFT\"", "InputSteeringRight = \"KEY_RIGHT\"",
            "InputAccelerator = \"KEY_UP,JOY1_RZAXIS_POS\"",
            "InputBrake = \"KEY_DOWN,JOY1_ZAXIS_POS\"",
            "InputPunch = \"KEY_A,JOY1_BUTTON3\"", "InputKick = \"KEY_Z,JOY1_BUTTON1\"",
            "InputServiceA = \"KEY_9\"", "InputTestA = \"KEY_0\"",
            "InputUIExit = \"KEY_Q\""
        })
            True(mapped.Contains(expected + "\r\n"));
        True(mapped.Contains("FullScreen = 1\r\n") && mapped.EndsWith("[daytona2]\r\nForceFeedback = 1\r\n"));
        True(!mapped.Contains("JOY2_BUTTON9") && !mapped.Contains("KEY_7") && !mapped.Contains("InputUIPause"));
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0],
            observeSupermodelHotkeys: () => observed++));
        True(File.ReadAllText(output) == mapped);
        True(observed == 2);
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0]));
        True(File.ReadAllText(output).Contains("InputCoin1 = \"KEY_RIGHTSHIFT,JOY1_BUTTON7\""));
        // Without an XInput pad the keys are the same and there are no pad bindings (no hotkeys to watch for).
        True(!LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [],
            observeSupermodelHotkeys: () => throw new Exception("No slot to observe")));
        True(File.ReadAllText(output).Contains("InputCoin1 = \"KEY_RIGHTSHIFT\"\r\n") && File.ReadAllText(source) == baseline);
        // Supermodel's XInput numbers connected pads from JOY1, so any slot works.
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [2]));
        True(File.ReadAllText(output).Contains("InputSystem = xinput\r\n") && File.ReadAllText(output).Contains("InputGearShift1 = \"KEY_I,JOY1_RYAXIS_NEG\"\r\n"));
        File.WriteAllText(settings, optIn.Replace("\"RetroBatHotkeys\":true", "\"RetroBatHotkeys\":false"));
        File.WriteAllText(source, baseline.Replace("[ Global ]\r\n", ""));
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0]));
        var withoutHotkeys = File.ReadAllText(output);
        True(withoutHotkeys.Contains("InputCoin1 = \"KEY_RIGHTSHIFT,JOY1_BUTTON7\"\r\n"));
        True(withoutHotkeys.Contains("InputUIExit = \"KEY_Q\"\r\n") && !withoutHotkeys.Contains("InputUIPause"));
        True(withoutHotkeys.EndsWith("[daytona2]\r\nForceFeedback = 1\r\n"));
    }),
    ("Supermodel anywhere maps every Model 3 control in its own Supermodel.ini and keeps the original once", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "supermodel-auto")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "Emulators", "Supermodel")).FullName;
        var config = Directory.CreateDirectory(Path.Combine(emulator, "Config")).FullName;
        var executable = Path.Combine(emulator, "Supermodel.exe");
        var ini = Path.Combine(config, "Supermodel.ini");
        const string original = "[ Global ]\r\nInputSystem = dinput\r\nFullScreen = 1\r\nInputGearShift1 = \"KEY_Q,JOY1_BUTTON5\"\r\nInputGunX = \"MOUSE_XAXIS\"\r\nInputAnalogJoyTrigger = \"KEY_A,MOUSE_LEFT_BUTTON\"\r\n[ srally2 ]\r\nForceFeedback = 1\r\n";
        File.WriteAllText(ini, original);

        // Without a pad the keyboard is set up all the same.
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => []));
        True(File.ReadAllText(ini).Contains("InputGearShift1 = \"KEY_I\"\r\n") && File.ReadAllText(ini + ".original") == original);
        var observed = 0;
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [1], observeSupermodelHotkeys: () => observed++));
        True(observed == 1);
        var mapped = File.ReadAllText(ini);
        foreach (var expected in new[]
        {
            "InputSystem = xinput", "FullScreen = 1", "InputGearShift1 = \"KEY_I,JOY1_RYAXIS_NEG\"",
            "InputGunX = \"JOY1_XAXIS,MOUSE_XAXIS\"", "InputAccelerator = \"KEY_UP,JOY1_RZAXIS_POS\"", "InputBrake = \"KEY_DOWN,JOY1_ZAXIS_POS\"",
            "InputTwinJoyShot1 = \"KEY_E,JOY1_ZAXIS_POS\"", "InputCoin1 = \"KEY_RIGHTSHIFT,KEY_F13\"",
            "InputAnalogJoyTrigger = \"KEY_R,KEY_A,JOY1_RZAXIS_POS,JOY1_BUTTON3,MOUSE_LEFT_BUTTON\"",
            "InputAnalogJoyY = \"JOY1_YAXIS_INV,MOUSE_YAXIS\""
        })
            True(mapped.Contains(expected + "\r\n"));
        True(mapped.EndsWith("[ srally2 ]\r\nForceFeedback = 1\r\n"));
        True(File.ReadAllText(ini + ".original") == original);
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], observeSupermodelHotkeys: () => observed++));
        True(File.ReadAllText(ini) == mapped);
        File.WriteAllText(Path.Combine(root, "unified-emulator-setup.supermodel.json"), """{"Enabled":false}""");
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0]));
    }),
    ("Supermodel has the plugin's keys and follows each game's own control changes", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "supermodel-keys")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "keys", "Supermodel")).FullName;
        var config = Directory.CreateDirectory(Path.Combine(emulator, "Config")).FullName;
        var executable = Path.Combine(emulator, "supermodel.exe");
        var ini = Path.Combine(config, "Supermodel.ini");
        File.WriteAllText(ini, "; InputJoyUp = \"JOY1_UP\" in a comment\n[ Global ]\nInputStart1 = \"KEY_RETURN,JOY1_BUTTON8\"\n"
            + "InputGunX = \"MOUSE_XAXIS,JOY1_XAXIS\"\n[ daytona2 ]\nInputJoyUp = \"JOY1_UP\"\n");
        GameControls.WriteAll(Path.Combine(root, GameControls.FileName), new Dictionary<string, Dictionary<string, string>>
        {
            [GameControls.Key(GameControls.Supermodel, "SCUD")] = new() { ["r2_axis"] = "r_y", ["b"] = "x" }
        });

        var scud = GameControls.For(root, executable, @"Games\scud.zip");
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "scud.zip", controls: scud));
        var mapped = File.ReadAllText(ini);
        foreach (var expected in new[]
        {
            "InputStart1 = \"KEY_RETURN,JOY1_BUTTON8\"", "InputKick = \"KEY_S,JOY1_BUTTON4\"", "InputVR2 = \"KEY_S,JOY1_BUTTON4\"",
            "InputAccelerator = \"JOY1_RYAXIS\"", "InputGunX = \"JOY1_XAXIS,MOUSE_XAXIS\"", "InputSteeringLeft = \"KEY_LEFT\""
        })
            True(mapped.Contains(expected + "\n"));
        True(mapped.StartsWith("; InputJoyUp = \"JOY1_UP\" in a comment\n") && mapped.EndsWith("[ daytona2 ]\nInputJoyUp = \"JOY1_UP\"\n"));

        // Another game has no changes: the plugin's keys, the pedals on Up/Down.
        File.WriteAllText(Path.Combine(root, KeyboardKeys.FileName), """{"select":"num5"}""");
        var rally = GameControls.For(root, executable, "srally2.zip");
        True(rally.Remap.Count == 0 && rally.Keyboard["select"] == "num5");
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "srally2.zip", controls: rally));
        True(File.ReadAllText(ini).Contains("InputKick = \"KEY_Z,JOY1_BUTTON1\"\n") && File.ReadAllText(ini).Contains("InputAccelerator = \"KEY_UP,JOY1_RZAXIS_POS\"\n")
            && File.ReadAllText(ini).Contains("InputCoin1 = \"KEY_5,"));

        // The game's controls come from Games.xml; a clone without a list takes its parent's.
        const string games = "<games><game name=\"scud\"><identity/><inputs><input type=\"common\" /><input type=\"vehicle\" />"
            + "<input type=\"vr4\" /></inputs></game><game name=\"scudplus\" parent=\"scud\"><identity/></game></games>";
        var controls = SupermodelProfile.Controls(games, "SCUDPLUS");
        True(controls.Count == 9 && controls.Any(c => c.Id == "r2_axis" && c.Names.SequenceEqual(["Accelerator"]))
            && controls.Any(c => c.Id == "l_x" && c.Names.SequenceEqual(["Steering"])) && controls.Any(c => c.Id == "b" && c.Names.SequenceEqual(["VR2"])));
        True(SupermodelProfile.Controls(games, "unknown").Count == 0);
    }),
    ("Known issues tell about Daytona USA 2's Link ID until its test menu has been saved", () =>
    {
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "known-issues", "Supermodel")).FullName;
        var nvram = Directory.CreateDirectory(Path.Combine(emulator, "NVRAM")).FullName;
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "known-issues", "plugin")).FullName;
        var executable = Path.Combine(emulator, "supermodel.exe");
        True(KnownIssues.Check(executable, @"Games\daytona2.zip").Count == 0); // not a Supermodel folder
        Directory.CreateDirectory(Path.Combine(emulator, "Config"));
        File.WriteAllText(Path.Combine(emulator, "Config", "Supermodel.ini"), "[ Global ]\r\nInputTestA = \"KEY_6,JOY1_BUTTON9\"\r\n");

        var missing = KnownIssues.Check(executable, @"Games\Sega Model 3\daytona2.zip");
        True(missing is [{ Key: "IssueDaytona2LinkId", Values: ["6"] }]);
        True(KnownIssues.Check(executable, @"Games\srally2.zip").Count == 0);
        // Limits nothing fixes are noted for their games, and every one has its text.
        True(KnownIssues.Check(executable, "lamachin.zip") is [{ Key: "LimitLaMachineguns" }]
            && KnownIssues.Check(executable, "bassdx.zip") is [{ Key: "LimitBassReel" }]
            && KnownIssues.Limits.All(key => Texts.For("pt")[key] != Texts.For("en")[key] && Texts.For("de")[key] != Texts.For("en")[key]));

        static byte[] Mark() => "M3\0\0SE\0\0GA"u8.ToArray();
        var factory = new byte[0x200];
        Mark().CopyTo(factory, 0x40);
        File.WriteAllBytes(Path.Combine(nvram, "dayto2pe.nv"), factory);
        True(KnownIssues.Check(executable, "dayto2pe.zip").Count == 1);
        var saved = (byte[])factory.Clone();
        Mark().CopyTo(saved, 0x60);
        File.WriteAllBytes(Path.Combine(nvram, "dayto2pe.nv"), saved);
        True(KnownIssues.Check(executable, "dayto2pe.zip").Count == 0);

        var text = Texts.For("pt").Format(missing[0].Key, missing[0].Values.Cast<object>().ToArray());
        True(text.Contains("tecla 6") && text.Contains("Link ID"));
        KnownIssues.Remember(plugin, "Daytona USA 2", text, new DateTime(2026, 12, 3, 14, 0, 0));
        KnownIssues.Remember(plugin, "Daytona USA 2", text, new DateTime(2026, 12, 3, 15, 0, 0));
        var recent = KnownIssues.Recent(plugin);
        True(recent.Count == 1 && recent[0].When.Hour == 15 && recent[0].Text == text);
        // A notice says which emulator it is about, for that emulator's page; older files have none.
        True(recent[0].Emulator is null);
        KnownIssues.Remember(plugin, "Daytona USA 2", text, new DateTime(2026, 12, 3, 16, 0, 0), GameControls.Supermodel);
        True(KnownIssues.Recent(plugin) is [{ Emulator: GameControls.Supermodel, When.Hour: 16 }]);
        File.WriteAllText(Path.Combine(plugin, KnownIssues.FileName), """[{"When":"2026-12-03T14:00:00","Game":"Old","Text":"old"}]""");
        True(KnownIssues.Recent(plugin) is [{ Game: "Old", Emulator: null }]);
        // The problems no setting fixes: Supermodel's on its page, the pad's own on Diagnostics.
        True(KnownIssues.LimitsFor(GameControls.Supermodel).SequenceEqual(["LimitLaMachineguns", "LimitBassReel"])
            && KnownIssues.LimitsFor(null).SequenceEqual(["LimitSwitchLeds"]) && KnownIssues.LimitsFor(GameControls.Dolphin).Count == 0);
    }),
    ("RetroArch's 3D cores get their resolution per platform: the screen's, or native under a CRT shader", () =>
    {
        // Automatic: the screen's size without a shader, native with one; a choice wins.
        True(RetroArchResolution.UseScreen(null, false) && !RetroArchResolution.UseScreen(null, true)
            && RetroArchResolution.UseScreen(RetroArchResolution.Screen, true) && !RetroArchResolution.UseScreen(RetroArchResolution.Native, false));
        True(RetroArchResolution.Supports("mupen64plus_next") && RetroArchResolution.Supports("swanstation") && RetroArchResolution.Supports("ppsspp")
            && RetroArchResolution.Supports("desmume") && RetroArchResolution.Supports("flycast") && RetroArchResolution.Supports("fbneo")
            && !RetroArchResolution.Supports("yabause") && !RetroArchResolution.Supports("snes9x"));
        string Values(string core, bool screen, int height) =>
            string.Join("; ", RetroArchResolution.Values(core, screen, height * 16 / 9, height).Select(entry => entry.Key + "=" + entry.Value));
        True(Values("mupen64plus_next", true, 1080) == "mupen64plus-43screensize=1440x1080; mupen64plus-EnableNativeResFactor=0; mupen64plus-parallel-rdp-upscaling=4x");
        True(Values("mupen64plus_next", true, 2160) == "mupen64plus-43screensize=2880x2160; mupen64plus-EnableNativeResFactor=0; mupen64plus-parallel-rdp-upscaling=8x");
        True(Values("mupen64plus_next", false, 1080) == "mupen64plus-43screensize=320x240; mupen64plus-EnableNativeResFactor=0; mupen64plus-parallel-rdp-upscaling=1x");
        True(Values("swanstation", true, 1080) == "swanstation_GPU_ResolutionScale=5" && Values("swanstation", true, 2160) == "swanstation_GPU_ResolutionScale=9"
            && Values("swanstation", true, 720) == "swanstation_GPU_ResolutionScale=3" && Values("swanstation", false, 1080) == "swanstation_GPU_ResolutionScale=1");
        True(Values("ppsspp", true, 1080) == "ppsspp_internal_resolution=1920x1088" && Values("ppsspp", false, 1080) == "ppsspp_internal_resolution=480x272");
        True(Values("desmume", true, 1080) == "desmume_internal_resolution=512x384" && Values("desmume", true, 2160) == "desmume_internal_resolution=1280x960");
        True(Values("flycast", true, 1080) == "reicast_internal_resolution=1440x1080" && Values("flycast", false, 1080) == "reicast_internal_resolution=640x480");
        True(Values("snes9x", true, 1080) == "");

        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-resolution")).FullName;
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        File.WriteAllText(cfg, "video_scale_integer = \"false\"\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "mupen64plus_next_libretro.info"), "corename = \"Mupen64Plus-Next\"\n");
        File.WriteAllText(Path.Combine(retroArch, "info", "fbneo_libretro.info"), "corename = \"FinalBurn Neo\"\n");
        var n64 = Path.Combine(retroArch, "cores", "mupen64plus_next_libretro.dll");
        var options = Path.Combine(retroArch, "config", "Mupen64Plus-Next", "Mupen64Plus-Next.opt");

        // No options file yet: only these lines; then the user's other lines stay.
        True(RetroArchResolution.Prepare(retroArch, n64, "mario", false, null, false, 1920, 1080).Single() == options
            && File.ReadAllText(options).Contains("mupen64plus-43screensize = \"1440x1080\""));
        File.AppendAllText(options, "mupen64plus-rdp-plugin = \"parallel\"\n");
        True(RetroArchResolution.Prepare(retroArch, n64, "mario", false, null, true, 1920, 1080).Count == 1
            && File.ReadAllText(options).Contains("mupen64plus-parallel-rdp-upscaling = \"1x\"") && File.ReadAllText(options).Contains("rdp-plugin = \"parallel\""));
        True(RetroArchResolution.Prepare(retroArch, n64, "mario", false, null, true, 1920, 1080).Count == 0);
        // FBNeo: only the Model 2 games' DIP switch, Original when native.
        var fbneo = Path.Combine(retroArch, "cores", "fbneo_libretro.dll");
        var fbneoOptions = Path.Combine(retroArch, "config", "FinalBurn Neo", "FinalBurn Neo.opt");
        RetroArchResolution.Prepare(retroArch, fbneo, "vf2", false, null, false, 1920, 1080);
        True(File.ReadAllText(fbneoOptions).Contains("fbneo-dipswitch-vf2-Resolution = \"1080p\""));
        RetroArchResolution.Prepare(retroArch, fbneo, "vf2", false, null, true, 1920, 1080);
        True(File.ReadAllText(fbneoOptions).Contains("fbneo-dipswitch-vf2-Resolution = \"Original\""));
        True(RetroArchResolution.Prepare(retroArch, fbneo, "sf2", false, null, false, 1920, 1080).Count == 0);
        // Integer scaling: only when the platform has a choice.
        True(RetroArchResolution.IntegerScale(retroArch, true) == cfg && File.ReadAllText(cfg) == "video_scale_integer = \"true\"\n"
            && RetroArchResolution.IntegerScale(retroArch, true) is null);
        True(!EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchFlycastSharp") && EmulatorOptions.ResolutionKey("retroarch.exe") is null);
    }),
    ("A RetroArch game's own shader wins over its platform's, and goes back to the platform's when cleared", () =>
    {
        var games = new Dictionary<string, string> { [RetroArchVideo.GameShaderKey(@"C:\Roms\PS1\Tekken 3 (Europe).chd")] = "rc/ps1-480.slangp" };
        var platforms = new Dictionary<string, string> { ["Sony Playstation"] = "rc/ps1-240.slangp" };
        True(RetroArchVideo.GameShaderKey(@"D:\x\Tekken 3 (Europe).cue") == "retroarch/tekken 3 (europe)");
        True(RetroArchVideo.ShaderFor(games, @"E:\Roms\Tekken 3 (Europe).chd", platforms, "Sony Playstation") == "rc/ps1-480.slangp");
        True(RetroArchVideo.ShaderFor(games, @"E:\Roms\Crash Bandicoot.chd", platforms, "Sony Playstation") == "rc/ps1-240.slangp");
        True(RetroArchVideo.ShaderFor(games, @"E:\Roms\Crash Bandicoot.chd", platforms, "Nintendo 64") is null);
        True(RetroArchVideo.ShaderFor(new Dictionary<string, string> { ["retroarch/crash"] = "" }, @"E:\crash.chd", platforms, "Sony Playstation") == "rc/ps1-240.slangp");
        True(RetroArchVideo.ShaderFor(games, null, platforms, null) is null);

        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-game-shader")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "video_driver = \"vulkan\"\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "swanstation_libretro.info"), "corename = \"SwanStation\"\n");
        var rc = Directory.CreateDirectory(Path.Combine(retroArch, "shaders", "rc")).FullName;
        File.WriteAllText(Path.Combine(rc, "ps1-480.slangp"), "shaders = 1\n");
        File.WriteAllText(Path.Combine(rc, "ps1-240.slangp"), "shaders = 1\n");
        var core = Path.Combine(retroArch, "cores", "swanstation_libretro.dll");
        var preset = Path.Combine(retroArch, "config", "SwanStation", "SwanStation.slangp");
        RetroArchVideo.Prepare(retroArch, core, null, new Dictionary<string, string>(), false,
            RetroArchVideo.ShaderFor(games, @"E:\Roms\Tekken 3 (Europe).chd", platforms, "Sony Playstation"));
        True(File.ReadAllText(preset).StartsWith(RetroArchVideo.PlatformMark) && File.ReadAllText(preset).Contains("ps1-480.slangp"));
        RetroArchVideo.Prepare(retroArch, core, null, new Dictionary<string, string>(), false,
            RetroArchVideo.ShaderFor(games, @"E:\Roms\Crash Bandicoot.chd", platforms, "Sony Playstation"));
        True(File.ReadAllText(preset).Contains("ps1-240.slangp") && !File.ReadAllText(preset).Contains("ps1-480"));
    }),
    ("A chosen preset whose folder was renamed is found by name; a preset gone for good counts as no choice", () =>
    {
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-moved-shader")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "video_driver = \"vulkan\"\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "genesis_plus_gx_libretro.info"), "corename = \"Genesis Plus GX\"\n");
        var flat = Directory.CreateDirectory(Path.Combine(retroArch, "shaders", "retrocrisis", "1080p Flat")).FullName;
        var fourK = Directory.CreateDirectory(Path.Combine(retroArch, "shaders", "retrocrisis", "4K Flat")).FullName;
        File.WriteAllText(Path.Combine(flat, "RC - Mega Drive.slangp"), "shaders = 1\n");
        File.WriteAllText(Path.Combine(fourK, "RC - Mega Drive.slangp"), "shaders = 1\n");
        // Chosen when the folder was still retro_crisis.
        const string old = "retro_crisis/1080p Flat/RC - Mega Drive.slangp";
        True(RetroArchVideo.FindPreset(retroArch, old, "vulkan") == Path.Combine(flat, "RC - Mega Drive.slangp"));
        True(RetroArchVideo.FindPreset(retroArch, "retrocrisis/4K Flat/RC - Mega Drive.slangp", "vulkan") == Path.Combine(fourK, "RC - Mega Drive.slangp"));
        True(RetroArchVideo.FindPreset(retroArch, "retro_crisis/1080p Flat/Gone.slangp", "vulkan") is null);
        True(RetroArchVideo.FindPreset(retroArch, old, "d3d11") is not null && RetroArchVideo.FindPreset(retroArch, old, "gl") is null);

        var core = Path.Combine(retroArch, "cores", "genesis_plus_gx_libretro.dll");
        var preset = Path.Combine(retroArch, "config", "Genesis Plus GX", "Genesis Plus GX.slangp");
        RetroArchVideo.Prepare(retroArch, core, null, new Dictionary<string, string>(), false, old);
        True(File.ReadAllText(preset).StartsWith(RetroArchVideo.PlatformMark)
            && File.ReadAllText(preset).Contains("retrocrisis/1080p Flat/RC - Mega Drive.slangp"));
        // Another platform's preset left on the core: a missing choice puts back what was there, not keeps it.
        RetroArchVideo.Prepare(retroArch, core, null, new Dictionary<string, string>(), false, "retro_crisis/1080p Flat/Gone.slangp");
        True(!File.Exists(preset));
    }),
    ("PGXP in SwanStation: geometry, texture correction and culling on or off; other options and cores untouched", () =>
    {
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchPgxp" && option.Default && !option.PerGame));
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-pgxp")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "swanstation_libretro.info"), "corename = \"SwanStation\"\n");
        var swan = Path.Combine(retroArch, "cores", "swanstation_libretro.dll");
        var options = Path.Combine(retroArch, "config", "SwanStation", "SwanStation.opt");
        True(RetroArchResolution.Pgxp(retroArch, swan, true) == options);
        var text = File.ReadAllText(options);
        True(text.Contains("swanstation_GPU_PGXPEnable = \"true\"") && text.Contains("swanstation_GPU_PGXPTextureCorrection = \"true\"")
            && text.Contains("swanstation_GPU_PGXPCulling = \"true\"") && !text.Contains("PGXPCPU") && !text.Contains("PGXPDepthBuffer"));
        File.AppendAllText(options, "swanstation_GPU_PGXPCPU = \"true\"\n");
        True(RetroArchResolution.Pgxp(retroArch, swan, true) is null);
        True(RetroArchResolution.Pgxp(retroArch, swan, false) == options);
        text = File.ReadAllText(options);
        True(text.Contains("swanstation_GPU_PGXPEnable = \"false\"") && text.Contains("swanstation_GPU_PGXPCulling = \"false\"")
            && text.Contains("swanstation_GPU_PGXPCPU = \"true\""));
        True(RetroArchResolution.Pgxp(retroArch, Path.Combine(retroArch, "cores", "mupen64plus_next_libretro.dll"), true) is null);
    }),
    ("DOSBox Pure reads the zip's dosbox.conf on or off; a .conf beside the zip, other options and cores untouched", () =>
    {
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchDosConf" && option.Default && !option.PerGame));
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-dos")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "dosbox_pure_libretro.info"), "corename = \"DOSBox-pure\"\n");
        var pure = Path.Combine(retroArch, "cores", "dosbox_pure_libretro.dll");
        var options = Path.Combine(retroArch, "config", "DOSBox-pure", "DOSBox-pure.opt");
        True(RetroArchResolution.DosConf(retroArch, pure, false) is null && !File.Exists(options));
        True(RetroArchResolution.DosConf(retroArch, pure, true) == options && File.ReadAllText(options).Contains("dosbox_pure_conf = \"inside\""));
        File.WriteAllText(options, "dosbox_pure_conf = \"false\"\ndosbox_pure_menu_time = \"99\"\n");
        True(RetroArchResolution.DosConf(retroArch, pure, true) == options);
        True(File.ReadAllText(options) == "dosbox_pure_conf = \"inside\"\ndosbox_pure_menu_time = \"99\"\n");
        True(RetroArchResolution.DosConf(retroArch, pure, true) is null);
        True(RetroArchResolution.DosConf(retroArch, pure, false) == options && File.ReadAllText(options).Contains("dosbox_pure_conf = \"false\""));
        // "outside" (GAME.conf beside GAME.zip) is the player's own choice.
        File.WriteAllText(options, "dosbox_pure_conf = \"outside\"\n");
        True(RetroArchResolution.DosConf(retroArch, pure, true) is null && RetroArchResolution.DosConf(retroArch, pure, false) is null);
        True(RetroArchResolution.DosConf(retroArch, Path.Combine(retroArch, "cores", "swanstation_libretro.dll"), true) is null);
    }),
    ("A DOS game that ends closes RetroArch, for DOSBox Pure only; the player's own choices stay and off puts it back", () =>
    {
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchDosExit" && option.Default && !option.PerGame));
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-dos-exit")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "load_dummy_on_core_shutdown = \"true\"\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "dosbox_pure_libretro.info"), "corename = \"DOSBox-pure\"\n");
        var pure = Path.Combine(retroArch, "cores", "dosbox_pure_libretro.dll");
        var options = Path.Combine(retroArch, "config", "DOSBox-pure", "DOSBox-pure.opt");
        var own = Path.ChangeExtension(options, ".cfg");
        True(RetroArchResolution.DosExit(retroArch, pure, false).Count == 0 && !File.Exists(options) && !File.Exists(own));
        True(RetroArchResolution.DosExit(retroArch, pure, true).SequenceEqual([options, own]));
        True(File.ReadAllText(options).Contains("dosbox_pure_menu_time = \"3\"") && File.ReadAllText(own).Contains("load_dummy_on_core_shutdown = \"false\""));
        True(RetroArchResolution.DosExit(retroArch, pure, true).Count == 0);
        // Off: the core's default again and no file of ours left; lines of the player's in it stay.
        True(RetroArchResolution.DosExit(retroArch, pure, false).SequenceEqual([options, own]) && !File.Exists(own));
        True(File.ReadAllText(options).Contains("dosbox_pure_menu_time = \"99\""));
        File.WriteAllText(own, "video_smooth = \"true\"\n");
        True(RetroArchResolution.DosExit(retroArch, pure, true).Count == 2 && File.ReadAllText(own).Contains("video_smooth = \"true\""));
        True(RetroArchResolution.DosExit(retroArch, pure, false).Count == 2 && File.ReadAllText(own) == "video_smooth = \"true\"\n");
        // Another time chosen in the core stays; "-1" (always the menu) means the player does not want it closed.
        File.WriteAllText(options, "dosbox_pure_menu_time = \"5\"\n");
        True(RetroArchResolution.DosExit(retroArch, pure, true).SequenceEqual([own]) && File.ReadAllText(options).Contains("\"5\""));
        File.WriteAllText(own, "");
        File.WriteAllText(options, "dosbox_pure_menu_time = \"-1\"\n");
        True(RetroArchResolution.DosExit(retroArch, pure, true).Count == 0 && RetroArchResolution.DosExit(retroArch, pure, false).Count == 0);
        True(RetroArchResolution.DosExit(retroArch, Path.Combine(retroArch, "cores", "swanstation_libretro.dll"), true).Count == 0);
        True(File.ReadAllText(Path.Combine(retroArch, "retroarch.cfg")) == "load_dummy_on_core_shutdown = \"true\"\n");
    }),
    ("A DOS zip whose dosbox.conf does not end with exit gets one that does in the game's saves, which are kept; off takes it out", () =>
    {
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-dos-conf")).FullName;
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        File.WriteAllText(cfg, "savefile_directory = \":\\saves\"\nsort_savefiles_enable = \"true\"\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "dosbox_pure_libretro.info"), "corename = \"DOSBox-pure\"\n");
        var pure = Path.Combine(retroArch, "cores", "dosbox_pure_libretro.dll");
        string Zip(string path, params (string Name, string Text)[] entries)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Delete(path);
            using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
            foreach (var (name, text) in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
            return path;
        }
        string Read(string path)
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(path);
            return string.Join("|", zip.Entries.Select(entry => entry.FullName + "=" + new StreamReader(entry.Open()).ReadToEnd()));
        }
        const string Conf = "[dosbox]\r\nmemsize=16\r\n[autoexec]\r\nc:\r\nmuseum\r\n\r\n", Fixed = "[dosbox]\r\nmemsize=16\r\n[autoexec]\r\nc:\r\nmuseum\r\nexit\r\n";
        var game = Zip(Path.Combine(retroArch, "games", "Museum (1994).zip"), ("dosbox.conf", Conf), ("MUSEUM.EXE", "x"));
        var saves = Path.Combine(retroArch, "saves", "DOSBox-pure", "Museum (1994).pure.zip");
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, false) is null && !File.Exists(saves));
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) == saves && Read(saves) == "DOSBOX.CON=" + Fixed);
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) is null);
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, false) == saves && !File.Exists(saves));
        // Saved games stay as they are, folders too.
        Zip(saves, ("MUSEUM/", ""), ("MUSEUM/SAVE.1", "saved"));
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) == saves && Read(saves) == "MUSEUM/=|MUSEUM/SAVE.1=saved|DOSBOX.CON=" + Fixed);
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, false) == saves && Read(saves) == "MUSEUM/=|MUSEUM/SAVE.1=saved");
        True(Directory.GetFiles(Path.GetDirectoryName(saves)!).Length == 1);
        // A long name there (as an unzipped copy could have) is the same file.
        Zip(saves, ("dosbox.conf", Fixed));
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) is null && RetroArchResolution.DosConfExit(retroArch, pure, game, false) == saves && !File.Exists(saves));
        // The player's own dosbox.conf in the saves stays, and so does a saves file that cannot be read.
        Zip(saves, ("dosbox.conf", "mine"));
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) is null && RetroArchResolution.DosConfExit(retroArch, pure, game, false) is null && Read(saves) == "dosbox.conf=mine");
        File.WriteAllText(saves, "not a zip");
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) is null && File.ReadAllText(saves) == "not a zip");
        // Nothing to do: it already ends with exit, has no dosbox.conf, is not a zip, or is another core's.
        foreach (var other in new[] { Zip(Path.Combine(retroArch, "games", "a.zip"), ("dosbox.conf", "[autoexec]\r\nrun\r\n@EXIT\r\n")), Zip(Path.Combine(retroArch, "games", "b.zip"), ("GAME.EXE", "x")),
            Zip(Path.Combine(retroArch, "games", "c.zip"), ("dosbox.conf", "[autoexec]\r\nrun\r\n[cpu]\r\ncycles=auto\r\n")), Path.Combine(retroArch, "games", "missing.zip"), cfg })
            True(RetroArchResolution.DosConfExit(retroArch, pure, other, true) is null);
        File.Delete(saves);
        True(RetroArchResolution.DosConfExit(retroArch, Path.Combine(retroArch, "cores", "rust_dos_libretro.dll"), game, true) is null);
        // Saves kept beside the games, or in a folder per content folder: not touched.
        File.AppendAllText(cfg, "savefiles_in_content_dir = \"true\"\n");
        True(RetroArchResolution.DosConfExit(retroArch, pure, game, true) is null);
    }),
    ("RetroArch's VSync on or off; DOSBox Pure at 60 frames only on a screen slower than DOS's 70, where RetroArch gives VSync up", () =>
    {
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchVSync" && option.Default && !option.PerGame));
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-vsync")).FullName;
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "dosbox_pure_libretro.info"), "corename = \"DOSBox-pure\"\n");
        var pure = Path.Combine(retroArch, "cores", "dosbox_pure_libretro.dll");
        var other = Path.Combine(retroArch, "cores", "swanstation_libretro.dll");
        var options = Path.Combine(retroArch, "config", "DOSBox-pure", "DOSBox-pure.opt");
        Directory.CreateDirectory(Path.GetDirectoryName(options)!);
        // Any core: only retroarch.cfg.
        File.WriteAllText(cfg, "video_refresh_rate = \"60.000000\"\nvideo_vsync = \"false\"\n");
        True(RetroArchResolution.VSync(retroArch, other, true).SequenceEqual([cfg]) && !File.Exists(options));
        True(File.ReadAllText(cfg) == "video_refresh_rate = \"60.000000\"\nvideo_vsync = \"true\"\n");
        True(RetroArchResolution.VSync(retroArch, null, true).Count == 0);
        // A 60 Hz screen: DOSBox Pure at 60 ("true"); off undoes both.
        File.WriteAllText(options, "dosbox_pure_force60fps = \"false\"\ndosbox_pure_conf = \"inside\"\n");
        True(RetroArchResolution.VSync(retroArch, pure, true).SequenceEqual([options]));
        True(File.ReadAllText(options) == "dosbox_pure_force60fps = \"true\"\ndosbox_pure_conf = \"inside\"\n");
        True(RetroArchResolution.VSync(retroArch, pure, true).Count == 0);
        True(RetroArchResolution.VSync(retroArch, pure, false).SequenceEqual([cfg, options]));
        True(File.ReadAllText(cfg).Contains("video_vsync = \"false\"") && File.ReadAllText(options).Contains("force60fps = \"false\""));
        // A 144 Hz screen shows DOS's own 70 frames.
        File.WriteAllText(cfg, "video_refresh_rate = \"144.000000\"\nvideo_vsync = \"true\"\n");
        File.WriteAllText(options, "dosbox_pure_force60fps = \"true\"\n");
        True(RetroArchResolution.VSync(retroArch, pure, true).SequenceEqual([options]) && File.ReadAllText(options).Contains("force60fps = \"false\""));
        // Another rate is the player's own choice.
        File.WriteAllText(cfg, "video_vsync = \"true\"\n");
        File.WriteAllText(options, "dosbox_pure_force60fps = \"50\"\n");
        True(RetroArchResolution.VSync(retroArch, pure, true).Count == 0);
        // No options file yet.
        File.Delete(options);
        True(RetroArchResolution.VSync(retroArch, pure, true).SequenceEqual([options]) && File.ReadAllText(options).Contains("force60fps = \"true\""));
    }),
    ("Esc closes a game at once; in RetroArch's MS-DOS cores a tap is the game's and only Esc held closes", () =>
    {
        True(EscapeExit.IsDos(@"C:\RA\cores\dosbox_pure_libretro.dll") && EscapeExit.IsDos(@"cores\rust_dos_libretro.dll")
            && EscapeExit.IsDos(@"cores\dosbox_core_libretro.dll"));
        True(!EscapeExit.IsDos(@"cores\swanstation_libretro.dll") && !EscapeExit.IsDos(null));
        // At once, but not a press already held when the game appears, nor one made in another window.
        var tap = new EscapeExit(hold: false);
        True(!tap.Update(true, true, 0) && !tap.Update(true, true, 5000) && !tap.Update(false, true, 5040));
        True(!tap.Update(true, false, 6000) && !tap.Update(true, true, 6040) && !tap.Update(false, true, 6080) && tap.Update(true, true, 6120));
        // MS-DOS: taps go to the game, however many.
        var held = new EscapeExit(hold: true);
        for (var now = 0; now < 20000; now += 400)
            True(!held.Update(now / 400 % 2 == 1, true, now));
        True(!held.Update(false, true, 20000) && !held.Update(true, true, 20040));
        True(!held.Update(true, true, 20040 + ExitHold.HoldMilliseconds - 1) && held.Update(true, true, 20040 + ExitHold.HoldMilliseconds));
        // Another window in front meanwhile: the time starts again.
        var away = new EscapeExit(hold: true);
        True(!away.Update(false, true, 0) && !away.Update(true, true, 40) && !away.Update(true, false, 1000) && !away.Update(true, true, 1600));
    }),
    ("Gyro after a reconnect: switched on again when its readings stop changing, a few times at most, and not while they move", () =>
    {
        var watch = new GyroWatch();
        // A pad at rest still has noise: never restarted.
        for (var now = 0; now < 10000; now += 4)
            True(!watch.Update(0.001f * (now / 4 % 3), 0.002f, now));
        // Another program switched the sensor off: the same reading again and again.
        var restarts = new List<long>();
        for (var now = 10000; now < 60000; now += 4)
            if (watch.Update(0.5f, 0.5f, now))
                restarts.Add(now);
        True(restarts.Count == GyroWatch.MaxRestarts && restarts[0] - 10000 is >= GyroWatch.StillMs and < GyroWatch.StillMs + 10);
        True(restarts.Zip(restarts.Skip(1)).All(pair => pair.Second - pair.First >= GyroWatch.StillMs));
        // Readings are back: it may be restarted again later.
        True(!watch.Update(0.1f, 0.2f, 60000) && !watch.Update(0.1f, 0.3f, 60004) && watch.Update(0.1f, 0.3f, 60004 + GyroWatch.StillMs));
        // After a new pad opens, the count starts again.
        watch.Reset();
        True(!watch.Update(0, 0, 90000) && watch.Update(0, 0, 90000 + GyroWatch.StillMs));
    }),
    ("A gyro pad that comes back waits for its gyro before the left stick takes over; a pad without one does not wait", () =>
    {
        True(GyroWatch.StickMayAim(hadGyro: false, seenAt: 0, now: 0));
        True(!GyroWatch.StickMayAim(hadGyro: true, seenAt: 1000, now: 1000 + GyroWatch.ReturnMs - 1));
        True(GyroWatch.StickMayAim(hadGyro: true, seenAt: 1000, now: 1000 + GyroWatch.ReturnMs));
    }),
    ("ST-V in Kronos: L2 and R2 as Test and Service on or off; other options and cores untouched", () =>
    {
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchStvService" && option.Default && !option.PerGame));
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-stv")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "kronos_libretro.info"), "corename = \"Kronos\"\n");
        var kronos = Path.Combine(retroArch, "cores", "kronos_libretro.dll");
        var options = Path.Combine(retroArch, "config", "Kronos", "Kronos.opt");
        Directory.CreateDirectory(Path.GetDirectoryName(options)!);
        File.WriteAllText(options, "kronos_service_enabled = \"disabled\"\nkronos_stv_favorite_region = \"US\"\n");
        True(RetroArchResolution.StvService(retroArch, kronos, true) == options);
        True(File.ReadAllText(options) == "kronos_service_enabled = \"enabled\"\nkronos_stv_favorite_region = \"US\"\n");
        True(RetroArchResolution.StvService(retroArch, kronos, true) is null);
        True(RetroArchResolution.StvService(retroArch, kronos, false) == options && File.ReadAllText(options).Contains("kronos_service_enabled = \"disabled\""));
        True(RetroArchResolution.StvService(retroArch, Path.Combine(retroArch, "cores", "swanstation_libretro.dll"), true) is null);
    }),
    ("ST-V test menu: keys 0 and 9 on L2 and R2 in ST-V games only, the player's own keys back in the next game", () =>
    {
        True(StvTestMenu.IsStv(@"C:\ra\cores\kronos_libretro.dll", @"Games\STV\vfkids.ZIP") && !StvTestMenu.IsStv(@"C:\ra\cores\kronos_libretro.dll", "nights.cue")
            && !StvTestMenu.IsStv(@"C:\ra\cores\fbneo_libretro.dll", "mslug.zip") && !StvTestMenu.IsStv(null, "vfkids.zip"));
        True(TestHold.TestKey == RetroPad.DirectInputCode("num0") && TestHold.ServiceKey == RetroPad.DirectInputCode("num9"));
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "stv-plugin")).FullName;
        File.WriteAllText(Path.Combine(plugin, "unified-emulator-setup.json"), """{"Enabled":true,"GenericXInput":true,"RetroBatHotkeys":true}""");
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "stv-ra")).FullName;
        Directory.CreateDirectory(Path.Combine(retroArch, "cores"));
        File.WriteAllText(Path.Combine(retroArch, "cores", "kronos_libretro.dll"), "");
        var exe = Path.Combine(retroArch, "retroarch.exe");
        File.WriteAllText(exe, "");
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        var overlay = Path.Combine(plugin, LaunchPreparation.OverlayName);
        const string kronos = "-L \"cores\\kronos_libretro.dll\" -f";
        string[] Launch(string rom, IReadOnlyList<int> slots)
        {
            LaunchPreparation.TryPrepare(plugin, "x", exe, readSlots: () => slots, readGamePath: () => rom, commandLine: kronos);
            return File.ReadAllLines(overlay);
        }
        File.WriteAllText(cfg, "input_player1_l2 = \"e\"\ninput_player1_r2 = \"nul\"\n");
        var saturn = Launch("nights.cue", [0]);
        True(saturn.Contains("input_player1_l2_axis = \"+4\"") && !saturn.Any(line => line.Contains("num0") || line.StartsWith("input_player1_l2 =")));
        var stv = Launch("vfkids.zip", [0]);
        True(stv.Contains("input_player1_l2 = \"num0\"") && stv.Contains("input_player1_r2 = \"num9\""));
        True(stv.Contains("input_player1_l2_axis = \"nul\"") && stv.Contains("input_player1_r2_axis = \"nul\"") && stv.Contains("input_player1_l3_btn = \"nul\"")
            && stv.Contains("input_player1_start_btn = \"6\""));
        True(stv.Count(line => line.StartsWith("input_player1_l2_axis")) == 1);
        // RetroArch saves the keys on exit: a second ST-V game keeps the note, and the next Saturn game gets them back.
        File.WriteAllText(cfg, "input_player1_l2 = \"num0\"\ninput_player1_r2 = \"num9\"\n");
        True(Launch("sfish2.zip", [0]).SequenceEqual(stv));
        for (var turn = 0; turn < 2; turn++) // also when RetroArch was closed without saving
        {
            var back = Launch("nights.cue", [0]);
            True(back.Contains("input_player1_l2 = \"e\"") && back.Contains("input_player1_r2 = \"nul\"") && back.Contains("input_player1_l2_axis = \"+4\""));
        }
        File.WriteAllText(cfg, "input_player1_l2 = \"e\"\ninput_player1_r2 = \"nul\"\n");
        True(Launch("nights.cue", [0]).SequenceEqual(saturn));
        // No pad: the keys work, and the pad binds RetroArch saved stay.
        var none = Launch("vfkids.zip", []);
        True(none.Contains("input_player1_l2 = \"num0\"") && !none.Any(line => line.Contains("_btn") || line.Contains("_axis")));
        File.WriteAllText(Path.Combine(plugin, "unified-emulator-setup.json"), """{"Enabled":true,"GenericXInput":true,"RetroArchStvService":false}""");
        True(!Launch("vfkids.zip", [0]).Any(line => line.Contains("num0")));
    }),
    ("A RetroArch shader chosen for the game's platform is written as its core's preset", () =>
    {
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-platform-shader")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "video_driver = \"vulkan\"\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "genesis_plus_gx_libretro.info"), "corename = \"Genesis Plus GX\"\n");
        var crt = Directory.CreateDirectory(Path.Combine(retroArch, "shaders", "rc")).FullName;
        File.WriteAllText(Path.Combine(crt, "md.slangp"), "shaders = 1\n");
        File.WriteAllText(Path.Combine(crt, "sms.slangp"), "shaders = 1\n");
        File.WriteAllText(Path.Combine(retroArch, "shaders", "stock.slang"), "");
        var core = Path.Combine(retroArch, "cores", "genesis_plus_gx_libretro.dll");
        var preset = Path.Combine(retroArch, "config", "Genesis Plus GX", "Genesis Plus GX.slangp");
        var coreChoice = new Dictionary<string, string> { ["genesis_plus_gx"] = "rc/sms.slangp" };

        // The platform's choice wins over the core's; without one, the core's choice stays.
        RetroArchVideo.Prepare(retroArch, core, "", coreChoice, false, "rc/md.slangp");
        True(File.ReadAllText(preset) == RetroArchVideo.PlatformMark + "#reference \"../../shaders/rc/md.slangp\"\n");
        RetroArchVideo.Prepare(retroArch, core, "", coreChoice, false, null);
        True(File.ReadAllText(preset) == "#reference \"../../shaders/rc/sms.slangp\"\n");
        RetroArchVideo.Prepare(retroArch, core, "", new Dictionary<string, string>(), false, RetroArchVideo.None);
        True(!File.ReadAllText(preset).Contains("#reference"));
        // A platform without a choice does not inherit the shader another platform left on the shared core: the
        // preset that was there before comes back, or none when there was none.
        RetroArchVideo.Prepare(retroArch, core, "", new Dictionary<string, string>(), false, null);
        True(File.ReadAllText(preset) == "#reference \"../../shaders/rc/sms.slangp\"\n");
        File.Delete(preset);
        RetroArchVideo.Prepare(retroArch, core, "", new Dictionary<string, string>(), false, "rc/md.slangp");
        RetroArchVideo.Prepare(retroArch, core, "", new Dictionary<string, string>(), false, null);
        True(!File.Exists(preset));
        File.WriteAllText(preset, "#reference \"mine.slangp\"\n");
        RetroArchVideo.Prepare(retroArch, core, "", new Dictionary<string, string>(), false, "rc/md.slangp");
        RetroArchVideo.Prepare(retroArch, core, "", new Dictionary<string, string>(), false, null);
        True(File.ReadAllText(preset) == "#reference \"mine.slangp\"\n");
        True(RetroArchVideo.PlatformShadersKey == "RetroArchPlatformShaders");
    }),
    ("RetroArch's left stick also works the d-pad for games that only read the d-pad", () =>
    {
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-stick")).FullName;
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        File.WriteAllText(cfg, "input_player1_analog_dpad_mode = \"0\"\r\ninput_player2_analog_dpad_mode = \"3\"\r\ninput_player5_analog_dpad_mode = \"0\"\r\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "snes9x_libretro.info"), "corename = \"Snes9x\"\n");
        var core = Path.Combine(retroArch, "cores", "snes9x_libretro.dll");
        var remaps = Directory.CreateDirectory(Path.Combine(retroArch, "config", "remaps", "Snes9x")).FullName;
        var gameRemap = Path.Combine(remaps, "Battle Clash (USA).rmp");
        File.WriteAllText(gameRemap, "input_libretro_device_p2 = \"260\"\ninput_player1_analog_dpad_mode = \"0\"\n");
        var otherRemap = Path.Combine(remaps, "Other.rmp");
        File.WriteAllText(otherRemap, "input_player1_analog_dpad_mode = \"0\"\n");
        var rom = Path.Combine(directory.FullName, "roms", "Battle Clash (USA).sfc");

        // On: players 1-4 get "Left Analog" where it was off or missing; a mode the user picked stays; player 5 too.
        var files = RetroArchVideo.StickAsDpad(retroArch, core, rom, true);
        True(File.ReadAllText(cfg) == "input_player1_analog_dpad_mode = \"1\"\r\ninput_player2_analog_dpad_mode = \"3\"\r\ninput_player5_analog_dpad_mode = \"0\"\r\n"
            + "input_player3_analog_dpad_mode = \"1\"\r\ninput_player4_analog_dpad_mode = \"1\"\r\n" && File.Exists(cfg + ".original"));
        // The game's remap, which RetroArch loads over retroarch.cfg, keeps its gun and only gains the stick; others stay.
        True(File.ReadAllText(gameRemap) == "input_libretro_device_p2 = \"260\"\ninput_player1_analog_dpad_mode = \"1\"\n"
            && File.ReadAllText(otherRemap) == "input_player1_analog_dpad_mode = \"0\"\n" && files.Count == 2);
        True(RetroArchVideo.StickAsDpad(retroArch, core, rom, true).Count == 0);

        // Off: only the plugin's "Left Analog" goes back to none.
        RetroArchVideo.StickAsDpad(retroArch, core, rom, false);
        True(File.ReadAllText(cfg).Contains("input_player1_analog_dpad_mode = \"0\"") && File.ReadAllText(cfg).Contains("input_player2_analog_dpad_mode = \"3\"")
            && File.ReadAllText(gameRemap).Contains("input_player1_analog_dpad_mode = \"0\""));
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchStickDpad" && option.Default && !option.PerGame));
    }),
    ("FBNeo gets its Modern arcade-stick buttons for every game or for one, and gives back what was there", () =>
    {
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-modern")).FullName;
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "auto_remaps_enable = \"true\"\r\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "fbneo_libretro.info"), "corename = \"FinalBurn Neo\"\n");
        File.WriteAllText(Path.Combine(retroArch, "info", "snes9x_libretro.info"), "corename = \"Snes9x\"\n");
        var core = Path.Combine(retroArch, "cores", "fbneo_libretro.dll");
        var remaps = Path.Combine(retroArch, "config", "remaps", "FinalBurn Neo");
        var coreRemap = Path.Combine(remaps, "FinalBurn Neo.rmp");
        string Rom(string name) => Path.Combine(directory.FullName, "roms", "arcade", name + ".zip");
        string Devices(string file) => string.Join(" ", Enumerable.Range(1, 4).Select(port => System.Text.RegularExpressions.Regex.Match(File.ReadAllText(file), $"input_libretro_device_p{port} = \"(.*?)\"") is { Success: true } line ? line.Groups[1].Value : "-"));

        // Off, or another core: no file appears.
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), false, null) is null
            && RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), false, RetroArchVideo.PadsClassic) is null
            && RetroArchVideo.FbneoPads(retroArch, Path.Combine(retroArch, "cores", "snes9x_libretro.dll"), Rom("hsf2"), true, null) is null
            && RetroArchVideo.FbneoPads(retroArch, null, null, true, null) is null && !Directory.Exists(remaps));
        // On for every game: the core's remap, with a normal pad kept as its original; a second launch changes nothing.
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), true, null) == coreRemap && Devices(coreRemap) == "517 517 517 517"
            && Devices(coreRemap + ".original") == "1 1 1 1" && RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), true, null) is null);
        // One game asks for the normal buttons; the next follows the switch again.
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("kof98"), true, RetroArchVideo.PadsClassic) == coreRemap && Devices(coreRemap) == "1 1 1 1");
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), true, null) == coreRemap && Devices(coreRemap) == "517 517 517 517");
        // Switched off: back to normal; one game can still have Modern, and the next goes back.
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), false, null) == coreRemap && Devices(coreRemap) == "1 1 1 1");
        RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), false, RetroArchVideo.PadsModern);
        True(Devices(coreRemap) == "517 517 517 517");
        RetroArchVideo.FbneoPads(retroArch, core, Rom("kof98"), false, null);
        True(Devices(coreRemap) == "1 1 1 1");

        // A game with its own remap: the switch leaves it; its own choice changes the pads but never the gun.
        var gun = Path.Combine(remaps, "alien3.rmp");
        const string gunText = "input_libretro_device_p1 = \"4\"\ninput_libretro_device_p2 = \"1\"\ninput_player1_btn_a = \"8\"\n";
        File.WriteAllText(gun, gunText);
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("alien3"), true, null) is null && File.ReadAllText(gun) == gunText);
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("alien3"), true, RetroArchVideo.PadsModern) == gun
            && Devices(gun) == "4 517 517 517" && File.ReadAllText(gun).Contains("input_player1_btn_a = \"8\""));
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("alien3"), false, null) == gun && Devices(gun) == "4 1 1 1");

        // Modern saved by the player in RetroArch stays with the switch off, also after a game with the normal buttons.
        File.Delete(coreRemap + ".original");
        File.WriteAllText(coreRemap, "input_libretro_device_p1 = \"517\"\ninput_libretro_device_p2 = \"1\"\n");
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), false, null) is null);
        RetroArchVideo.FbneoPads(retroArch, core, Rom("kof98"), false, RetroArchVideo.PadsClassic);
        True(Devices(coreRemap).StartsWith("1 1"));
        RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), false, null);
        True(Devices(coreRemap).StartsWith("517 1"));

        // RetroArch told not to load remaps: nothing to do.
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "auto_remaps_enable = \"false\"\r\n");
        True(RetroArchVideo.FbneoPads(retroArch, core, Rom("hsf2"), true, null) is null);
        True(EmulatorOptions.Emulators[0].Options.Any(option => option.Key == "RetroArchFbneoModern" && !option.Default && !option.PerGame));
        True(Texts.Supported.All(language => new[] { "PadsModern", "PadsClassic", "PadsDefault", "ColumnPads" }.All(key => Texts.For(language)[key] != key)));
    }),
    ("RetroArch gets its video driver, a shader per core and FBNeo's patched-romsets option", () =>
    {
        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-video")).FullName;
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        File.WriteAllText(cfg, "video_driver = \"d3d11\"\r\nvideo_shader_enable = \"false\"\r\nvideo_shader_dir = \":\\shaders\"\r\n");
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "fbneo_libretro.info"), "display_name = \"Arcade (FinalBurn Neo)\"\ncorename = \"FinalBurn Neo\"\n");
        var crt = Directory.CreateDirectory(Path.Combine(retroArch, "shaders", "shaders_slang", "crt")).FullName;
        File.WriteAllText(Path.Combine(crt, "crt-geom.slangp"), "shaders = 1\n");
        File.WriteAllText(Path.Combine(retroArch, "shaders", "shaders_slang", "stock.slang"), "");
        Directory.CreateDirectory(Path.Combine(retroArch, "shaders", "shaders_glsl"));
        File.WriteAllText(Path.Combine(retroArch, "shaders", "shaders_glsl", "old.glslp"), "shaders = 1\n");
        var core = Path.Combine(retroArch, "cores", "fbneo_libretro.dll");

        True(RetroArchVideo.CoreId(core) == "fbneo" && RetroArchVideo.CoreName(retroArch, core) == "FinalBurn Neo"
            && RetroArchVideo.CoreName(retroArch, Path.Combine(retroArch, "cores", "other_libretro.dll")) is null);
        True(RetroArchVideo.Presets(retroArch, "vulkan").SequenceEqual(["shaders_slang/crt/crt-geom.slangp"])
            && RetroArchVideo.Presets(retroArch, "gl").SequenceEqual(["shaders_glsl/old.glslp"]));
        True(RetroArchVideo.Driver(retroArch, "") == "d3d11" && RetroArchVideo.Driver(retroArch, "vulkan") == "vulkan");
        True(RetroArchVideo.SetValue("a = \"1\"\r\nb = \"2\"\r\n", "a", "x") == "a = \"x\"\r\nb = \"2\"\r\n"
            && RetroArchVideo.SetValue("a = \"1\"", "c", "3") == "a = \"1\"\nc = \"3\"\n");

        // Nothing chosen: nothing changes.
        var nothing = new Dictionary<string, string>();
        True(RetroArchVideo.Prepare(retroArch, core, "", nothing, false).Count == 0 && !File.Exists(cfg + ".original"));

        // Vulkan, a CRT preset for FBNeo: the file RetroArch's "Save core preset" writes, and shaders on.
        var chosen = new Dictionary<string, string> { ["fbneo"] = "shaders_slang/crt/crt-geom.slangp" };
        var files = RetroArchVideo.Prepare(retroArch, core, "vulkan", chosen, true);
        var preset = Path.Combine(retroArch, "config", "FinalBurn Neo", "FinalBurn Neo.slangp");
        var options = Path.Combine(retroArch, "config", "FinalBurn Neo", "FinalBurn Neo.opt");
        True(File.ReadAllText(preset) == "#reference \"../../shaders/shaders_slang/crt/crt-geom.slangp\"\n");
        True(File.ReadAllText(cfg) == "video_driver = \"vulkan\"\r\nvideo_shader_enable = \"true\"\r\nvideo_shader_dir = \":\\shaders\"\r\n"
            && File.ReadAllText(cfg + ".original").Contains("d3d11"));
        True(File.ReadAllText(options) == "fbneo-allow-patched-romsets = \"disabled\"\n" && files.Count == 3);
        True(!File.Exists(Path.Combine(retroArch, "config", "global.slangp")));
        True(RetroArchVideo.Prepare(retroArch, core, "vulkan", chosen, true).Count == 0);

        // Another core's game leaves FBNeo's files; "none" for every core is one pass of the stock shader.
        var all = new Dictionary<string, string> { [RetroArchVideo.AllCores] = RetroArchVideo.None, ["fbneo"] = "shaders_glsl/old.glslp" };
        True(RetroArchVideo.Prepare(retroArch, null, "vulkan", all, false).Single().EndsWith("global.slangp"));
        True(File.ReadAllText(Path.Combine(retroArch, "config", "global.slangp")) == RetroArchVideo.AllMark + "shaders = \"1\"\nshader0 = \"../shaders/shaders_slang/stock.slang\"\n");
        // No longer chosen: the plugin's preset for every core goes away, and one the player had comes back.
        var global = Path.Combine(retroArch, "config", "global.slangp");
        True(RetroArchVideo.Prepare(retroArch, null, "vulkan", nothing, false).Single() == global && !File.Exists(global));
        File.WriteAllText(global, "shaders = \"3\"\n");
        True(RetroArchVideo.Prepare(retroArch, null, "vulkan", nothing, false).Count == 0);
        RetroArchVideo.Prepare(retroArch, null, "vulkan", all, false);
        True(File.ReadAllText(global).StartsWith(RetroArchVideo.AllMark));
        RetroArchVideo.Prepare(retroArch, null, "vulkan", nothing, false);
        True(File.ReadAllText(global) == "shaders = \"3\"\n" && !File.Exists(global + ".user"));
        // The unmarked preset an earlier version wrote for the same choice is not taken for the player's.
        File.WriteAllText(global, "shaders = \"1\"\nshader0 = \"../shaders/shaders_slang/stock.slang\"\n");
        RetroArchVideo.Prepare(retroArch, null, "vulkan", all, false);
        True(File.ReadAllText(global).StartsWith(RetroArchVideo.AllMark) && !File.Exists(global + ".user"));
        // A preset of the other shader format is not written; the option off puts the core's default back.
        True(RetroArchVideo.Prepare(retroArch, core, "vulkan", all, false).Single() == options
            && File.ReadAllText(options).Contains("\"enabled\"") && File.ReadAllText(preset).Contains("crt-geom"));
        // A preset the player saved by hand is kept as .original the first time.
        File.WriteAllText(preset, "shaders = \"2\"\n");
        RetroArchVideo.Prepare(retroArch, core, "vulkan", chosen, false);
        True(File.ReadAllText(preset + ".original") == "shaders = \"2\"\n" && File.ReadAllText(preset).StartsWith("#reference"));

        // Model 2 games in FBNeo: the game's own "Resolution" DIP switch, the largest that fits the screen.
        True(RetroArchVideo.Model2Lines(1080) == "1080p" && RetroArchVideo.Model2Lines(1200) == "1080p" && RetroArchVideo.Model2Lines(2160) == "2160p"
            && RetroArchVideo.Model2Lines(1440) == "1440p" && RetroArchVideo.Model2Lines(768) == "720p" && RetroArchVideo.Model2Lines(600) == "Original");
        True(RetroArchVideo.Model2Resolution(retroArch, core, "srallyc", 1080, model2: true) == options
            && File.ReadAllText(options).Contains("fbneo-dipswitch-srallyc-Resolution = \"1080p\""));
        True(RetroArchVideo.Model2Resolution(retroArch, core, "srallyc", 1080, model2: true) is null);
        // Another platform's game only when the core already listed that switch for it; never another core.
        True(RetroArchVideo.Model2Resolution(retroArch, core, "outrun", 1080, model2: false) is null && !File.ReadAllText(options).Contains("outrun"));
        True(RetroArchVideo.Model2Resolution(retroArch, core, "stcc", 1080, model2: false) == options
            && RetroArchVideo.Model2Resolution(retroArch, core, "vf2b", 1080, model2: false) == options
            && File.ReadAllText(options).Contains("fbneo-dipswitch-stcc-Resolution = \"1080p\""));
        File.AppendAllText(options, "fbneo-dipswitch-fvipers-Resolution = \"Original\"\n");
        True(RetroArchVideo.Model2Resolution(retroArch, core, "fvipers", 2160, model2: false) == options
            && File.ReadAllText(options).Contains("fbneo-dipswitch-fvipers-Resolution = \"2160p\""));
        True(RetroArchVideo.Model2Resolution(retroArch, Path.Combine(retroArch, "cores", "other_libretro.dll"), "vf2", 1080, model2: true) is null
            && RetroArchVideo.Model2Resolution(retroArch, core, "bad name", 1080, model2: true) is null);

        // The choices live in the settings file beside the switches.
        var folder = Directory.CreateDirectory(Path.Combine(directory.FullName, "ra-video-settings")).FullName;
        var settings = PluginSettings.Load(folder);
        True(settings.Text(RetroArchVideo.DriverKey) == "" && settings.Map(RetroArchVideo.ShadersKey).Count == 0 && !settings.Get("RetroArchFbneoStrict"));
        settings.SetText(RetroArchVideo.DriverKey, "vulkan");
        settings.SetMap(RetroArchVideo.ShadersKey, new Dictionary<string, string> { ["fbneo"] = "a.slangp", ["snes9x"] = "" });
        settings.Save(folder);
        var again = PluginSettings.Load(folder);
        True(again.Text(RetroArchVideo.DriverKey) == "vulkan" && again.Map(RetroArchVideo.ShadersKey) is { Count: 1 } map && map["fbneo"] == "a.slangp");
        again.SetText(RetroArchVideo.DriverKey, "");
        again.SetMap(RetroArchVideo.ShadersKey, new Dictionary<string, string>());
        again.Save(folder);
        True(!File.ReadAllText(Path.Combine(folder, PluginSettings.FileName)).Contains("RetroArch"));
    }),
    ("Gyro aiming has a switch in each emulator with light-gun games", () =>
    {
        True(EmulatorOptions.GyroAimKey("retroarch.exe") == "RetroArchGyroAim" && EmulatorOptions.GyroAimKey("EMULATOR.EXE") == "Model2GyroAim"
            && EmulatorOptions.GyroAimKey("emulator_multicpu.exe") == "Model2GyroAim" && EmulatorOptions.GyroAimKey("supermodel.exe") == "SupermodelGyroAim"
            && EmulatorOptions.GyroAimKey("dolphin.exe") is null && EmulatorOptions.GyroAimKey(null) is null);
        var none = PluginSettings.Load(Directory.CreateDirectory(Path.Combine(directory.FullName, "gyro-keys")).FullName);
        True(none.Get("Model2GyroAim") && none.Get("SupermodelGyroAim") && none.Get("RetroArchGyroAim"));
        True(EmulatorOptions.For(GameControls.Model2)!.Options.Any(option => option.Key == "Model2GyroAim" && !option.PerGame)
            && EmulatorOptions.For(GameControls.Supermodel)!.Options.Any(option => option.Key == "SupermodelGyroAim" && !option.PerGame));
        // The text no longer names emulators: each page has its own switch.
        True(Texts.Supported.All(language => !Texts.For(language)["RetroArchGyroAim.Detail"].Contains("Supermodel")));
    }),
    ("Supermodel shortcuts fire once when a Select chord is pressed", () =>
    {
        const ushort select = 0x20, start = 0x10, south = 0x1000, east = 0x2000;
        var shortcuts = new SupermodelShortcuts();
        True(shortcuts.Update(select | start) == null); // Let go after the game gains focus.
        True(shortcuts.Update(0) == null);
        True(shortcuts.Update(select) == null);
        True(shortcuts.Update(select | south) == SupermodelShortcut.Pause);
        True(shortcuts.Update(select | south) == null);
        True(shortcuts.Update(select) == null);
        True(shortcuts.Update(select | east) == null); // The frontend owns East.
        True(shortcuts.Update(select | start) == null); // held 1.5 s, the plugin closes Supermodel (ExitHold)
        shortcuts.Reset();
        True(shortcuts.Update(select | start) == null);
        True(shortcuts.Update(0) == null);
        True(shortcuts.Update(south) == null);
        True(shortcuts.Update(select | south) == null); // A game button was already held.
        True(shortcuts.Update(select) == null);
        True(shortcuts.Update(select | south) == SupermodelShortcut.Pause);
    }),
    ("Model 2 provisions only a missing isolated per-game input file from an XInput template", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "model2")).FullName;
        var isolated = Directory.CreateDirectory(Path.Combine(root, "model2-data")).FullName;
        var templates = Directory.CreateDirectory(Path.Combine(isolated, "templates", "xinput")).FullName;
        var executable = Path.Combine(isolated, "emulator_multicpu.exe");
        var output = Path.Combine(isolated, "CFG", "mygame.input");
        var settings = Path.Combine(root, "unified-emulator-setup.model2.json");
        File.WriteAllText(settings, """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true}""");
        File.WriteAllText(Path.Combine(isolated, "EMULATOR.INI"), "[Input]\r\nXInput=1\r\n[Video]\r\nWide=1\r\n");
        byte[] fixture = [0, 255, 12, 90, 1];
        File.WriteAllBytes(Path.Combine(templates, "mygame.input"), fixture);

        True(!LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [2], readGamePath: () => "mygame.zip"));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, Path.Combine(root, "emulator_multicpu.exe"),
            readSlots: () => [0], readGamePath: () => "mygame.zip"));
        True(!LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0], readGamePath: () => "unknown.zip"));
        True(!File.Exists(output));
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable,
            readSlots: () => [0], readGamePath: () => Path.Combine("roms", "MYGAME.ZIP")));
        True(File.ReadAllBytes(output).SequenceEqual(fixture));
        True(LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0], readGamePath: () => "mygame.zip"));

        byte[] custom = [7, 2, 4];
        File.WriteAllBytes(output, custom);
        True(!LaunchPreparation.TryPrepare(root, emulatorId, executable, readSlots: () => [0], readGamePath: () => "mygame.zip"));
        True(File.ReadAllBytes(output).SequenceEqual(custom));
        True(File.ReadAllBytes(Path.Combine(templates, "mygame.input")).SequenceEqual(fixture));
        True(File.ReadAllText(Path.Combine(isolated, "EMULATOR.INI")) == "[Input]\r\nXInput=1\r\n[Video]\r\nWide=1\r\n");
        True(!Directory.EnumerateFiles(isolated, "*.tmp", SearchOption.AllDirectories).Any());
    }),
    ("Model 2 anywhere writes driving games with analog RT/LT pedals and keeps the rest of EMULATOR.INI", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "model2-auto")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(directory.FullName, "Emulators", "Model 2")).FullName;
        var executable = Path.Combine(emulator, "emulator_multicpu.exe");
        var ini = Path.Combine(emulator, "EMULATOR.INI");
        File.WriteAllText(ini, "[Renderer]\r\nFullScreenWidth=1920\r\n[Input]\r\nXInput=0\t\t;comment\r\nEnableFF=1\r\n[Other]\r\nX=1\r\n");
        var output = Path.Combine(emulator, "CFG", "daytona.input");

        // No pad: the keyboard file, no settings file needed; other emulators called emulator.exe are left alone.
        True(!LaunchPreparation.TryPrepare(root, "any-id", Path.Combine(root, "emulator.exe"), readSlots: () => [0], readGamePath: () => "daytona.zip"));
        True(!File.Exists(output));
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "daytona.zip"));
        True(File.ReadAllBytes(output).SequenceEqual(Model2Input.RenderKeyboard("daytona")!) && !File.Exists(output + ".original"));

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllBytes(output, [1, 2, 3]);
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [1, 3], readGamePath: () => @"roms\DAYTONA.zip"));
        var bytes = File.ReadAllBytes(output);
        True(bytes.Length == 104);
        True(bytes[16] == 0x02 && bytes[17] == 2 && bytes[19] == 0xFF); // left stick steers, pad 2 (XInput slot 1)
        True(bytes[20] == 0x07 && bytes[23] == 0xFF && bytes[24] == 0x06 && bytes[27] == 0xFF); // RT gas, LT brake
        True(bytes[64] == 0xB0 && bytes[68] == 0xC0 && bytes[76] == 0x0A);
        True(File.ReadAllBytes(output + ".original").SequenceEqual(new byte[] { 1, 2, 3 }));
        True(File.ReadAllText(ini) == "[Renderer]\r\nFullScreenWidth=1920\r\n[Input]\r\nXInput=1\t\t;comment\r\nEnableFF=1\r\n[Other]\r\nX=1\r\n");

        // A clone uses its parent's layout; the first backup stays.
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "dayton93.zip"));
        True(File.ReadAllBytes(Path.Combine(emulator, "CFG", "dayton93.input")).Length == 104);
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "daytona.zip"));
        True(File.ReadAllBytes(output + ".original").SequenceEqual(new byte[] { 1, 2, 3 }));

        // With no pad, a driving game gets the keyboard for its buttons; steering and pedals stay on the first pad,
        // the only way the emulator takes them. The player's own file stays as .original.
        var keyboardOwn = new byte[104];
        keyboardOwn[0] = 0xC8;
        File.WriteAllBytes(output, keyboardOwn);
        File.Delete(output + ".original");
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "daytona.zip"));
        var driveKeys = File.ReadAllBytes(output);
        var drivePad = Model2Input.Render("daytona", 0)!;
        True(driveKeys.SequenceEqual(Model2Input.RenderKeyboard("daytona")!) && File.ReadAllBytes(output + ".original").SequenceEqual(keyboardOwn));
        True(driveKeys[0] == 0xC8 && driveKeys[4] == 0xD0 && driveKeys[8] == 0xCB && driveKeys[12] == 0xCD
            && driveKeys[1] == 0 && driveKeys[13] == 0); // Up accelerates, Down brakes, Left/Right steer
        True(drivePad[96] == 1 && driveKeys[96] == 0 && driveKeys[97] == 0 && driveKeys[98] == 0); // analog flags off
        True(Enumerable.Range(0, 26).Any(record => drivePad[record * 4] == 0xB0 && driveKeys[record * 4] == 0x1C && driveKeys[record * 4 + 1] == 0)
            && Enumerable.Range(0, 26).Any(record => drivePad[record * 4] == 0xC0 && driveKeys[record * 4] == 0x36)); // Enter, right Shift
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "daytona.zip"));
        True(File.ReadAllBytes(output + ".original").SequenceEqual(keyboardOwn) && File.ReadAllBytes(output).SequenceEqual(drivePad));

        // Games without analog controls get RetroArch's keys; a pad file from elsewhere is kept once as .original.
        var vf2File = Path.Combine(emulator, "CFG", "vf2.input");
        var packed = Model2Input.Render("vf2", 0)!;
        packed[16] = 0x40;
        File.WriteAllBytes(vf2File, packed);
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "vf2.zip"));
        var vf2Keys = File.ReadAllBytes(vf2File);
        True(vf2Keys.SequenceEqual(Model2Input.RenderKeyboard("vf2")!) && File.ReadAllBytes(vf2File + ".original").SequenceEqual(packed));
        True(vf2Keys[0] == 0xC8 && vf2Keys[12] == 0xCD && vf2Keys[32] == 0x1C && vf2Keys[36] == 0x36); // arrows, Enter, right Shift
        True(Enumerable.Range(0, 10).All(record => vf2Keys[record * 4 + 1] == 0)); // all on the keyboard

        // With a pad, a game with only buttons keeps the keyboard file and the plugin presses its keys for the pad;
        // a driving game still gets the pad file.
        (int Slot, IReadOnlyDictionary<string, byte> Keys)? watched = null;
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [2], readGamePath: () => "vf2.zip",
            observeModel2Pad: (slot, keys) => watched = (slot, keys)));
        True(File.ReadAllBytes(vf2File).SequenceEqual(Model2Input.RenderKeyboard("vf2")!) && watched?.Slot == 2);
        var map = watched!.Value.Keys;
        True(map["up"] == 0xC8 && map["start"] == 0x1C && map["select"] == 0x36 && !map.ContainsKey("r_x_plus"));
        // The left stick and the d-pad both press the arrows; Xbox A is RetroPad B.
        True(Model2PadKeys.Keys(map, new PadState(0, 0, 0, 0, 30000, 0, 0)).SetEquals(new byte[] { 0xC8 }));
        True(Model2PadKeys.Keys(map, new PadState(0x0001 | 0x1000, 0, 0, 0, 0, 0, 0)).SetEquals(new[] { (byte)0xC8, map["b"] }));
        True(Model2PadKeys.Keys(map, new PadState(0, 0, 0, -10000, 0, 0, 0)).Count == 0); // inside the dead zone
        watched = null;
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "daytona.zip",
            observeModel2Pad: (slot, keys) => watched = (slot, keys)));
        True(watched is null && File.ReadAllBytes(output).SequenceEqual(drivePad) && Model2PadKeys.For("daytona") is null);
        True(vf2Keys[16] == 0x1F && vf2Keys[20] == 0x1E && vf2Keys[24] == 0x2C && vf2Keys[28] == 0x2D); // S, A, Z, X
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "vf2.zip"));
        True(File.ReadAllBytes(vf2File + ".original").SequenceEqual(packed));
        True(Model2Input.RenderKeyboard("mygame") is null);

        // Light-gun games also start the gyro aim with the keyboard file's keys, pad or not; other games do not.
        IReadOnlyDictionary<string, byte>? gunKeys = null;
        // The bold sight for player 1, player 2's hidden, sights on; the style is added last to the list.
        var sights = Path.Combine(emulator, "artwork", "crosshairs");
        Directory.CreateDirectory(sights);
        File.WriteAllText(Path.Combine(sights, "crosshairs.lst"), "cross\r\nlaser\r\nempty\r\n");
        File.WriteAllText(Path.Combine(sights, "vcop.cfg"), "1\r\n1\r\n0");
        File.WriteAllText(Path.Combine(sights, "bel.cfg"), "1\r\n1\r\n0\r\n1");
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "vcopa.zip",
            observeModel2Gyro: keys => gunKeys = keys));
        True(File.ReadAllText(Path.Combine(sights, "crosshairs.lst")) == "cross\r\nlaser\r\nempty\r\nunified\r\n");
        True(File.ReadAllText(Path.Combine(sights, "vcop.cfg")) == "4\r\n3\r\n1"
            && File.ReadAllText(Path.Combine(sights, "vcop.cfg.original")) == "1\r\n1\r\n0");
        True(File.ReadAllBytes(Path.Combine(sights, "unified1.png")).Take(4).SequenceEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }));
        True(!Model2Crosshair.Apply(emulator, "bel") && File.ReadAllText(Path.Combine(sights, "bel.cfg")) == "1\r\n1\r\n0\r\n1");
        True(Model2Crosshair.Apply(emulator, "vcop") && File.ReadAllText(Path.Combine(sights, "crosshairs.lst")).Split("unified").Length == 2);
        // The plugin's sight replaces the emulator's own (DrawCross), else both show; a game without sight settings leaves it.
        var model2Ini = Path.Combine(emulator, "EMULATOR.INI");
        var iniBefore = File.ReadAllText(model2Ini);
        File.WriteAllText(model2Ini, "[Renderer]\r\nDrawCross=1\t\t\t;Show Crosshair in gun games\r\n");
        True(!Model2Crosshair.Apply(emulator, "bel") && File.ReadAllText(model2Ini).Contains("DrawCross=1"));
        True(Model2Crosshair.Apply(emulator, "vcop")
            && File.ReadAllText(model2Ini) == "[Renderer]\r\nDrawCross=0\t\t\t;Show Crosshair in gun games\r\n");
        True(Model2Crosshair.HideEmulatorCross("[Input]\nDrawCross = 1\n") == "[Input]\nDrawCross = 0\n"
            && Model2Crosshair.HideEmulatorCross("[Input]\nXInput=1\n") == "[Input]\nXInput=1\n");
        File.WriteAllText(model2Ini, iniBefore);
        True(Model2GunPad.IsExit(new HashSet<string> { "select", "start" }) && !Model2GunPad.IsExit(new HashSet<string> { "start" }));
        True(gunKeys is not null && gunKeys["start"] == 0x1C && gunKeys["select"] == 0x36 && gunKeys.ContainsKey("b"));
        True(File.ReadAllBytes(Path.Combine(emulator, "CFG", "vcopa.input")).SequenceEqual(Model2Input.RenderKeyboard("vcop")!));
        gunKeys = null;
        LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "vf2.zip",
            observeModel2Gyro: keys => gunKeys = keys);
        True(gunKeys is null && Model2Input.IsShooter("hotd") && !Model2Input.IsShooter("vf2"));
        // SDL3 buttons by position: south is RetroPad B; ZR and R are the mouse buttons, not keys; R3 holds back the d-pad.
        var gunMap = Model2GunPad.Parse(Model2GunPad.Format(new Dictionary<string, byte> { ["b"] = 0x1F, ["start"] = 0x1C, ["up"] = 0xC8, ["r"] = 0x10 }));
        True(gunMap.Count == 4 && gunMap["up"] == 0xC8 && Model2GunPad.Parse("x=zz,=1C,y=00").Count == 0);
        var held = Model2GunPad.Pressed((1 << 0) | (1 << 6) | (1 << 10) | (1 << 11), false, true);
        True(held.SetEquals(["b", "start", "r", "up", "l_y_minus", "r2", "r2_axis"]));
        True(Model2GunPad.Keys(gunMap, held).SetEquals(new byte[] { 0x1F, 0x1C, 0xC8 }));
        True(!Model2GunPad.Pressed((1 << 8) | (1 << 11), false, false).Contains("up"));
        // Without the gyro: R3 is a button, the stick presses the arrows, ZR and R are keys like the rest.
        var plain = Model2GunPad.Pressed((1 << 8) | (1 << 10), false, true, gyro: false, leftX: -20000);
        True(plain.SetEquals(["r3", "r", "r2", "r2_axis", "left", "l_x_minus"]));
        True(Model2GunPad.Keys(new Dictionary<string, byte> { ["r2"] = 0x12, ["left"] = 0xCB }, plain, gyro: false).SetEquals(new byte[] { 0x12, 0xCB }));
        // A button-only game with no XInput pad is handed to SDL3; with an XInput pad the plugin's own keys play it.
        IReadOnlyDictionary<string, byte>? sdlKeys = null;
        LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "vf2.zip",
            observeModel2SdlPad: keys => sdlKeys = keys);
        True(sdlKeys is not null && sdlKeys["start"] == 0x1C && sdlKeys.ContainsKey("b"));
        sdlKeys = null;
        LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "vf2.zip",
            observeModel2SdlPad: keys => sdlKeys = keys);
        True(sdlKeys is null);
        // Analog games too, with digital steering and pedals.
        LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "daytona.zip",
            observeModel2SdlPad: keys => sdlKeys = keys);
        True(sdlKeys is not null && sdlKeys.ContainsKey("r2_axis") && sdlKeys.ContainsKey("l_x_minus"));

        var clone =Path.Combine(emulator, "CFG", "dayton93.input");
        File.WriteAllBytes(clone, [9, 9]);
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [], readGamePath: () => "dayton93.zip"));
        True(File.ReadAllBytes(clone).SequenceEqual(Model2Input.RenderKeyboard("dayton93")!));
        True(LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "daytona.zip"));

        var indy = Model2Input.Render("indy500", 0)!;
        True(indy.Length == 80 && indy[20] == 0x07 && indy[21] == 1 && indy[24] == 0x06 && indy[25] == 1);
        var overrev = Model2Input.Render("overrevb", 0)!;
        True(overrev[21] == 17 && overrev[25] == 17);
        True(Model2Input.Render("vf2b", 0) is { Length: 108 } vf2 && vf2[16] == 0x10 && vf2[28] == 0x40 && vf2[32] == 0xB0);
        True(Model2Input.Render("mygame", 0) is null);

        // A settings file turned off wins.
        File.WriteAllText(Path.Combine(root, "unified-emulator-setup.model2.json"), """{"Enabled":false}""");
        True(!LaunchPreparation.TryPrepare(root, "any-id", executable, readSlots: () => [0], readGamePath: () => "srallyc.zip"));
        True(!File.Exists(Path.Combine(emulator, "CFG", "srallyc.input")));
        True(!Directory.EnumerateFiles(emulator, "*.tmp", SearchOption.AllDirectories).Any());
    }),
    ("The plugin's keyboard is RetroArch's default keys, with keys for what RetroArch leaves without one", () =>
    {
        var keys = RetroPad.DefaultKeyboard;
        True(keys["b"] == "z" && keys["a"] == "x" && keys["y"] == "a" && keys["x"] == "s" && keys["start"] == "enter"
            && keys["select"] == "rshift" && keys["l2"] == "e" && keys["r2"] == "r" && keys["l_x_minus"] == "left"
            && keys["r_y_minus"] == "i" && keys["r2_axis"] == "up" && keys["l2_axis"] == "down" && !keys.ContainsKey("l3"));
        True(RetroPad.DirectInputCode("z") == 0x2C && RetroPad.DirectInputCode("num9") == 0x0A && RetroPad.DirectInputCode("enter") == 0x1C
            && RetroPad.DirectInputCode("rshift") == 0x36 && RetroPad.DirectInputCode("nothing") is null);
        // The player's own keys: only valid changes, "" for no key; writing keeps only what differs from the defaults.
        var keyboardPath = Path.Combine(directory.FullName, KeyboardKeys.FileName);
        File.WriteAllText(keyboardPath, """{"start":"NUM1","select":"num5","l2":"","b":"nokey","party":"x"}""");
        var own = KeyboardKeys.Read(keyboardPath);
        True(own["start"] == "num1" && own["select"] == "num5" && !own.ContainsKey("l2") && own["b"] == "z" && !own.ContainsKey("party"));
        own["start"] = "enter";
        KeyboardKeys.Write(keyboardPath, own);
        True(File.ReadAllText(keyboardPath).Contains("\"select\": \"num5\"") && File.ReadAllText(keyboardPath).Contains("\"l2\": \"\"")
            && !File.ReadAllText(keyboardPath).Contains("start"));
        KeyboardKeys.Write(keyboardPath, RetroPad.DefaultKeyboard);
        True(!File.Exists(keyboardPath) && KeyboardKeys.Read(keyboardPath)["start"] == "enter");
        True(RetroPad.KeyLabel("rshift") == "Right Shift" && RetroPad.KeyLabel("num5") == "5" && RetroPad.KeyLabel("q") == "Q"
            && RetroPad.KeyNames.Contains("enter") && RetroPad.KeyNames.All(RetroPad.IsKey));
        True(RetroPad.SupermodelKey("enter") == "KEY_RETURN" && RetroPad.SupermodelKey("q") == "KEY_Q" && RetroPad.SupermodelKey(null) is null);
        True(RetroPad.CanRemap("b", "l_y_minus") && RetroPad.CanRemap("r2_axis", "l_y") && !RetroPad.CanRemap("b", "l_x") && !RetroPad.CanRemap("l_x", "a"));

        // Game changes: only valid moves are kept; a move to the same input is no change.
        var path = Path.Combine(directory.FullName, GameControls.FileName);
        GameControls.WriteAll(path, new Dictionary<string, Dictionary<string, string>>
        {
            ["model2/vf2"] = new() { ["b"] = "a", ["x"] = "x", ["y"] = "l_x" },
            ["model2/daytona"] = new() { ["l"] = "l" }
        });
        var all = GameControls.ReadAll(path);
        True(all.Count == 1 && all["model2/vf2"].Count == 1 && all["model2/vf2"]["b"] == "a");
        True(GameControls.Read(path, GameControls.Model2, "VF2")["b"] == "a" && GameControls.Read(path, GameControls.Model2, null).Count == 0);
        True(GameControls.EmulatorFor(@"C:\x\EMULATOR.EXE") == GameControls.Model2 && GameControls.EmulatorFor("supermodel.exe") == GameControls.Supermodel
            && GameControls.EmulatorFor("retroarch.exe") is null);
        var setup = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["b"] = "a", ["l_x"] = "b" });
        True(setup.Input("b") == "a" && setup.Input("l_x") == "l_x" && setup.Input("y") == "y");
    }),
    ("Model 2 games follow the game's control changes and the plugin's keys", () =>
    {
        var swap = new ControlSetup(RetroPad.DefaultKeyboard, new Dictionary<string, string> { ["b"] = "a", ["r2_axis"] = "r_y", ["start"] = "l_x" });
        var vf2 = Model2Input.Render("vf2", 0, swap)!;
        var plain = Model2Input.Render("vf2", 0)!;
        True(plain[24] == 0x30 && vf2[24] == 0x40 && vf2[25] == 1 && vf2[32] == 0xB0); // B moved to A; Start cannot become an axis
        var daytona = Model2Input.Render("daytona", 2, swap)!;
        True(daytona[20] == 0x05 && daytona[21] == 3 && daytona[23] == 0xFF && daytona[24] == 0x06); // accelerator on the right stick
        var keys = Model2Input.RenderKeyboard("vf2", swap)!;
        True(keys[20] == 0x1E && keys[24] == 0x2D && keys[25] == 0); // Y is A; B (moved to A) is X
        var daytonaKeys = Model2Input.RenderKeyboard("daytona", swap)!;
        True(daytonaKeys[0] == 0x17 && daytonaKeys[4] == 0xD0); // the accelerator moved to the right stick: I

        var controls = Model2Input.Controls("vf2b");
        True(controls[0].Id == "up" && controls[0].Names.Length == 0
            && controls.Any(c => c.Id == "x" && c.Names.SequenceEqual(["Punch"])) && controls.Any(c => c.Id == "select" && c.Names.SequenceEqual(["Coin"])));
        var drive = Model2Input.Controls("daytona");
        True(drive.Any(c => c.Id == "l_x" && c.Names.SequenceEqual(["Steering"])) && drive.Any(c => c.Id == "r2_axis" && c.Names.SequenceEqual(["Accelerate"]))
            && drive.Any(c => c.Id == "l2_axis" && c.Names.SequenceEqual(["Brake"])) && drive.Any(c => c.Id == "r_y_minus" && c.Names.SequenceEqual(["Gear 1"])));
        True(Model2Input.Controls("mygame").Count == 0);
    }),
    ("Dolphin detects a unique XInput gamepad across slots and does not bind an absent or ambiguous device", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-auto"));
        var output = Path.Combine(root.FullName, "dolphin-wii-user", "Config", "WiimoteNew.ini");
        var settingsPath = Path.Combine(root.FullName, "unified-emulator-setup.dolphin-wii.json");
        const string settings = """{"Enabled":true,"EmulatorId":"test-emulator","DeviceGuid":"03000000aabb0000ccdd000000000000","DeviceName":"SDL Test Pad","InputEncoding":"SdlGamepad","Backend":"XInput","AutoDetectXInput":true}""";
        File.Copy(Path.Combine(fixture, "pcsx2-sdl.cfg"), Path.Combine(root.FullName, "es_input.cfg"));
        File.WriteAllText(settingsPath, settings);
        var otherPad = new XInputGamepad(0, 0x045e, 0x028e);
        var matchingPad = new XInputGamepad(3, 0xbbaa, 0xddcc);
        True(!LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe", () => []));
        True(!File.Exists(output));
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe", () => [otherPad, matchingPad]));
        var first = File.ReadAllText(output);
        True(first.Contains("Device = XInput/3/Gamepad"));
        File.AppendAllText(output, "IR/Total Yaw = 40\n[Wiimote2]\nDevice = XInput/2/Gamepad\n");
        True(!LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe", () => [otherPad]));
        var absent = File.ReadAllText(output);
        True(absent.Contains("Device = UnifiedEmulatorSetup/0/Unassigned"));
        True(absent.Contains("Nunchuk/Buttons/Z = `Trigger L`") && absent.Contains("IR/Total Yaw = 40"));
        True(absent.EndsWith("[Wiimote2]\nDevice = XInput/2/Gamepad\n"));
        True(!LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe",
            () => [matchingPad, matchingPad with { Slot = 1 }]));
        True(File.ReadAllText(output) == absent);
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe", () => [matchingPad with { Slot = 1 }]));
        True(File.ReadAllText(output).Contains("Device = XInput/1/Gamepad"));
        True(!LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe", () => null));
        var unavailable = File.ReadAllText(output);
        True(unavailable.Contains("Device = UnifiedEmulatorSetup/0/Unassigned") && unavailable.Contains("IR/Total Yaw = 40"));
        True(XInputGamepad.FindUniqueSlot(guid, [matchingPad, new XInputGamepad(0, 0, 0)]) is null);
        True(XInputGamepad.FindUniqueSlot("030000004c6f67697465636800000000", [matchingPad]) is null);
        File.WriteAllText(settingsPath, settings.Replace("\"AutoDetectXInput\":true", "\"JoypadIndex\":2"));
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe", () => throw new InvalidOperationException()));
        True(File.ReadAllText(output).Contains("Device = XInput/2/Gamepad"));
    }),
    ("Dolphin maps emulated Wii Remote and Nunchuk on an independent opt-in profile", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin-wii"));
        var config = Directory.CreateDirectory(Path.Combine(root.FullName, "dolphin-wii-user", "Config"));
        var input = Path.Combine(config.FullName, "WiimoteNew.ini");
        var baseConfig = Path.Combine(config.FullName, "Dolphin.ini");
        const string otherRemote = "[Wiimote2]\r\nDevice = Other pad\r\n";
        File.WriteAllText(input, "[Wiimote1]\r\nSource = 2\r\nButtons/A = old\r\nIR/Total Yaw = 40\r\n" + otherRemote);
        File.WriteAllText(baseConfig, "[Core]\r\nWiimoteSource0 = 1\r\n");
        File.Copy(Path.Combine(fixture, "pcsx2-sdl.cfg"), Path.Combine(root.FullName, "es_input.cfg"));
        const string settings = """{"Enabled":true,"EmulatorId":"test-emulator","DeviceGuid":"03000000aabb0000ccdd000000000000","DeviceName":"SDL Test Pad","JoypadIndex":0,"InputEncoding":"SdlGamepad","Backend":"XInput"}""";
        File.WriteAllText(Path.Combine(root.FullName, "unified-emulator-setup.dolphin.json"), settings);
        File.WriteAllText(Path.Combine(root.FullName, "unified-emulator-setup.dolphin-wii.json"), settings.Replace(emulatorId, "wii-id"));
        var original = File.ReadAllText(input);
        True(!LaunchPreparation.TryPrepare(root.FullName, "wii-id", "retroarch.exe"));
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe"));
        True(File.ReadAllText(input) == original);
        var gc = Path.Combine(root.FullName, "dolphin-user", "Config", "GCPadNew.ini");
        var gcContents = File.ReadAllText(gc);
        True(LaunchPreparation.TryPrepare(root.FullName, "wii-id", "Dolphin.exe"));
        var generated = File.ReadAllText(input);
        foreach (var line in new[] { "Source = 1", "Extension = Nunchuk", "Buttons/A = `Button A`", "D-Pad/Up = `Pad N`",
            "IR/Up = `Right Y-`", "Nunchuk/Stick/Up = `Left Y+`", "Nunchuk/Buttons/C = `Shoulder L`",
            "Nunchuk/Buttons/Z = `Trigger L`", "Nunchuk/Shake/X = `Trigger R`", "IR/Total Yaw = 40" })
            True(generated.Contains(line + "\r\n", StringComparison.Ordinal));
        True(!generated.Contains("Source = 2") && !generated.Contains("Buttons/A = old") && generated.EndsWith(otherRemote));
        True(LaunchPreparation.TryPrepare(root.FullName, "wii-id", "Dolphin.exe") && File.ReadAllText(input) == generated);
        True(File.ReadAllText(gc) == gcContents && File.ReadAllText(baseConfig) == "[Core]\r\nWiimoteSource0 = 1\r\n");
    }),
    ("Dolphin maps XInput sticks with native Y polarity and both trigger stages", () =>
    {
        var map = DolphinProfile.Render(Path.Combine(fixture, "pcsx2-sdl.cfg"), guid, "SDL Test Pad", 2);
        True(map["Device"] == "XInput/2/Gamepad");
        True(map["Buttons/A"] == "`Button A`" && map["Buttons/B"] == "`Button B`");
        True(map["D-Pad/Up"] == "`Pad N`");
        True(map["Triggers/L"] == "`Trigger L`" && map["Triggers/L-Analog"] == "`Trigger L`");
        True(map["Main Stick/Up"] == "`Left Y+`" && map["Main Stick/Down"] == "`Left Y-`");
        True(map["C-Stick/Up"] == "`Right Y-`" && map["C-Stick/Down"] == "`Right Y+`");
        Reject(() => DolphinProfile.Render(Path.Combine(fixture, "pcsx2-sdl.cfg"), guid, "SDL Test Pad", 4));
    }),
    ("Dolphin rewrites only its assigned port and leaves other emulators alone", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "dolphin"));
        var config = Directory.CreateDirectory(Path.Combine(root.FullName, "dolphin-user", "Config"));
        var input = Path.Combine(config.FullName, "GCPadNew.ini");
        var settings = Path.Combine(root.FullName, "unified-emulator-setup.dolphin.json");
        const string rest = "[GCPad2]\r\nDevice = Other device\r\nButtons/A = Other A\r\n";
        File.WriteAllText(input, "[GCPad1]\r\n; Own comment\r\nButtons/A = old\r\nMain Stick/Dead Zone = 5\r\n" + rest);
        File.Copy(Path.Combine(fixture, "pcsx2-sdl.cfg"), Path.Combine(root.FullName, "es_input.cfg"));
        const string json = """{"Enabled":true,"EmulatorId":"test-emulator","DeviceGuid":"03000000aabb0000ccdd000000000000","DeviceName":"SDL Test Pad","JoypadIndex":0,"InputEncoding":"SdlGamepad","Backend":"XInput"}""";
        File.WriteAllText(settings, json);
        True(!LaunchPreparation.TryPrepare(root.FullName, "other", "Dolphin.exe"));
        True(!LaunchPreparation.TryPrepare(root.FullName, emulatorId, "pcsx2-qt.exe"));
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe"));
        var first = File.ReadAllText(input);
        True(first.Contains("Buttons/A = `Button A`\r\n") && !first.Contains("Buttons/A = old"));
        True(first.Contains("; Own comment\r\nMain Stick/Dead Zone = 5\r\n") && first.EndsWith(rest));
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe") && File.ReadAllText(input) == first);
        File.WriteAllText(settings, json.Replace("XInput", "SDL"));
        Reject(() => LaunchPreparation.TryPrepare(root.FullName, emulatorId, "Dolphin.exe"));
        True(File.ReadAllText(input) == first);
    }),
    ("PCSX2 renders SDL gamepad buttons, triggers and both stick directions", () =>
    {
        var output = Pcsx2Profile.Render(Path.Combine(fixture, "pcsx2-sdl.cfg"), guid, "SDL Test Pad", 3);
        var expected = new[]
        {
            "[Pad1]", "Type = DualShock2",
            "Circle = SDL-3/FaceEast", "Cross = SDL-3/FaceSouth", "L1 = SDL-3/LeftShoulder",
            "Up = SDL-3/DPadUp", "L2 = SDL-3/+LeftTrigger", "R2 = SDL-3/+RightTrigger",
            "LLeft = SDL-3/-LeftX", "LRight = SDL-3/+LeftX",
            "LUp = SDL-3/-LeftY", "LDown = SDL-3/+LeftY",
            "RLeft = SDL-3/-RightX", "RRight = SDL-3/+RightX",
            "RUp = SDL-3/+RightY", "RDown = SDL-3/-RightY"
        };
        True(output.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet().SetEquals(expected));
        Reject(() => Pcsx2Profile.Render(Path.Combine(fixture, "es_input.cfg"), guid, "Test Pad", 0));
    }),
    ("PCSX2 uses a separate opt-in profile and leaves PCSX2.ini and selector intact", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "pcsx2"));
        var data = Directory.CreateDirectory(Path.Combine(root.FullName, "pcsx2-data", "PCSX2"));
        var iniDir = Directory.CreateDirectory(Path.Combine(data.FullName, "inis"));
        var settings = Path.Combine(root.FullName, "unified-emulator-setup.pcsx2.json");
        var baseline = Path.Combine(iniDir.FullName, "PCSX2.ini");
        var selector = Path.Combine(root.FullName, "unified-emulator-setup.game.ini");
        var profile = Path.Combine(data.FullName, "inputprofiles", Pcsx2Profile.FileName);
        File.Copy(Path.Combine(fixture, "pcsx2-sdl.cfg"), Path.Combine(root.FullName, "es_input.cfg"));
        File.WriteAllText(baseline, "[GPU]\nRenderer = 14\n[Pad2]\nType = None\n");
        File.WriteAllText(selector, "[EmuCore]\nInputProfileName = UnifiedEmulatorSetup\n");
        var before = File.ReadAllBytes(baseline);
        var selectorBefore = File.ReadAllBytes(selector);
        const string json = """{"Enabled":true,"EmulatorId":"test-emulator","DeviceGuid":"03000000aabb0000ccdd000000000000","DeviceName":"SDL Test Pad","JoypadIndex":0,"InputEncoding":"SdlGamepad"}""";
        File.WriteAllText(settings, json.Replace("SdlGamepad", "RawJoystick"));
        True(!LaunchPreparation.TryPrepare(root.FullName, emulatorId, "retroarch.exe"));
        True(!LaunchPreparation.TryPrepare(root.FullName, "other", "pcsx2-qt.exe"));
        Reject(() => LaunchPreparation.TryPrepare(root.FullName, emulatorId, "pcsx2-qt.exe"));
        True(!File.Exists(profile));
        File.WriteAllText(settings, json);
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "pcsx2-qt.exe"));
        var generated = File.ReadAllText(profile);
        True(generated.Contains("Cross = SDL-0/FaceSouth"));
        True(LaunchPreparation.TryPrepare(root.FullName, emulatorId, "pcsx2-qt.exe"));
        True(File.ReadAllText(profile) == generated);
        File.WriteAllText(settings, json.Replace("SDL Test Pad", "Missing"));
        Reject(() => LaunchPreparation.TryPrepare(root.FullName, emulatorId, "pcsx2-qt.exe"));
        True(File.ReadAllText(profile) == generated);
        True(File.ReadAllBytes(baseline).SequenceEqual(before));
        True(File.ReadAllBytes(selector).SequenceEqual(selectorBefore));
        True(!Directory.EnumerateFiles(data.FullName, "*.tmp", SearchOption.AllDirectories).Any());
    }),
    ("buttons, hat, axis and stick pair", () =>
    {
        var text = RetroArchOverlay.Render(Path.Combine(fixture, "es_input.cfg"), guid, "Test Pad", 1);
        var expected = new[]
        {
            "input_player1_joypad_index = \"1\"",
            "input_player1_a_btn = \"2\"", "input_player1_a_axis = \"nul\"",
            "input_player1_b_btn = \"3\"", "input_player1_b_axis = \"nul\"",
            "input_player1_l_btn = \"4\"", "input_player1_l_axis = \"nul\"",
            "input_player1_up_btn = \"h0up\"", "input_player1_up_axis = \"nul\"",
            "input_player1_left_btn = \"nul\"", "input_player1_left_axis = \"-1\"",
            "input_player1_l_x_minus_axis = \"-0\"", "input_player1_l_x_plus_axis = \"+0\"",
            "input_player1_l_x_minus_btn = \"nul\"", "input_player1_l_x_plus_btn = \"nul\""
        };
        True(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet().SetEquals(expected));
    }),
    ("exact GUID and name disambiguate profiles", () =>
    {
        var path = Path.Combine(fixture, "es_input.cfg");
        True(RetroArchOverlay.Render(path, guid.ToUpperInvariant(), "Other Pad", 0)
            .Contains("input_player1_a_btn = \"9\""));
        Reject(() => RetroArchOverlay.Render(path, guid, "Unknown Pad", 0));
        Reject(() => RetroArchOverlay.Render(path, "-1", "Keyboard", 0));
        Reject(() => RetroArchOverlay.Render(path, guid, "Test Pad", -1));
    }),
    ("invalid XML, duplicate profiles and bindings are rejected", () =>
    {
        var path = Path.Combine(directory.FullName, "invalid.cfg");
        var profile = $"<inputConfig type='joystick' deviceGUID='{guid}' deviceName='Test Pad'>";
        const string button = "<input name='a' type='button' id='2' value='1' />";
        foreach (var xml in new[]
        {
            "<inputList>", "<!DOCTYPE inputList><inputList/>",
            $"<inputList>{profile}{button}</inputConfig>{profile}{button}</inputConfig></inputList>",
            $"<inputList>{profile}{button}{button}</inputConfig></inputList>",
            $"<inputList>{profile}<input name='up' type='hat' id='0' value='3'/></inputConfig></inputList>",
            $"<inputList>{profile}<input name='up' type='axis' id='1' value='0'/></inputConfig></inputList>",
            $"<inputList>{profile}<input name='a' type='button' id='65535' value='1'/></inputConfig></inputList>",
            $"<inputList>{profile}<input name='hotkey' type='button' id='2' value='1'/></inputConfig></inputList>"
        })
        {
            File.WriteAllText(path, xml);
            Reject(() => RetroArchOverlay.Render(path, guid, "Test Pad", 0));
        }
    }),
    ("gates launch, keeps base and input intact, replaces only its own output", () =>
    {
        foreach (var name in new[] { "es_input.cfg", "retroarch.cfg", "unified-emulator-setup.json" })
            File.Copy(Path.Combine(fixture, name), Path.Combine(directory.FullName, name));
        var input = Path.Combine(directory.FullName, "es_input.cfg");
        var baseline = Path.Combine(directory.FullName, "retroarch.cfg");
        var output = Path.Combine(directory.FullName, LaunchPreparation.OverlayName);
        var settings = Path.Combine(directory.FullName, "unified-emulator-setup.json");
        var inputBytes = File.ReadAllBytes(input);
        var baseBytes = File.ReadAllBytes(baseline);
        True(!LaunchPreparation.TryPrepare(directory.FullName, emulatorId, "retroarch.exe"));
        var template = File.ReadAllText(settings).Replace("REPLACE_WITH_TEST_EMULATOR_ID", emulatorId);
        File.WriteAllText(settings, template.Replace("false", "true"));
        True(!LaunchPreparation.TryPrepare(directory.FullName, "other", "retroarch.exe"));
        True(!LaunchPreparation.TryPrepare(directory.FullName, emulatorId, "pcsx2-qt.exe"));
        True(!File.Exists(output));
        True(LaunchPreparation.TryPrepare(directory.FullName, emulatorId, Path.Combine(directory.FullName, "retroarch.exe")));
        var first = File.ReadAllText(output);
        True(first.Contains("input_player1_a_btn = \"2\""));
        True(LaunchPreparation.TryPrepare(directory.FullName, emulatorId, "retroarch.exe"));
        True(File.ReadAllText(output) == first);
        File.WriteAllText(settings, template.Replace("false", "true").Replace("Test Pad", "Other Pad"));
        True(LaunchPreparation.TryPrepare(directory.FullName, emulatorId, "retroarch.exe"));
        var second = File.ReadAllText(output);
        True(second.Contains("input_player1_a_btn = \"9\"") && !second.Contains("_up_btn"));
        File.WriteAllText(settings, template.Replace("false", "true").Replace("Test Pad", "Missing Pad"));
        Reject(() => LaunchPreparation.TryPrepare(directory.FullName, emulatorId, "retroarch.exe"));
        True(File.ReadAllText(output) == second);
        True(File.ReadAllBytes(baseline).SequenceEqual(baseBytes));
        True(File.ReadAllBytes(input).SequenceEqual(inputBytes));
        True(!Directory.EnumerateFiles(directory.FullName, "*.tmp").Any());
    }),
    ("Light guns come from RetroArch remaps and get gyro aiming only on SDL pads", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "lightgun")).FullName;
        var retroArch = Directory.CreateDirectory(Path.Combine(root, "RetroArch")).FullName;
        Directory.CreateDirectory(Path.Combine(retroArch, "info"));
        File.WriteAllText(Path.Combine(retroArch, "info", "snes9x_libretro.info"), "corename = \"Snes9x\"\n");
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "input_remapping_directory = \":\\config\\remaps\"\n");
        var remaps = Directory.CreateDirectory(Path.Combine(retroArch, "config", "remaps", "Snes9x")).FullName;
        var games = Directory.CreateDirectory(Path.Combine(root, "Games", "SNES")).FullName;
        var gun = Path.Combine(games, "Battle Clash (USA).zip");
        var pad = Path.Combine(games, "Super Mario World (USA).zip");

        var core = Lightgun.CorePath("-L \"cores\\snes9x_libretro.dll\" -f", retroArch)!;
        True(core == Path.Combine(retroArch, "cores", "snes9x_libretro.dll"));
        True(Lightgun.CorePath("--libretro=C:\\RA\\cores\\x.dll", retroArch) == "C:\\RA\\cores\\x.dll");
        True(Lightgun.CorePath("-f", retroArch) is null);

        True(Lightgun.FindPort(retroArch, core, gun) is null);
        File.WriteAllText(Path.Combine(remaps, "Battle Clash (USA).rmp"), "input_libretro_device_p2 = \"260\"\n");
        True(Lightgun.FindPort(retroArch, core, gun) == 2);
        True(Lightgun.FindPort(retroArch, core, pad) is null);
        File.WriteAllText(Path.Combine(remaps, "SNES.rmp"), "input_libretro_device_p1 = \"1\"\n");
        True(Lightgun.FindPort(retroArch, core, pad) is null);
        File.Delete(Path.Combine(remaps, "SNES.rmp"));
        File.WriteAllText(Path.Combine(remaps, "Snes9x.rmp"), "input_libretro_device_p1 = \"4\"\n");
        True(Lightgun.FindPort(retroArch, core, pad) == 1);
        True(Lightgun.FindPort(retroArch, core, gun) == 2);

        var bindings = Lightgun.RenderBindings(2, 0).Split('\n');
        foreach (var line in new[] { "input_player2_joypad_index = \"0\"", "input_player2_mouse_index = \"0\"",
            "input_player2_gun_trigger_axis = \"+5\"", "input_player2_gun_aux_a_btn = \"10\"",
            "input_player2_gun_start_btn = \"6\"", "menu_mouse_enable = \"false\"" })
            True(bindings.Contains(line));

        var plugin = Directory.CreateDirectory(Path.Combine(root, "plugin")).FullName;
        File.WriteAllText(Path.Combine(plugin, "unified-emulator-setup.json"),
            """{"Enabled":true,"EmulatorId":"test-emulator","GenericXInput":true,"RetroBatHotkeys":true,"RetroArchSdlFallback":true}""");
        var overlay = Path.Combine(plugin, LaunchPreparation.OverlayName);
        var aimed = 0;
        True(LaunchPreparation.TryPrepare(plugin, emulatorId, "retroarch.exe", readSlots: () => [],
            readSdlGamepad: () => new SdlGamepad(0, NintendoLabels: true), findLightgunPort: () => 2,
            observeGyroAim: port => aimed = port));
        var gunLines = File.ReadAllLines(overlay);
        True(aimed == 2 && gunLines.Contains("input_player2_gun_trigger_axis = \"+5\"")
            && gunLines.Contains("input_player2_joypad_index = \"0\"") && gunLines.Contains("input_player3_joypad_index = \"2\"")
            && !gunLines.Contains("input_player2_joypad_index = \"1\"") && !gunLines.Contains("input_player2_gun_trigger_axis = \"nul\""));
        aimed = 0;
        True(LaunchPreparation.TryPrepare(plugin, emulatorId, "retroarch.exe", readSlots: () => [],
            readSdlGamepad: () => new SdlGamepad(0, NintendoLabels: true), findLightgunPort: () => null,
            observeGyroAim: port => aimed = port));
        var plain = File.ReadAllLines(overlay);
        True(aimed == 0 && plain.Contains("menu_mouse_enable = \"true\""));
        // A previous gun game's port 2 settings are put back to RetroArch's defaults.
        foreach (var line in new[] { "input_player2_joypad_index = \"1\"", "input_player2_mouse_index = \"1\"",
            "input_player2_gun_trigger_axis = \"nul\"", "input_player1_gun_select_btn = \"nul\"",
            "input_player4_joypad_index = \"3\"", "input_player1_joypad_index = \"0\"" })
            True(plain.Contains(line));
        True(plain.Count(line => line.StartsWith("input_player1_joypad_index")) == 1);
        True(LaunchPreparation.TryPrepare(plugin, emulatorId, "retroarch.exe", readSlots: () => [0],
            findLightgunPort: () => throw new Exception("XInput pads have no gyro"), observeGyroAim: _ => aimed = 9));
        True(aimed == 0);

        var aim = new GyroAim();
        var moved = (X: 0, Y: 0);
        for (var step = 0; step < 400; step++)
        {
            var (x, y) = aim.Update(0.02f, -0.015f, 0.005f);
            moved = (moved.X + x, moved.Y + y);
        }
        True(Math.Abs(moved.X) <= 4 && Math.Abs(moved.Y) <= 4);
        var turn = (X: 0, Y: 0);
        for (var step = 0; step < 100; step++)
        {
            var (x, y) = aim.Update(0.02f, 0.5f + -0.015f, 0.005f);
            turn = (turn.X + x, turn.Y + y);
        }
        True(turn.X is < -480 and > -520 && Math.Abs(turn.Y) <= 2);
        aim.Faster();
        True(Math.Abs(aim.Speed - GyroAim.DefaultSpeed * GyroAim.SpeedStep) < 0.5f);
        for (var step = 0; step < 100; step++)
            aim.Slower();
        True(aim.Speed == GyroAim.MinSpeed);

        var speeds = Path.Combine(root, "gyro-speeds.json");
        True(GyroSpeeds.Read(speeds, "Arcade/Alien3") == GyroAim.DefaultSpeed);
        GyroSpeeds.Write(speeds, "Arcade/Alien3", 3045.4f);
        GyroSpeeds.Write(speeds, "SNES/Battle Clash", 1500f);
        True(GyroSpeeds.Read(speeds, "Arcade/Alien3") == 3045f && GyroSpeeds.Read(speeds, "SNES/Battle Clash") == 1500f);
        File.WriteAllText(speeds, "not json");
        True(GyroSpeeds.Read(speeds, "Arcade/Alien3") == GyroAim.DefaultSpeed);
        GyroSpeeds.WriteAll(speeds, new Dictionary<string, float> { [GyroSpeeds.DefaultKey] = 2500f, ["SNES/Battle Clash"] = 99999f });
        True(GyroSpeeds.Read(speeds, "Arcade/Alien3") == 2500f && GyroSpeeds.Read(speeds, "SNES/Battle Clash") == GyroAim.MaxSpeed);
        True(GyroSpeeds.ReadAll(speeds).Count == 2);
        True(GyroAim.ToPercent(GyroAim.DefaultSpeed) == 100 && GyroAim.ToPercent(2300f) == 115
            && GyroAim.ToPercent(GyroAim.MinSpeed) == 15 && GyroAim.ToPercent(GyroAim.MaxSpeed) == 600
            && GyroAim.FromPercent(150) == 3000f);
    }),
    ("Texts follow LaunchBox's language and every language has every text", () =>
    {
        foreach (var language in Texts.Supported)
        {
            var texts = Texts.For(language);
            foreach (var key in Texts.Keys)
                True(!string.IsNullOrWhiteSpace(texts[key]));
            True(texts.Format("OsdSpeed", 115).Contains("115"));
        }
        True(Texts.For("pt-BR").Language == "pt" && Texts.For("ja").Language == "en" && Texts.For(null).Language == "en");
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "launchbox-language")).FullName;
        Directory.CreateDirectory(Path.Combine(root, "Data"));
        var plugin = Directory.CreateDirectory(Path.Combine(root, "Plugins", "UnifiedEmulatorSetup")).FullName;
        True(Texts.ForPluginDirectory(plugin).Language == "en");
        File.WriteAllText(Path.Combine(root, "Data", "Settings.xml"), "<LaunchBox><Settings><Language>fr</Language></Settings></LaunchBox>");
        True(Texts.ForPluginDirectory(plugin)["Save"] == "Enregistrer");
        File.WriteAllText(Path.Combine(root, "Data", "Settings.xml"), "<LaunchBox><broken>");
        True(Texts.ForPluginDirectory(plugin).Language == "en");
    }),
    ("Every button table points at buttons its drawing has", () =>
    {
        var art = new DirectoryInfo(AppContext.BaseDirectory);
        while (art is not null && !Directory.Exists(Path.Combine(art.FullName, "src", "LaunchBox", "art")))
            art = art.Parent;
        True(art is not null);
        HashSet<string> Ids(string name) => System.Xml.Linq.XDocument.Load(Path.Combine(art!.FullName, "src", "LaunchBox", "art", name + ".svg"))
            .Descendants().Select(e => (string?)e.Attribute("data-btn")).OfType<string>().ToHashSet();
        True(ButtonLayouts.Sources.ToHashSet().SetEquals(Ids(ButtonLayouts.SourceArt)));
        foreach (var layout in ButtonLayouts.Consoles.Concat(ButtonLayouts.Arcade))
        {
            var ids = Ids(layout.Art);
            True(layout.Map.Keys.All(ButtonLayouts.Sources.Contains));
            True(layout.Map.Values.SelectMany(targets => targets).All(ids.Contains));
            True(Texts.Keys.Contains(layout.NoteKey));
        }
        True(ButtonLayouts.Arcade.All(panel => Texts.Keys.Contains(panel.Name) && Texts.Keys.Contains(panel.NoteKey)) && Texts.Keys.Contains("NoteArcade"));
        // One general panel, with every button of the pad on it, and driving, which has controls of its own.
        True(ButtonLayouts.Arcade.Select(panel => panel.Name).SequenceEqual(["ArcadePanel", "ArcadeDrive"]));
        True(Texts.Supported.All(language => Texts.For(language)["NoteGuns"] is var guns && new[] { "{0}", "{1}", "{2}" }.All(guns.Contains)));
        // The driving panel says what Supermodel is given: triggers, right-stick lever, shoulder shifts and the views.
        var drive = ButtonLayouts.Arcade[1];
        True(drive.Map["rs"][0] == "gear" && !SystemControls.CanChange(drive, "gear", "rs") && SystemControls.CanChange(drive, "shiftup", "rb"));
        True(new[] { "a", "b", "x", "y", "lb", "rb", "lt", "rt" }.All(source => ButtonLayouts.Arcade[0].Map[source] is [['b', _]]
            && SystemControls.CanChange(ButtonLayouts.Arcade[0], ButtonLayouts.Arcade[0].Map[source][0], source)));
        // FBNeo's Modern: the same panel with the third column on RB/RT and the fourth on LB/LT; one set of changes for both.
        var modern = ButtonLayouts.ArcadeModern;
        True(ButtonLayouts.IsArcade(modern) && SystemControls.Key(modern) == SystemControls.Arcade && modern.Art == ButtonLayouts.Arcade[0].Art);
        True(string.Join(" ", new[] { "b1", "b2", "b3", "b4", "b5", "b6", "b7", "b8" }.Select(button => ButtonLayouts.SourceFor(modern, button))) == "x y rb lb a b rt lt"
            && string.Join(" ", new[] { "b1", "b2", "b3", "b4", "b5", "b6", "b7", "b8" }.Select(button => ButtonLayouts.SourceFor(ButtonLayouts.Arcade[0], button))) == "x y lb lt a b rb rt"
            && new[] { "start", "coin", "stick" }.All(button => ButtonLayouts.SourceFor(modern, button) == ButtonLayouts.SourceFor(ButtonLayouts.Arcade[0], button)));
        True(Texts.Supported.All(language => Texts.For(language)[modern.NoteKey] is var modernNote && modernNote.Contains("Modern") && modernNote.Contains("5-6-1-2")));
        var snes = ButtonLayouts.Consoles.Single(layout => layout.Art == "snes");
        True(snes.Map["a"].Single() == "B" && ButtonLayouts.SourceFor(snes, "Y") == "x");
    }),
    ("The settings window changes only its switches in unified-emulator-setup.json", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "plugin-settings")).FullName;
        True(!PluginSettings.Load(root).Get("Enabled") && PluginSettings.Load(root).Get("BigBoxSdlNavigation"));
        File.WriteAllText(Path.Combine(root, PluginSettings.FileName),
            """{"Enabled":true,"EmulatorId":"abc","GenericXInput":true,"Future":{"x":1},"RetroBatHotkeys":false}""");
        var settings = PluginSettings.Load(root);
        True(settings.EmulatorId == "abc" && settings.Get("Enabled") && !settings.Get("RetroBatHotkeys")
            && settings.Get("RetroArchGyroAim"));
        settings.Set("RetroBatHotkeys", true);
        settings.Set("BigBoxSdlNavigation", false);
        settings.Save(root);
        var saved = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root, PluginSettings.FileName)))!;
        True(saved["GenericXInput"]!.GetValue<bool>() && saved["Future"]!["x"]!.GetValue<int>() == 1
            && saved["RetroBatHotkeys"]!.GetValue<bool>() && !saved["BigBoxSdlNavigation"]!.GetValue<bool>());
        True(BigBoxNavigation.ReadEmulatorId(root) is null);
        var refused = false;
        try { PluginSettings.Load(root).Set("GenericXInput", false); }
        catch (ArgumentOutOfRangeException) { refused = true; }
        True(refused);
    }),
    ("Supermodel gets the desktop resolution in [ Global ] and full screen unless a window was chosen", () =>
    {
        const string defaults = "; XResolution = 496 is the default\n[ Global ]\n\n; Graphics\nWideScreen = false\nStretch = false\n\n[ scud ]\nXResolution = 640\n";
        var set = DisplayResolution.Supermodel(defaults, 3840, 2160);
        True(set == "; XResolution = 496 is the default\n[ Global ]\nXResolution = 3840\nYResolution = 2160\nFullScreen = 1\n\n; Graphics\nWideScreen = 0\nStretch = false\n\n[ scud ]\nXResolution = 640\n");
        True(DisplayResolution.Supermodel(set, 3840, 2160) == set);

        const string configured = "[ Global ]\r\nFullScreen = 0\r\nXResolution = 1280 ; mine\r\nYResolution=720\r\n";
        True(DisplayResolution.Supermodel(configured, 1920, 1080) == "[ Global ]\r\nWideScreen = 0\r\nFullScreen = 0\r\nXResolution = 1920 ; mine\r\nYResolution=1080\r\n");
        True(DisplayResolution.Supermodel("[ daytona2 ]\nMusicVolume = 120\n", 1920, 1080)
            == "[ daytona2 ]\nMusicVolume = 120\n[ Global ]\nXResolution = 1920\nYResolution = 1080\nFullScreen = 1\nWideScreen = 0\n");
    }),
    ("Model 2 gets the desktop resolution in [Renderer] and keeps comments, other keys and other sections", () =>
    {
        const string ini = "[Renderer]\r\nForceSync=1\r\nFullScreenWidth=640\t\t;Width\r\nFullScreenHeight=480\r\nWideScreenWindow=1\r\nFullMode=0\t;menu\r\nAutoFull=1\t;menu\r\n\r\n[Input]\r\nXInput=1\r\n";
        True(DisplayResolution.Model2(ini, 2560, 1440)
            == "[Renderer]\r\nForceSync=1\r\nFullScreenWidth=2560\t\t;Width\r\nFullScreenHeight=1440\r\nWideScreenWindow=0\r\nFullMode=4\t;menu\r\nAutoFull=0\t;menu\r\n\r\n[Input]\r\nXInput=1\r\n");
        True(DisplayResolution.Model2("[Renderer]\nForceSync=1\n[Input]\n", 1920, 1080)
            == "[Renderer]\nFullScreenWidth=1920\nFullScreenHeight=1080\nFullMode=4\nAutoFull=0\nWideScreenWindow=0\nForceSync=1\n[Input]\n");
    }),
    ("The Model 2 Emulator is told the folder of the game's ROM in [RomDirs], keeping the other folders", () =>
    {
        var root = Directory.CreateDirectory(Path.Combine(directory.FullName, "roms-model2")).FullName;
        var emulator = Directory.CreateDirectory(Path.Combine(root, "Emulators", "m2emulator")).FullName;
        var games = Directory.CreateDirectory(Path.Combine(root, "Games", "Sega Model 2")).FullName;
        const string relative = @"..\..\Games\Sega Model 2";

        // A folder from another PC is replaced, keeping the comment; the emulator's own roms folder needs nothing.
        const string copied = "[RomDirs]\r\nDir1=..\\..\\roms\\model2\t;old\r\n[Renderer]\r\nAutoFull=0\r\n";
        True(EmulatorRoms.Model2RomDirs(copied, emulator, games)
            == $"[RomDirs]\r\nDir1={relative}\t;old\r\n[Renderer]\r\nAutoFull=0\r\n");
        True(EmulatorRoms.Model2RomDirs(copied, emulator, Path.Combine(emulator, "roms")) == copied);

        // An existing folder stays, and the game's goes to the next free DirN; one already listed is left alone.
        var other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        var kept = $"[RomDirs]\n;Dir1=c:\\roms\nDir1={other}\n[Input]\n";
        var added = EmulatorRoms.Model2RomDirs(kept, emulator, games);
        True(added == $"[RomDirs]\n;Dir1=c:\\roms\nDir1={other}\nDir2={relative}\n[Input]\n");
        True(EmulatorRoms.Model2RomDirs(added, emulator, games) == added);
        var listed = $"[RomDirs]\nDir1={games}\\\n";
        True(EmulatorRoms.Model2RomDirs(listed, emulator, games) == listed);
        True(EmulatorRoms.Model2RomDirs("[Input]\nXInput=1\n", emulator, games) == $"[Input]\nXInput=1\n[RomDirs]\nDir1={relative}\n");

        // Only for the Model 2 Emulator, with the first file kept once as .original.
        var ini = Path.Combine(emulator, "EMULATOR.INI");
        File.WriteAllText(ini, copied + "[Input]\r\nXInput=1\r\n");
        var rom = Path.Combine(games, "daytona.zip");
        True(EmulatorRoms.Prepare(Path.Combine(emulator, "supermodel.exe"), rom) is null);
        True(EmulatorRoms.Prepare(Path.Combine(emulator, "EMULATOR.EXE"), rom) == ini);
        True(File.ReadAllText(ini).Contains($"Dir1={relative}\t;old")
            && File.ReadAllText(ini + ".original") == copied + "[Input]\r\nXInput=1\r\n");
        True(EmulatorRoms.Prepare(Path.Combine(emulator, "emulator_multicpu.exe"), rom) is null);
        True(EmulatorRoms.Prepare(Path.Combine(emulator, "EMULATOR.EXE"), "daytona.zip") is null);
        True(PluginSettings.EmulatorSwitches.Contains(("FindRoms", true)));
        // A second romset: the emulator already finds the game in a listed folder (or its own roms folder), so the
        // game's folder (another emulator's romset, FBNeo's) is not added before or after it.
        var model2Set = Directory.CreateDirectory(Path.Combine(root, "Games", "Model 2 set")).FullName;
        var fbneoSet = Directory.CreateDirectory(Path.Combine(root, "Games", "Arcade")).FullName;
        File.WriteAllText(Path.Combine(model2Set, "doa.zip"), "");
        File.WriteAllText(Path.Combine(fbneoSet, "doa.zip"), "");
        var own = $"[RomDirs]\nDir1={model2Set}\n";
        True(EmulatorRoms.Model2RomDirs(own, emulator, fbneoSet, "doa.zip") == own);
        True(EmulatorRoms.Model2RomDirs(own, emulator, fbneoSet, "vf2.zip") == $"[RomDirs]\nDir1={model2Set}\nDir2=..\\..\\Games\\Arcade\n");
        Directory.CreateDirectory(Path.Combine(emulator, "roms"));
        File.WriteAllText(Path.Combine(emulator, "roms", "vf2.zip"), "");
        True(EmulatorRoms.Model2RomDirs(own, emulator, fbneoSet, "vf2.zip") == own);
        var far = Directory.CreateDirectory(Path.Combine(directory.FullName, "far-roms")).FullName;
        True(EmulatorRoms.Model2RomDirs("[RomDirs]\n", emulator, far) == $"[RomDirs]\nDir1={far}\n");

        // Files saved while the plugin was called Controller Manager get the new names; a new one already there wins.
        var plugin = Directory.CreateDirectory(Path.Combine(root, "Plugins", "UnifiedEmulatorSetup")).FullName;
        File.WriteAllText(Path.Combine(plugin, "controller-manager.json"), "{\"FindRoms\": false}");
        File.WriteAllText(Path.Combine(plugin, "controller-manager.model2.json"), "{\"Enabled\": false}");
        File.WriteAllText(Path.Combine(plugin, "controller-manager.log"), "old");
        File.WriteAllText(Path.Combine(plugin, "unified-emulator-setup.log"), "new");
        True(OldPluginNames.Migrate(plugin).Count == 2);
        True(!PluginSettings.Load(plugin).Get("FindRoms") && PluginSettings.Load(plugin).Get("Model2Fullscreen"));
        True(File.Exists(Path.Combine(plugin, "unified-emulator-setup.model2.json")));
        True(File.ReadAllText(Path.Combine(plugin, "unified-emulator-setup.log")) == "new");
        True(OldPluginNames.Migrate(plugin).Count == 0);
    }),
    ("The resolution goes only to recognised emulator folders, keeping the first file once as .original", () =>
    {
        var supermodel = Directory.CreateDirectory(Path.Combine(directory.FullName, "resolution-supermodel", "Config")).Parent!.FullName;
        var supermodelIni = Path.Combine(supermodel, "Config", "Supermodel.ini");
        File.WriteAllText(supermodelIni, "[ Global ]\nXResolution = 496\nYResolution = 384\nFullScreen = 1\n");
        var executable = Path.Combine(supermodel, "supermodel.exe");
        True(DisplayResolution.Prepare(executable, 3840, 2160).SequenceEqual([supermodelIni]));
        True(File.ReadAllText(supermodelIni) == "[ Global ]\nWideScreen = 0\nXResolution = 3840\nYResolution = 2160\nFullScreen = 1\n");
        True(File.ReadAllText(supermodelIni + ".original").Contains("XResolution = 496"));
        True(DisplayResolution.Prepare(executable, 3840, 2160).Count == 0);
        True(DisplayResolution.Prepare(executable, 1920, 1080).SequenceEqual([supermodelIni]));
        True(File.ReadAllText(supermodelIni + ".original").Contains("XResolution = 496"));
        True(DisplayResolution.Prepare(executable, 0, 0).Count == 0);
        True(DisplayResolution.Prepare("supermodel.exe", 1920, 1080).Count == 0);

        // A base the input plugin rebuilds Supermodel.ini from gets the same keys, widescreen only when chosen.
        var supermodelBase = Path.Combine(supermodel, "Config", "Supermodel.base.ini");
        File.WriteAllText(supermodelBase, "[ Global ]\nWideScreen = 0\n");
        True(DisplayResolution.Prepare(executable, 1920, 1080, widescreen: true).SequenceEqual([supermodelIni, supermodelBase]));
        True(File.ReadAllText(supermodelBase) == "[ Global ]\nXResolution = 1920\nYResolution = 1080\nFullScreen = 1\nWideScreen = 1\n");
        True(File.ReadAllText(supermodelIni).Contains("WideScreen = 1"));
        True(File.ReadAllText(supermodelBase + ".original") == "[ Global ]\nWideScreen = 0\n");
        True(DisplayResolution.Supermodel("[ Global ]\nWideScreen = 1\n", 1920, 1080, widescreen: false).Contains("WideScreen = 0"));

        var model2 = Directory.CreateDirectory(Path.Combine(directory.FullName, "resolution-model2")).FullName;
        var model2Ini = Path.Combine(model2, "EMULATOR.INI");
        File.WriteAllText(model2Ini, "[Renderer]\r\nFullScreenWidth=640\r\nFullScreenHeight=480\r\n");
        True(DisplayResolution.Prepare(Path.Combine(model2, "emulator_multicpu.exe"), 1920, 1080).Count == 0); // no [Input]
        File.AppendAllText(model2Ini, "[Input]\r\n");
        True(DisplayResolution.Prepare(Path.Combine(model2, "EMULATOR.EXE"), 1920, 1080).SequenceEqual([model2Ini]));
        True(File.ReadAllText(model2Ini) == "[Renderer]\r\nFullMode=4\r\nAutoFull=0\r\nWideScreenWindow=0\r\nFullScreenWidth=1920\r\nFullScreenHeight=1080\r\n[Input]\r\n");
        True(DisplayResolution.Prepare(Path.Combine(model2, "pcsx2-qt.exe"), 1920, 1080).Count == 0);
        True(PluginSettings.EmulatorSwitches.Contains(("Model2Fullscreen", true)) && PluginSettings.EmulatorSwitches.Contains(("SupermodelWidescreen", false))
            && PluginSettings.EmulatorSwitches.Contains(("Model2Widescreen", false)));
        True(DisplayResolution.Model2("[Renderer]\nAutoFull=0\nWideScreenWindow=0\n", 1920, 1080, stretch: true)
            == "[Renderer]\nFullScreenWidth=1920\nFullScreenHeight=1080\nFullMode=4\nAutoFull=1\nWideScreenWindow=0\n");
        // Model 2 in 4:3: the 4:3 mode as tall as the desktop, else the tallest lower one, none on a 4:3 desktop.
        (int, int)[] modes = [(1920, 1200), (1600, 1200), (1440, 1080), (1280, 960), (1024, 768), (800, 600)];
        True(DisplayResolution.Model2FourThree(modes, 1920, 1200) == (1600, 1200));
        True(DisplayResolution.Model2FourThree(modes, 1920, 1080) == (1440, 1080));
        True(DisplayResolution.Model2FourThree([(2560, 1440), (1600, 1200), (1024, 768)], 2560, 1440) == (1600, 1200));
        True(DisplayResolution.Model2FourThree([(1920, 1080), (1280, 720)], 1920, 1080) is null);
        True(DisplayResolution.Model2FourThree(modes, 1600, 1200) is null);
        // Widescreen comes from the game's LUA script: its first wide= line, only in scripts with widescreen.
        const string luaWide = "function Init()\r\n\twide=true\r\nend\r\nfunction Frame()\r\n\tif wide==true then Model2_SetWideScreen(1) end\r\n\twide=true\r\nend\r\n";
        True(DisplayResolution.Model2WideScript(luaWide, false) == luaWide.Replace("\twide=true\r\nend\r\nfunction", "\twide=false\r\nend\r\nfunction"));
        True(DisplayResolution.Model2WideScript(luaWide, true) == luaWide);
        True(DisplayResolution.Model2WideScript("\twide=false\r\nModel2_SetWideScreen(0)\r\n", true) == "\twide=false\r\nModel2_SetWideScreen(0)\r\n");
        var luaFolder = Directory.CreateDirectory(Path.Combine(directory.FullName, "model2-lua", "scripts")).FullName;
        File.WriteAllText(Path.Combine(luaFolder, "vf2.lua"), luaWide);
        // The settings window names the games whose script has no widescreen (or that have none); gun games stay 4:3 anyway.
        File.WriteAllText(Path.Combine(luaFolder, "daytona.lua"), "function Init()\r\nend\r\n");
        True(DisplayResolution.Model2HasWideScript(Path.GetDirectoryName(luaFolder)!, "VF2")
            && !DisplayResolution.Model2HasWideScript(Path.GetDirectoryName(luaFolder)!, "daytona")
            && !DisplayResolution.Model2HasWideScript(Path.GetDirectoryName(luaFolder)!, "fvipers")
            && !DisplayResolution.Model2HasWideScript(Path.GetDirectoryName(luaFolder)!, "..\\vf2"));
        True(DisplayResolution.Model2Widescreen(Path.GetDirectoryName(luaFolder)!, "VF2", false) is { } luaChanged
            && File.ReadAllText(luaChanged).Contains("\twide=false") && File.ReadAllText(luaChanged + ".original") == luaWide);
        True(DisplayResolution.Model2Widescreen(Path.GetDirectoryName(luaFolder)!, "vf2", false) is null
            && DisplayResolution.Model2Widescreen(Path.GetDirectoryName(luaFolder)!, "..\\vf2", true) is null);
        True(EmulatorOptions.For(GameControls.Model2)!.Options.Any(option => option.Key == "Model2Widescreen" && option.PerGame && !option.Default));
        // Supermodel's vibration: ForceFeedback in [ Global ], on by default.
        var vibration = Directory.CreateDirectory(Path.Combine(directory.FullName, "supermodel-vibration", "Config")).FullName;
        File.WriteAllText(Path.Combine(vibration, "Supermodel.ini"), "[ Global ]\r\nForceFeedback = 0 ; off\r\nInputSystem = xinput\r\n");
        var vibrationExe = Path.Combine(Path.GetDirectoryName(vibration)!, "supermodel.exe");
        True(DisplayResolution.SupermodelVibration(vibrationExe, true).Count == 1
            && File.ReadAllText(Path.Combine(vibration, "Supermodel.ini")) == "[ Global ]\r\nForceFeedback = 1 ; off\r\nInputSystem = xinput\r\n");
        True(DisplayResolution.SupermodelVibration(vibrationExe, true).Count == 0 && DisplayResolution.SupermodelVibration(null, true).Count == 0);
        True(PluginSettings.EmulatorSwitches.Contains(("SupermodelVibration", true)));
        // Model 2's VSync: ForceSync in [Renderer], on by default (a fresh EMULATOR.INI has 0 and the games judder).
        var sync = Directory.CreateDirectory(Path.Combine(directory.FullName, "model2-sync")).FullName;
        File.WriteAllText(Path.Combine(sync, "EMULATOR.INI"), "[Renderer]\r\nForceSync=0\r\nFrameskip=-1\r\n[Input]\r\nXInput=1\r\n");
        var syncExe = Path.Combine(sync, "emulator_multicpu.exe");
        True(DisplayResolution.Model2Sync(syncExe, true).Count == 1
            && File.ReadAllText(Path.Combine(sync, "EMULATOR.INI")) == "[Renderer]\r\nForceSync=1\r\nFrameskip=-1\r\n[Input]\r\nXInput=1\r\n");
        True(DisplayResolution.Model2Sync(syncExe, true).Count == 0 && DisplayResolution.Model2Sync(vibrationExe, true).Count == 0
            && DisplayResolution.Model2Sync(syncExe, false).Count == 1 && File.ReadAllText(Path.Combine(sync, "EMULATOR.INI")).Contains("ForceSync=0"));
        True(EmulatorOptions.For(GameControls.Model2)!.Options.Any(option => option.Key == "Model2VSync" && option.Default && !option.PerGame));
        var allOptions = EmulatorOptions.Emulators.SelectMany(emulator => emulator.Options).ToList();
        True(allOptions.All(option => Texts.Supported.All(language =>
            Texts.For(language)[option.Text] != option.Text && Texts.For(language)[option.Text + ".Detail"] != option.Text + ".Detail"
            && (!option.PerGame || Texts.For(language)[option.Text + ".Column"] != option.Text + ".Column"))));
        True(allOptions.Select(option => option.Key).Distinct().Count() == allOptions.Count
            && PluginSettings.EmulatorSwitches.Count == allOptions.Count);
    }),
    ("The desktop-resolution switch became one option per emulator, and old files keep their choice", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "resolution-keys")).FullName;
        var file = Path.Combine(plugin, PluginSettings.FileName);
        string[] keys = ["Model2Fullscreen", "SupermodelFullscreen"];
        // No file: all on.
        True(keys.All(key => PluginSettings.Load(plugin).Get(key)));
        // The old switch off and none of the new ones: all off.
        File.WriteAllText(file, """{"MatchDesktopResolution":false}""");
        True(keys.All(key => !PluginSettings.Load(plugin).Get(key)));
        // A new key beside the old one wins; the others take the old one's value.
        File.WriteAllText(file, """{"MatchDesktopResolution":false,"Model2Fullscreen":true}""");
        var mixed = PluginSettings.Load(plugin);
        True(mixed.Get("Model2Fullscreen") && !mixed.Get("SupermodelFullscreen"));
        // Saving writes the new keys and drops the old one.
        mixed.Save(plugin);
        var saved = File.ReadAllText(file);
        True(!saved.Contains("MatchDesktopResolution") && saved.Contains("\"SupermodelFullscreen\": false") && saved.Contains("\"Model2Fullscreen\": true"));
        True(EmulatorOptions.ResolutionKey("retroarch.exe") is null && EmulatorOptions.ResolutionKey("EMULATOR.EXE") == "Model2Fullscreen"
            && EmulatorOptions.ResolutionKey("emulator_multicpu.exe") == "Model2Fullscreen" && EmulatorOptions.ResolutionKey("Supermodel.exe") == "SupermodelFullscreen"
            && EmulatorOptions.ResolutionKey("dolphin.exe") is null && EmulatorOptions.ResolutionKey(null) is null);
        // RetroArch has its own page with the options that were on the main page; their keys and defaults stay.
        True(PluginSettings.Switches.Select(entry => entry.Key).SequenceEqual(["Enabled", "RetroBatHotkeys", "BigBoxSdlNavigation", "MenuNintendoLetters"]));
        True(EmulatorOptions.Emulators[0].Kind == GameControls.RetroArch
            && EmulatorOptions.Emulators[0].Options.Select(option => option.Key).SequenceEqual(["RetroArchSdlFallback", "RetroArchGyroAim", "RetroArchFbneoStrict", "RetroArchStickDpad", "RetroArchFbneoModern", "RetroArchStvService", "RetroArchDosConf", "RetroArchDosExit", "RetroArchPgxp", "RetroArchVSync"])
            && EmulatorOptions.Emulators[0].Options.All(option => !option.PerGame));
        var fresh = PluginSettings.Load(Directory.CreateDirectory(Path.Combine(plugin, "none")).FullName);
        True(!fresh.Get("RetroArchSdlFallback") && fresh.Get("RetroArchGyroAim"));
        True(EmulatorOptions.For(GameControls.Model2)!.Options[0].Key == "Model2Fullscreen" && EmulatorOptions.For(GameControls.Supermodel)!.Options[0].Key == "SupermodelFullscreen");
        // Big Box navigation needs the SDL option, which is on RetroArch's page now: its text names it.
        True(Texts.Supported.All(language => Texts.For(language)["BigBoxSdlNavigation.Detail"].Contains(Texts.For(language)["RetroArchSdlFallback"])));
    }),
    ("Each emulator's options are in groups: the picture, the controller, starting and leaving games", () =>
    {
        string Keys(string kind, OptionGroup group) => string.Join(" ", EmulatorOptions.For(kind)!.Options.Where(option => option.Group == group).Select(option => option.Key));
        True(Keys(GameControls.RetroArch, OptionGroup.Picture) == "RetroArchPgxp RetroArchVSync");
        True(Keys(GameControls.RetroArch, OptionGroup.Controller) == "RetroArchSdlFallback RetroArchGyroAim RetroArchStickDpad RetroArchFbneoModern RetroArchStvService");
        True(Keys(GameControls.RetroArch, OptionGroup.Games) == "RetroArchFbneoStrict RetroArchDosConf RetroArchDosExit");
        True(Keys(GameControls.Model2, OptionGroup.Picture) == "Model2Fullscreen Model2Widescreen Model2VSync" && Keys(GameControls.Model2, OptionGroup.Games) == "FindRoms");
        True(Keys(GameControls.Supermodel, OptionGroup.Controller) == "SupermodelVibration SupermodelGyroAim SupermodelTestHold");
        True(Keys(GameControls.Dolphin, OptionGroup.Picture) == "DolphinFullscreen DolphinSharp DolphinVSync DolphinWidescreen"
            && Keys(GameControls.Dolphin, OptionGroup.Controller) == "DolphinTestHold" && Keys(GameControls.Dolphin, OptionGroup.Games) == "DolphinQuietExit");
        True(Keys(GameControls.Eden, OptionGroup.Picture) == "EdenSharp EdenDocked" && Keys(GameControls.Eden, OptionGroup.Games) == "EdenQuietExit");
        True(Texts.Supported.All(language => Enum.GetNames<OptionGroup>().All(group => Texts.For(language)["Group." + group] is { Length: > 0 } title && title != "Group." + group)));
    }),
    ("A game's own emulator options win over the emulator's defaults; only per-game options are kept", () =>
    {
        var plugin = Directory.CreateDirectory(Path.Combine(directory.FullName, "game-options")).FullName;
        var path = Path.Combine(plugin, GameOptions.FileName);
        GameOptions.WriteAll(path, new Dictionary<string, Dictionary<string, bool>>
        {
            ["pcsx2/gt4"] = new() { ["Pcsx2Widescreen"] = true, ["Pcsx2Fullscreen"] = false },
            ["dolphin/empty"] = new()
        });
        var all = GameOptions.ReadAll(path);
        True(all.Count == 1 && all["pcsx2/gt4"].Count == 1 && all["pcsx2/gt4"]["Pcsx2Widescreen"]);
        var own = GameOptions.Read(plugin, @"C:\x\pcsx2-qt.exe", @"D:\PS2\GT4.iso");
        var settings = PluginSettings.Load(plugin);
        var display = EmulatorOptions.Display(settings, own, GameControls.Pcsx2);
        True(display.Widescreen && display.Fullscreen && display.VSync);
        True(!EmulatorOptions.Display(settings, GameOptions.Read(plugin, @"C:\x\pcsx2-qt.exe", @"D:\PS2\Other.iso"), GameControls.Pcsx2).Widescreen);
        True(GameOptions.Read(plugin, @"C:\x\retroarch.exe", @"D:\PS2\GT4.iso").Count == 0);
        GameOptions.WriteAll(path, new Dictionary<string, Dictionary<string, bool>>());
        True(!File.Exists(path));
    }),
    ("Flycast in RetroArch gets the sharpest 4:3 internal resolution that fits the screen, in its own core options", () =>
    {
        True(DisplayResolution.FlycastResolution(3840, 2160) == "2880x2160");
        True(DisplayResolution.FlycastResolution(1920, 1080) == "1440x1080");
        True(DisplayResolution.FlycastResolution(1920, 1200) == "1600x1200");
        True(DisplayResolution.FlycastResolution(2560, 1440) == "1920x1440");
        True(DisplayResolution.FlycastResolution(800, 480) == "640x480");
        True(DisplayResolution.IsFlycast(@"-L ""cores\flycast_libretro.dll"" -f --appendconfig ""x.cfg"""));
        True(!DisplayResolution.IsFlycast(@"-L ""cores\fbneo_libretro.dll"" -f") && !DisplayResolution.IsFlycast(null));
        True(DisplayResolution.Flycast("reicast_widescreen_hack = \"disabled\"\r\nreicast_internal_resolution = \"640x480\"\r\n", 1920, 1080)
            == "reicast_widescreen_hack = \"disabled\"\r\nreicast_internal_resolution = \"1440x1080\"\r\n");
        True(DisplayResolution.Flycast("reicast_widescreen_hack = \"disabled\"\n", 1920, 1080)
            == "reicast_widescreen_hack = \"disabled\"\nreicast_internal_resolution = \"1440x1080\"\n");

        var retroArch = Directory.CreateDirectory(Path.Combine(directory.FullName, "resolution-retroarch")).FullName;
        var executable = Path.Combine(retroArch, "retroarch.exe");
        const string line = @"-L ""cores\flycast_libretro.dll"" -f";
        True(DisplayResolution.Prepare(executable, 3840, 2160, commandLine: line).Count == 0); // no retroarch.cfg
        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "global_core_options = \"false\"\nrgui_config_directory = \":\\config\"\n");
        var options = Path.Combine(retroArch, "config", "Flycast", "Flycast.opt");
        True(DisplayResolution.Prepare(executable, 3840, 2160, commandLine: @"-L ""cores\snes9x_libretro.dll""").Count == 0);
        True(DisplayResolution.Prepare(executable, 3840, 2160, commandLine: line).SequenceEqual([options]));
        True(File.ReadAllText(options) == "reicast_internal_resolution = \"2880x2160\"\n" && !File.Exists(options + ".original"));
        True(DisplayResolution.Prepare(executable, 3840, 2160, commandLine: line).Count == 0);
        File.WriteAllText(options, "reicast_internal_resolution = \"640x480\"\nreicast_region = \"Default\"\n");
        True(DisplayResolution.Prepare(executable, 1920, 1080, commandLine: line).SequenceEqual([options]));
        True(File.ReadAllText(options) == "reicast_internal_resolution = \"1440x1080\"\nreicast_region = \"Default\"\n");
        True(File.ReadAllText(options + ".original").Contains("640x480"));

        File.WriteAllText(Path.Combine(retroArch, "retroarch.cfg"), "global_core_options = \"true\"\n");
        True(DisplayResolution.FlycastOptionsPath(retroArch) == Path.Combine(retroArch, "retroarch-core-options.cfg"));
    })
};

var failures = 0;
try
{
    foreach (var (name, run) in cases)
    {
        try { run(); Console.WriteLine($"PASS {name}"); }
        catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex}"); }
    }
}
finally
{
    directory.Delete(recursive: true);
}
Console.WriteLine($"{cases.Length - failures}/{cases.Length} passed");
return failures == 0 ? 0 : 1;

static void True(bool condition)
{
    if (!condition) throw new InvalidOperationException("Assertion failed.");
}

static void Reject(Action action)
{
    try { action(); }
    catch (InvalidDataException) { return; }
    throw new InvalidOperationException("Expected InvalidDataException.");
}


static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

/// <summary>Answers every request with the same bytes: no test goes to the network.</summary>
sealed class Answers(byte[] body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
}
