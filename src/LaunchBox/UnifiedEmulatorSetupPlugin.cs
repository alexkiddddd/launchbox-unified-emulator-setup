using System.Diagnostics;
using System.Text.Json;
using UnifiedEmulatorSetup.Core;
using Unbroken.LaunchBox.Plugins;
using Unbroken.LaunchBox.Plugins.Data;

namespace UnifiedEmulatorSetup.LaunchBox;

public sealed class UnifiedEmulatorSetupPlugin : IGameLaunchingPlugin
{
    private int inputSession;
    private int gyroSession;

    public void OnBeforeGameLaunching(IGame? game, IAdditionalApplication? app, IEmulator? emulator)
    {
        if (game is null || app is not null || emulator is null)
            return;

        var directory = Path.GetDirectoryName(typeof(UnifiedEmulatorSetupPlugin).Assembly.Location);
        if (string.IsNullOrEmpty(directory))
            return;

        OldPluginNames.Migrate(directory);
        // An emulator whose originals were put back stays as the player left it until it is turned back on.
        var launched = string.IsNullOrWhiteSpace(emulator.ApplicationPath) || Path.IsPathRooted(emulator.ApplicationPath)
            ? emulator.ApplicationPath : Path.GetFullPath(Path.Combine(directory, "..", "..", emulator.ApplicationPath));
        try
        {
            if (LaunchPreparation.Paused(directory, launched))
            {
                DiagnosticLog.Write($"Launch: \"{game.Title}\" with {launched}: paused in the settings window, nothing set up.");
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write($"Launch: could not read the paused emulators: {ex.Message}");
        }
        PrepareEmulator(directory, game, emulator);
        try
        {
            // LaunchBox stores paths under its own folder relative to that folder (the plugin's grandparent).
            var executable = string.IsNullOrWhiteSpace(emulator.ApplicationPath) || Path.IsPathRooted(emulator.ApplicationPath)
                ? emulator.ApplicationPath
                : Path.GetFullPath(Path.Combine(directory, "..", "..", emulator.ApplicationPath));
            var launchTime = DateTime.UtcNow;
            var canObserve = Path.IsPathFullyQualified(executable) && File.Exists(executable);
            // A game given its own command line since LaunchBox started (another core, say) still needs --appendconfig.
            if (Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase))
                RetroArchSetup.Ensure(directory, game);
            Action<int>? observeCoin = canObserve ? slot => StartInputSession(executable, slot, launchTime, false) : null;
            Action? observeSupermodel = canObserve ? () => StartInputSession(executable, 0, launchTime, true) : null;
            Func<SdlGamepad?>? readSdl = canObserve ? () => WindowsSdl2.ReadGamepad(executable) : null;
            Func<SdlGamepad?>? readSdlLogged = readSdl is null ? null : () =>
            {
                var pad = readSdl();
                DiagnosticLog.Write($"Launch: SDL pad {(pad is SdlGamepad p ? $"index={p.Index}, nintendo={p.NintendoLabels}" : "none")}.");
                return pad;
            };
            Func<int?>? findLightgun = canObserve ? () => FindLightgunPort(directory, executable, game, emulator) : null;
            // Model 2 and Supermodel light-gun games: the gyro aims unless that emulator's switch is off (RetroArch's
            // own switch is read with its settings, in LaunchPreparation).
            var gyroAim = canObserve && (EmulatorOptions.GyroAimKey(executable) is not { } gyroKey || PluginSettings.Load(directory).Get(gyroKey));
            Action<int>? observeGyro = canObserve ? _ => StartGyroAim(directory, executable, launchTime, game) : null;
            var prepared = LaunchPreparation.TryPrepare(directory, emulator.Id, executable,
                WindowsXInput.ReadGamepads, WindowsXInput.ReadSlots, () => game.ApplicationPath,
                observeCoin, observeSupermodel, readSdlLogged, findLightgun, observeGyro,
                ReadControls(directory, executable, game), CommandLine(game, emulator),
                canObserve ? (slot, keys) => StartModel2Pad(executable, slot, keys, launchTime) : null,
                sdl =>
                {
                    var lines = PadHelper.Ask(directory, "--sdl-pads " + PadHelper.Quote(sdl));
                    DiagnosticLog.Write($"Launch: SDL3 pads {(lines is null ? "unknown" : lines.Count == 0 ? "none" : string.Join(" | ", lines))}.");
                    return lines;
                },
                gyroAim ? keys => StartGyroAim(directory, executable, launchTime, game,
                    "--keys " + Model2GunPad.Format(keys)) : null,
                canObserve ? keys => StartGyroAim(directory, executable, launchTime, game,
                    "--keys " + Model2GunPad.Format(keys) + " --gyro off") : null,
                canObserve ? (keys, options) => StartGyroAim(directory, executable, launchTime, game,
                    ("--keys " + Model2GunPad.Format(keys) + " --gyro off " + options).TrimEnd()) : null,
                gyroAim ? (keys, options) => StartGyroAim(directory, executable, launchTime, game,
                    ("--keys " + Model2GunPad.Format(keys) + " " + options).TrimEnd()) : null);
            DiagnosticLog.Write($"Launch: {Process.GetCurrentProcess().ProcessName} \"{game.Title}\" with {executable}, prepared={prepared}, plugin {PluginVersion.Current}.");
            if (canObserve && Path.GetFileName(executable).Equals("eden.exe", StringComparison.OrdinalIgnoreCase))
                DiagnosticLog.Write($"Launch: this Eden reads pads with {(EdenInput.UsesSdl3(executable) ? "SDL3" : "SDL2")}.");
            if (canObserve)
                RecordKnownIssues(directory, Path.GetFullPath(executable), game);
            if (canObserve && Path.GetFileName(executable).ToLowerInvariant() is "ryujinx.exe" or "cemu.exe" or "eden.exe")
                StartEscapeExit(executable, launchTime, directory);
            // The same everywhere: Back + Start held 1.5 s (or Esc) closes these too; their own pad exit chords are gone.
            if (canObserve && Path.GetFileName(executable).ToLowerInvariant() is "retroarch.exe" or "dolphin.exe"
                    or "pcsx2-qt.exe" or "supermodel.exe"
                && PluginSettings.Load(directory).Get("Enabled"))
                StartEscapeExit(executable, launchTime, directory, TestHoldOn(directory, executable, game)
                    || IsStvTestMenu(directory, executable, game, emulator), IsDosGame(executable, game, emulator),
                    IsDosGame(executable, game, emulator) && PluginSettings.Load(directory).Get("RetroArchDosTap"));
            if (canObserve && Path.GetFileName(executable).ToLowerInvariant() is "emulator.exe" or "emulator_multicpu.exe"
                && Path.GetDirectoryName(Path.GetFullPath(executable)) is { } model2 && Model2Input.IsEmulatorFolder(model2))
            {
                // Switch-mode pads: the pad helper's keys send Esc (and Test, see StartGyroAim).
                StartEscapeExit(executable, launchTime, null, TestHoldOn(directory, executable, game));
                if (PluginSettings.Load(directory) is var display && display.Get("Model2Fullscreen")
                    && GameOptions.Read(directory, executable, game.ApplicationPath) is var gameOptions
                    && !Model2Wide(display, gameOptions, game)
                    && Model2FullScreen() is null)
                    StartModel2Window(executable, launchTime);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            DiagnosticLog.Write($"Launch: could not prepare the emulator input configuration: {ex.Message}");
        }
    }

    /// <summary>The game's own command line when it has one, else the platform's, else the emulator's.</summary>
    internal static string? CommandLine(IGame game, IEmulator emulator) =>
        !string.IsNullOrWhiteSpace(game.CommandLine) ? game.CommandLine : emulator.GetAllEmulatorPlatforms()?
            .FirstOrDefault(platform => string.Equals(platform.Platform, game.Platform, StringComparison.OrdinalIgnoreCase))?
            .CommandLine is { Length: > 0 } platformLine ? platformLine : emulator.CommandLine;

    /// <summary>
    /// The button changes for this game: its system's from the Buttons tab, with the game's own on top (only for the
    /// emulators that copy RetroArch's controls). Null when there is nothing for this emulator.
    /// </summary>
    private static ControlSetup? ReadControls(string directory, string executable, IGame game)
    {
        var system = SystemControls.SystemFor(game.Platform, executable);
        var systemRemap = SystemControls.Read(Path.Combine(directory, SystemControls.FileName), system);
        if (systemRemap.Count > 0)
            DiagnosticLog.Write($"Launch: {system} button changes {string.Join(", ", systemRemap.Select(entry => entry.Key + "→" + entry.Value))}.");
        if (GameControls.EmulatorFor(executable) is null)
            return systemRemap.Count == 0 ? null : ControlSetup.Default with { Remap = systemRemap };
        var controls = GameControls.For(directory, executable, game.ApplicationPath);
        if (controls.Remap.Count > 0)
            DiagnosticLog.Write($"Launch: game control changes {string.Join(", ", controls.Remap.Select(entry => entry.Key + "→" + entry.Value))}.");
        return controls with { Remap = SystemControls.Merge(systemRemap, controls.Remap) };
    }

    /// <summary>
    /// Sets up the emulator itself so the game runs with no manual configuration: where its ROMs are (see
    /// <see cref="EmulatorRoms"/>) and the desktop resolution (see <see cref="DisplayResolution"/>). Independent of
    /// the controller part's switch.
    /// </summary>
    private static void PrepareEmulator(string directory, IGame game, IEmulator emulator)
    {
        if (string.IsNullOrWhiteSpace(emulator.ApplicationPath))
            return;
        try
        {
            var settings = PluginSettings.Load(directory);
            var root = Path.GetFullPath(Path.Combine(directory, "..", ".."));
            var executable = Path.IsPathRooted(emulator.ApplicationPath) ? emulator.ApplicationPath
                : Path.GetFullPath(Path.Combine(root, emulator.ApplicationPath));
            if (settings.Get("FindRoms") && !string.IsNullOrWhiteSpace(game.ApplicationPath))
            {
                var rom = Path.GetFullPath(Path.IsPathRooted(game.ApplicationPath) ? game.ApplicationPath
                    : Path.Combine(root, game.ApplicationPath));
                if (EmulatorRoms.Prepare(executable, rom) is { } changed)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": ROM folder {Path.GetDirectoryName(rom)} added to {changed}.");
            }
            // The game's own choices in the Emulators tab, else the emulator's defaults.
            var own = GameOptions.Read(directory, executable, game.ApplicationPath);
            if (own.Count > 0)
                DiagnosticLog.Write($"Setup: \"{game.Title}\": game options {string.Join(", ", own.Select(entry => entry.Key + "=" + entry.Value))}.");
            // RetroArch: the video driver, the shader of this game's core and FBNeo's patched-romsets option.
            if (Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(executable) is { } retroArch)
                foreach (var changed in RetroArchVideo.Prepare(retroArch, Lightgun.CorePath(CommandLine(game, emulator), retroArch),
                    settings.Text(RetroArchVideo.DriverKey), settings.Map(RetroArchVideo.ShadersKey), settings.Get("RetroArchFbneoStrict"),
                    RetroArchVideo.ShaderFor(settings.Map(RetroArchVideo.GameShadersKey), game.ApplicationPath,
                        settings.Map(RetroArchVideo.PlatformShadersKey), game.Platform)))
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": RetroArch video and core settings in {changed}.");
            // RetroArch: the left stick also works the d-pad in games that only read the d-pad.
            if (Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(executable) is { } stickFolder)
                foreach (var changed in RetroArchVideo.StickAsDpad(stickFolder, Lightgun.CorePath(CommandLine(game, emulator), stickFolder),
                    string.IsNullOrWhiteSpace(game.ApplicationPath) ? null : Path.GetFullPath(Path.IsPathRooted(game.ApplicationPath)
                        ? game.ApplicationPath : Path.Combine(root, game.ApplicationPath)), settings.Get("RetroArchStickDpad")))
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": left stick as d-pad {(settings.Get("RetroArchStickDpad") ? "on" : "off")} in {changed}.");
            // FBNeo: the arcade-stick buttons, for every game or this one.
            if (Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(executable) is { } padsFolder)
            {
                var pads = string.IsNullOrWhiteSpace(game.ApplicationPath) ? null
                    : settings.Map(RetroArchVideo.GamePadsKey).GetValueOrDefault(RetroArchVideo.GameShaderKey(game.ApplicationPath));
                if (RetroArchVideo.FbneoPads(padsFolder, Lightgun.CorePath(CommandLine(game, emulator), padsFolder),
                    string.IsNullOrWhiteSpace(game.ApplicationPath) ? null : Path.GetFullPath(Path.IsPathRooted(game.ApplicationPath)
                        ? game.ApplicationPath : Path.Combine(root, game.ApplicationPath)), settings.Get("RetroArchFbneoModern"), pads) is { } changed)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": FBNeo buttons {pads ?? (settings.Get("RetroArchFbneoModern") ? "modern" : "RetroArch's own")} in {changed}.");
            }
            // RetroArch's 3D cores: the platform's resolution (native under a CRT shader, else the screen's size), and
            // the platform's integer scaling when it has a choice.
            if (Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(executable) is { } resolutionFolder)
            {
                var platformName = game.Platform ?? "";
                var core = Lightgun.CorePath(CommandLine(game, emulator), resolutionFolder);
                var coreShaders = settings.Map(RetroArchVideo.ShadersKey);
                var shader = RetroArchVideo.ShaderFor(settings.Map(RetroArchVideo.GameShadersKey), game.ApplicationPath,
                        settings.Map(RetroArchVideo.PlatformShadersKey), platformName)
                    ?? (core is null ? null : coreShaders.GetValueOrDefault(RetroArchVideo.CoreId(core)))
                    ?? coreShaders.GetValueOrDefault(RetroArchVideo.AllCores);
                var mode = settings.Map(RetroArchResolution.ModesKey).GetValueOrDefault(platformName);
                // A preset that cannot be found is no shader (the core's preset goes back to what it was).
                var driver = RetroArchVideo.Driver(resolutionFolder, settings.Text(RetroArchVideo.DriverKey));
                var hasShader = shader is { Length: > 0 } && shader != RetroArchVideo.None
                    && RetroArchVideo.FindPreset(resolutionFolder, shader, driver) is not null;
                if (shader is { Length: > 0 } && shader != RetroArchVideo.None && !hasShader)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": shader {shader} not found in RetroArch's shader folder; none used.");
                if (RetroArchResolution.Pgxp(resolutionFolder, core, settings.Get("RetroArchPgxp")) is { } pgxp)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": PGXP {(settings.Get("RetroArchPgxp") ? "on" : "off")} in {pgxp}.");
                if (RetroArchResolution.StvService(resolutionFolder, core, settings.Get("RetroArchStvService")) is { } stv)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": ST-V Test and Service buttons {(settings.Get("RetroArchStvService") ? "on" : "off")} in {stv}.");
                if (RetroArchResolution.DosConf(resolutionFolder, core, settings.Get("RetroArchDosConf")) is { } dos)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": DOSBox Pure reads the zip's dosbox.conf {(settings.Get("RetroArchDosConf") ? "on" : "off")} in {dos}.");
                foreach (var changed in RetroArchResolution.DosExit(resolutionFolder, core, settings.Get("RetroArchDosExit")))
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": closing RetroArch when the DOS game ends {(settings.Get("RetroArchDosExit") ? "on" : "off")} in {changed}.");
                if (!string.IsNullOrWhiteSpace(game.ApplicationPath)
                    && RetroArchResolution.DosConfExit(resolutionFolder, core, Path.GetFullPath(Path.IsPathRooted(game.ApplicationPath)
                        ? game.ApplicationPath : Path.Combine(root, game.ApplicationPath)), settings.Get("RetroArchDosExit") && settings.Get("RetroArchDosConf")) is { } dosSaves)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": the zip's dosbox.conf with exit at its end {(settings.Get("RetroArchDosExit") ? "added to" : "taken out of")} {dosSaves}.");
                foreach (var changed in RetroArchResolution.VSync(resolutionFolder, core, settings.Get("RetroArchVSync")))
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": VSync {(settings.Get("RetroArchVSync") ? "on" : "off")} in {changed}.");
                if (WindowsDisplay.ReadPrimary() is var (screenWidth, screenLines))
                    foreach (var changed in RetroArchResolution.Prepare(resolutionFolder, core, Path.GetFileNameWithoutExtension(game.ApplicationPath ?? ""),
                        platformName.Contains("Model 2", StringComparison.OrdinalIgnoreCase), mode, hasShader, screenWidth, screenLines))
                        DiagnosticLog.Write($"Setup: \"{game.Title}\": 3D resolution {(RetroArchResolution.UseScreen(mode, hasShader) ? "of the screen" : "native")} in {changed}.");
                if (settings.Map(RetroArchResolution.IntegerKey).GetValueOrDefault(platformName) is { } integer
                    && RetroArchResolution.IntegerScale(resolutionFolder, integer == "true") is { } scaled)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": integer scaling {(integer == "true" ? "on" : "off")} in {scaled}.");
            }
            // Dolphin and PCSX2: their own switches, whatever the resolution switch says.
            var choices = EmulatorOptions.Display(settings, own, GameControls.EmulatorFor(executable) ?? "");
            var screenHeight = WindowsDisplay.ReadPrimary() is var (_, lines) ? lines : 0;
            // Cemu draws a game larger only through its graphic packs: without any, the official set is fetched once.
            if (choices.Sharp && Path.GetFileName(executable).Equals("cemu.exe", StringComparison.OrdinalIgnoreCase)
                && Path.GetDirectoryName(executable) is { } cemuFolder && CemuInput.DataDirectory(cemuFolder) is var cemuData
                && File.Exists(Path.Combine(cemuData, "settings.xml")) && !CemuGraphicPacks.HasPacks(cemuData))
            {
                try
                {
                    using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                    // On a pool thread: waiting on the UI thread would deadlock LaunchBox's dispatcher.
                    var problem = Task.Run(() => CemuGraphicPacks.DownloadAsync(cemuData, http)).GetAwaiter().GetResult();
                    DiagnosticLog.Write(problem is null ? $"Setup: Cemu graphic packs downloaded to {cemuData}."
                        : $"Setup: Cemu graphic packs not downloaded: {problem}.");
                }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException
                    or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException)
                {
                    DiagnosticLog.Write($"Setup: Cemu graphic packs not downloaded: {ex.Message}");
                }
            }
            foreach (var changed in DisplayResolution.PrepareConsole(executable, screenHeight, CommandLine(game, emulator), choices,
                string.IsNullOrWhiteSpace(game.ApplicationPath) ? null : Path.GetFullPath(Path.IsPathRooted(game.ApplicationPath) ? game.ApplicationPath : Path.Combine(root, game.ApplicationPath))))
                DiagnosticLog.Write($"Setup: \"{game.Title}\": {choices} in {changed}.");
            foreach (var changed in DisplayResolution.Model2Sync(executable, settings.Get("Model2VSync")))
                DiagnosticLog.Write($"Setup: \"{game.Title}\": VSync {(settings.Get("Model2VSync") ? "on" : "off")} in {changed}.");
            foreach (var changed in DisplayResolution.SupermodelVibration(executable, settings.Get("SupermodelVibration")))
                DiagnosticLog.Write($"Setup: \"{game.Title}\": vibration {(settings.Get("SupermodelVibration") ? "on" : "off")} in {changed}.");
            if (EmulatorOptions.ResolutionKey(executable) is not { } resolutionKey || !settings.Get(resolutionKey))
                return;
            if (WindowsDisplay.ReadPrimary() is not var (width, height))
            {
                DiagnosticLog.Write("Setup: could not read the primary screen's display mode.");
                return;
            }
            // The platform's own command line when it has one (RetroArch names its core there).
            var commandLine = CommandLine(game, emulator);
            // Model 2: widescreen (the game's LUA script) in its own full screen at the desktop's size;
            // in 4:3, its full screen in a 4:3 display mode when the monitor has one, else its window.
            var wide = Model2Wide(settings, own, game);
            var stretch = wide;
            var model2Folder = Path.GetDirectoryName(executable) ?? "";
            if (Path.GetFileName(executable).ToLowerInvariant() is "emulator.exe" or "emulator_multicpu.exe"
                && DisplayResolution.IsModel2Folder(model2Folder))
            {
                // Gun games' scripts turn widescreen on by themselves, but the gun still aims in 4:3: always off there.
                var rom = Path.GetFileNameWithoutExtension(game.ApplicationPath ?? "");
                if ((wide || Model2Input.IsShooter(rom)) && DisplayResolution.Model2Widescreen(model2Folder, rom, wide) is { } script)
                    DiagnosticLog.Write($"Setup: \"{game.Title}\": widescreen {(wide ? "on" : "off")} in {script}.");
                if (!stretch && Model2FullScreen() is (int fourWidth, int fourHeight))
                    (width, height, stretch) = (fourWidth, fourHeight, true);
            }
            // Supermodel's widescreen hack: never for gun games, which aim in 4:3.
            var supermodelWide = EmulatorOptions.Value(settings, own, "SupermodelWidescreen")
                && EmulatorOptions.Fixed(GameControls.Supermodel, Path.GetFileNameWithoutExtension(game.ApplicationPath ?? ""), "SupermodelWidescreen") is null;
            foreach (var changed in DisplayResolution.Prepare(executable, width, height, supermodelWide, commandLine,
                stretch))
                DiagnosticLog.Write($"Setup: \"{game.Title}\": full screen {width}x{height} in {changed}.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            DiagnosticLog.Write($"Setup: \"{game.Title}\": could not prepare the emulator: {ex.Message}");
        }
    }

    public void OnAfterGameLaunched(IGame game, IAdditionalApplication? app, IEmulator? emulator) { }

    public void OnGameExited() { }

    /// <summary>
    /// Notes a known problem with this game's emulator settings in the log and in the settings window's status tab.
    /// </summary>
    private static void RecordKnownIssues(string pluginDirectory, string executable, IGame game)
    {
        var issues = KnownIssues.Check(executable, game.ApplicationPath);
        if (issues.Count == 0)
            return;
        var texts = Texts.ForPluginDirectory(pluginDirectory);
        var text = string.Join(" ", issues.Select(issue => texts.Format(issue.Key, issue.Values.Cast<object>().ToArray())));
        DiagnosticLog.Write($"Notice: \"{game.Title}\": {text}");
        KnownIssues.Remember(pluginDirectory, game.Title, text, DateTime.Now, GameControls.EmulatorFor(executable));
    }

    private static int? FindLightgunPort(string pluginDirectory, string executable, IGame game, IEmulator emulator)
    {
        var root = Path.GetFullPath(Path.Combine(pluginDirectory, "..", ".."));
        var retroArch = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        var core = Lightgun.CorePath(CommandLine(game, emulator), retroArch);
        var content = string.IsNullOrWhiteSpace(game.ApplicationPath) ? null
            : Path.GetFullPath(Path.IsPathRooted(game.ApplicationPath) ? game.ApplicationPath : Path.Combine(root, game.ApplicationPath));
        var port = core is null || content is null ? null : Lightgun.FindPort(retroArch, core, content);
        DiagnosticLog.Write($"Light gun: core={core ?? "none"}, port={(port?.ToString() ?? "none")}.");
        return port;
    }

    private void StartGyroAim(string pluginDirectory, string executable, DateTime launchTime, IGame game,
        string extraArguments = "")
    {
        var session = Interlocked.Increment(ref gyroSession);
        var path = Path.GetFullPath(executable);
        var key = $"{game.Platform}/{game.Title}";
        // The helper presses the game's keys for the pad (Switch-mode pads, gun games): it presses Test too.
        if (extraArguments.Contains("--keys") && TestHoldOn(pluginDirectory, executable, game))
            extraArguments += " --test on";
        new Thread(() => GyroAimSession.Run(pluginDirectory, path, launchTime, key,
            () => Volatile.Read(ref gyroSession) == session, extraArguments))
        { IsBackground = true, Name = "Unified Emulator Setup gyro aim" }.Start();
    }

    private int escapeSession;
    private int model2WindowSession;

    /// <summary>
    /// Whether Start held 2 s opens this game's test menu: its arcade emulator's switch (Dolphin: Triforce games only).
    /// </summary>
    private static bool TestHoldOn(string directory, string executable, IGame game) =>
        EmulatorOptions.TestHoldKey(executable) is { } key && PluginSettings.Load(directory).Get(key)
        && (!Path.GetFileName(executable).Equals("dolphin.exe", StringComparison.OrdinalIgnoreCase)
            || (game.Platform ?? "").Contains("Triforce", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether Start held 2 s opens this RetroArch game's test menu: ST-V games in Kronos (see <see cref="StvTestMenu"/>).</summary>
    private static bool IsStvTestMenu(string directory, string executable, IGame game, IEmulator emulator) =>
        Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase)
        && Path.GetDirectoryName(executable) is { } retroArch
        && StvTestMenu.IsStv(Lightgun.CorePath(CommandLine(game, emulator), retroArch), game.ApplicationPath)
        && PluginSettings.Load(directory).Get(StvTestMenu.Option);

    /// <summary>Whether this is an MS-DOS game in RetroArch, where Esc is the game's own key (see <see cref="EscapeExit"/>).</summary>
    private static bool IsDosGame(string executable, IGame game, IEmulator emulator) =>
        Path.GetFileName(executable).Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase)
        && Path.GetDirectoryName(executable) is { } retroArch && EscapeExit.IsDos(Lightgun.CorePath(CommandLine(game, emulator), retroArch));

    private void StartEscapeExit(string executable, DateTime launchTime, string? pluginDirectory, bool testHold = false, bool holdEscape = false,
        bool tapClicks = false)
    {
        var session = Interlocked.Increment(ref escapeSession);
        var path = Path.GetFullPath(executable);
        new Thread(() => EmulatorInputSession.RunEscapeExit(path, launchTime, () => Volatile.Read(ref escapeSession) == session,
            pluginDirectory, testHold, holdEscape, tapClicks))
        { IsBackground = true, Name = "Unified Emulator Setup Esc exit" }.Start();
    }

    /// <summary>The game's Model 2 widescreen choice; never for gun games, whose gun aims in 4:3.</summary>
    private static bool Model2Wide(PluginSettings settings, IReadOnlyDictionary<string, bool> own, IGame game) =>
        EmulatorOptions.Value(settings, own, "Model2Widescreen")
        && EmulatorOptions.Fixed(GameControls.Model2, Path.GetFileNameWithoutExtension(game.ApplicationPath ?? ""), "Model2Widescreen") is null;

    /// <summary>
    /// The 4:3 display mode the Model 2 Emulator's own full screen uses for a 4:3 picture (see
    /// <see cref="DisplayResolution.Model2FourThree"/>); on a 4:3 desktop the desktop itself. Null: the 4:3 window.
    /// </summary>
    private static (int Width, int Height)? Model2FullScreen()
    {
        if (WindowsDisplay.ReadPrimary() is not var (width, height))
            return null;
        return width * 3 == height * 4 ? (width, height) : DisplayResolution.Model2FourThree(WindowsDisplay.ReadModes(), width, height);
    }

    private int model2PadSession;

    private void StartModel2Pad(string executable, int slot, IReadOnlyDictionary<string, byte> keys, DateTime launchTime)
    {
        var session = Interlocked.Increment(ref model2PadSession);
        var path = Path.GetFullPath(executable);
        new Thread(() => EmulatorInputSession.RunModel2Pad(path, slot, keys, launchTime, () => Volatile.Read(ref model2PadSession) == session))
        { IsBackground = true, Name = "Unified Emulator Setup Model 2 pad" }.Start();
    }

    private void StartModel2Window(string executable, DateTime launchTime)
    {
        var session = Interlocked.Increment(ref model2WindowSession);
        var path = Path.GetFullPath(executable);
        var thread = new Thread(() => Model2Window.RunBorderless(path, launchTime, () => Volatile.Read(ref model2WindowSession) == session))
        { IsBackground = true, Name = "Unified Emulator Setup Model 2 window" };
        thread.SetApartmentState(ApartmentState.STA); // the taskbar's COM object
        thread.Start();
    }

    private void StartInputSession(string executable, int slot, DateTime launchTime, bool supermodel)
    {
        var session = Interlocked.Increment(ref inputSession);
        _ = Task.Run(() => EmulatorInputSession.RunAsync(Path.GetFullPath(executable), slot, launchTime, supermodel,
            () => Volatile.Read(ref inputSession) == session));
    }

}
