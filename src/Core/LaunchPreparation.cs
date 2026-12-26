using System.Text;
using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

public static class LaunchPreparation
{
    public const string OverlayName = "unified-emulator-setup.input.cfg";
    internal const string OffOverlay = "# Unified Emulator Setup is off for this RetroArch: its own configuration applies.\n";
    private static readonly IReadOnlyDictionary<string, string> UnassignedDolphinDevice =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Device"] = "UnifiedEmulatorSetup/0/Unassigned"
        };

    public static bool TryPrepare(string directory, string? emulatorId, string? executablePath,
        Func<IReadOnlyList<XInputGamepad>?>? readGamepads = null, Func<IReadOnlyList<int>?>? readSlots = null,
        Func<string?>? readGamePath = null, Action<int>? observeRetroArchCoin = null,
        Action? observeSupermodelHotkeys = null, Func<SdlGamepad?>? readSdlGamepad = null,
        Func<int?>? findLightgunPort = null, Action<int>? observeGyroAim = null,
        ControlSetup? controls = null, string? commandLine = null,
        Action<int, IReadOnlyDictionary<string, byte>>? observeModel2Pad = null,
        Func<string, IReadOnlyList<string>?>? readSdlPads = null,
        Action<IReadOnlyDictionary<string, byte>>? observeModel2Gyro = null,
        Action<IReadOnlyDictionary<string, byte>>? observeModel2SdlPad = null,
        Action<IReadOnlyDictionary<string, byte>, string>? observeSupermodelSdlPad = null,
        Action<IReadOnlyDictionary<string, byte>, string>? observeSupermodelGyro = null)
    {
        if (string.IsNullOrWhiteSpace(emulatorId))
            return false;

        var executable = Path.GetFileName(executablePath);
        var isRetroArch = string.Equals(executable, "retroarch.exe", StringComparison.OrdinalIgnoreCase);
        var isPcsx2 = string.Equals(executable, "pcsx2-qt.exe", StringComparison.OrdinalIgnoreCase);
        var isDolphin = string.Equals(executable, "dolphin.exe", StringComparison.OrdinalIgnoreCase);
        var arcadeFolder = executable?.ToLowerInvariant() switch
        {
            "supermodel.exe" => "supermodel-data",
            "emulator.exe" or "emulator_multicpu.exe" => "model2-data",
            _ => null
        };
        // Model 2 anywhere: recognised by its EMULATOR.INI, no settings file needed (one with Enabled false turns it off).
        if (arcadeFolder == "model2-data" && Path.IsPathFullyQualified(executablePath!)
            && Path.GetDirectoryName(Path.GetFullPath(executablePath!)) is { } model2Directory
            && IsLocalDirectory(model2Directory) && Model2Input.IsEmulatorFolder(model2Directory))
        {
            if (Model2Disabled())
                return false;
            var model2Game = Path.GetFileNameWithoutExtension(readGamePath?.Invoke())?.ToLowerInvariant();
            // Light-gun games: a gyro pad (if any; the helper waits for one) aims with the mouse and presses the keys.
            if (observeModel2Gyro is not null && !string.IsNullOrEmpty(model2Game) && Model2Input.IsShooter(model2Game)
                && Model2PadKeys.For(model2Game, controls) is { } gunKeys)
            {
                Model2Crosshair.Apply(model2Directory, model2Game);
                observeModel2Gyro(gunKeys);
            }
            var pad = readSlots?.Invoke()?.Where(slot => slot is >= 0 and < 4).Select(slot => (int?)slot).Min();
            if (pad is int first)
                return PrepareModel2(model2Directory, readGamePath?.Invoke(), first, controls, observeModel2Pad);
            ReleaseModel2(model2Directory, readGamePath?.Invoke(), controls);
            // No XInput pad: the other games are played through SDL3 (a Switch-mode pad, if any) on the keyboard
            // file's keys; steering and pedals become digital.
            if (observeModel2SdlPad is not null && !string.IsNullOrEmpty(model2Game) && !Model2Input.IsShooter(model2Game)
                && Model2PadKeys.For(model2Game, controls, analog: true) is { } sdlKeys)
                observeModel2SdlPad(sdlKeys);
            return false;
        }

        // Supermodel (Model 3) anywhere: recognised by Config\Supermodel.ini beside it.
        if (arcadeFolder == "supermodel-data" && Path.IsPathFullyQualified(executablePath!)
            && Path.GetDirectoryName(Path.GetFullPath(executablePath!)) is { } supermodelDirectory
            && IsLocalDirectory(supermodelDirectory) && Path.Combine(supermodelDirectory, "Config") is var supermodelConfig
            && IsLocalDirectory(supermodelConfig)
            && (File.Exists(Path.Combine(supermodelConfig, "Supermodel.ini")) || File.Exists(Path.Combine(supermodelConfig, "Supermodel.base.ini"))))
        {
            var options = ReadOptional("unified-emulator-setup.supermodel.json");
            if (options is { Enabled: false } or { GenericXInput: false })
                return false;
            var hasPad = readSlots?.Invoke()?.Any(slot => slot is >= 0 and < 4) == true;
            var useHotkeys = (options?.RetroBatHotkeys ?? true) && observeSupermodelHotkeys is not null;
            var prepared = PrepareSupermodel(supermodelDirectory, hasPad, useHotkeys, controls);
            if (prepared && useHotkeys)
                observeSupermodelHotkeys!();
            // As for Model 2: light-gun games aim with a gyro pad (the helper waits for one), and with no XInput pad the
            // other games are played through SDL3 (a Switch-mode pad, if any) on the keyboard keys.
            var supermodelGame = Path.GetFileNameWithoutExtension(readGamePath?.Invoke())?.ToLowerInvariant();
            var gamesXml = Path.Combine(supermodelConfig, "Games.xml");
            if (!string.IsNullOrEmpty(supermodelGame) && File.Exists(gamesXml) && File.ReadAllText(gamesXml) is var games
                && SupermodelProfile.PadKeys(games, supermodelGame, controls) is { Count: > 0 } supermodelKeys)
            {
                if (SupermodelProfile.AimsWithGyro(supermodelGame) && observeSupermodelGyro is not null)
                    observeSupermodelGyro(supermodelKeys, SupermodelProfile.GyroOptions(supermodelGame, games));
                else if (SupermodelProfile.AimsWithGyro(supermodelGame))
                    observeModel2Gyro?.Invoke(supermodelKeys);
                else if (!hasPad && observeSupermodelSdlPad is not null)
                    // Analog steering through the cursor and rumble from the force-feedback commands (see HelperOptions).
                    observeSupermodelSdlPad(supermodelKeys, SupermodelProfile.HelperOptions(games, supermodelGame, controls,
                        File.ReadAllText(Path.Combine(supermodelConfig, "Supermodel.ini"))));
                else if (!hasPad)
                    observeModel2SdlPad?.Invoke(supermodelKeys);
            }
            return prepared;
        }

        if (arcadeFolder is not null)
        {
            var model2 = arcadeFolder == "model2-data";
            var arcadeSettings = ReadMatchingSettings(model2 ? "unified-emulator-setup.model2.json" : "unified-emulator-setup.supermodel.json");
            var arcadeDirectory = Path.GetFullPath(Path.Combine(directory, arcadeFolder));
            if (arcadeSettings?.GenericXInput != true || !Path.IsPathFullyQualified(executablePath!)
                || !string.Equals(Path.GetFullPath(executablePath!), Path.Combine(arcadeDirectory, executable!),
                    StringComparison.OrdinalIgnoreCase) || !IsLocalDirectory(arcadeDirectory))
                return false;

            var hasFirstSlot = readSlots?.Invoke()?.Contains(0) == true;
            if (model2)
                return hasFirstSlot && PrepareModel2(arcadeDirectory, readGamePath?.Invoke(), 0, controls, observeModel2Pad);

            var useHotkeys = arcadeSettings.RetroBatHotkeys && observeSupermodelHotkeys is not null;
            var prepared = PrepareSupermodel(arcadeDirectory, hasFirstSlot, useHotkeys, controls,
                pad: readSlots?.Invoke()?.Any(slot => slot is >= 0 and < 4) == true);
            if (prepared && useHotkeys)
                observeSupermodelHotkeys!();
            return prepared;
        }

        // Ryujinx anywhere: recognised by its name; its pad is named by SDL3 (see RyujinxInput).
        if (string.Equals(executable, "ryujinx.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!Path.IsPathFullyQualified(executablePath!)
                || Path.GetDirectoryName(Path.GetFullPath(executablePath!)) is not { } ryujinxDirectory || !IsLocalDirectory(ryujinxDirectory)
                || ReadOptional("unified-emulator-setup.ryujinx.json") is { Enabled: false } or { GenericXInput: false })
                return false;
            var ryujinxSlot = readSlots?.Invoke()?.Where(slot => slot is >= 0 and < 4).Select(slot => (int?)slot).Min();
            var ryujinxSdl = Path.Combine(ryujinxDirectory, "SDL3.dll");
            var pads = File.Exists(ryujinxSdl) ? RyujinxInput.ReadPads(readSdlPads?.Invoke(ryujinxSdl) ?? []) : [];
            return PrepareRyujinx(ryujinxDirectory, RyujinxInput.Choose(pads, ryujinxSlot), controls);
        }

        // Cemu anywhere, like Ryujinx: an XInput pad by its slot, else a pad SDL3 names (see CemuInput).
        if (string.Equals(executable, "cemu.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!Path.IsPathFullyQualified(executablePath!)
                || Path.GetDirectoryName(Path.GetFullPath(executablePath!)) is not { } cemuDirectory || !IsLocalDirectory(cemuDirectory)
                || ReadOptional("unified-emulator-setup.cemu.json") is { Enabled: false } or { GenericXInput: false })
                return false;
            var cemuSlot = readSlots?.Invoke()?.Where(slot => slot is >= 0 and < 4).Select(slot => (int?)slot).Min();
            var cemuSdl = Path.Combine(directory, "SDL3.dll");
            var sdlPad = cemuSlot is null && readSdlPads is not null && File.Exists(cemuSdl)
                ? CemuInput.SdlPad(readSdlPads(cemuSdl) ?? []) : null;
            return PrepareCemu(cemuDirectory, cemuSlot, sdlPad, controls);
        }

        // Eden anywhere, like Ryujinx: the pad on the XInput slot, else the first pad SDL3 lists (see EdenInput).
        if (string.Equals(executable, "eden.exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!Path.IsPathFullyQualified(executablePath!)
                || Path.GetDirectoryName(Path.GetFullPath(executablePath!)) is not { } edenDirectory || !IsLocalDirectory(edenDirectory)
                || ReadOptional("unified-emulator-setup.eden.json") is { Enabled: false } or { GenericXInput: false })
                return false;
            var edenSlot = readSlots?.Invoke()?.Where(slot => slot is >= 0 and < 4).Select(slot => (int?)slot).Min();
            var edenSdl = Path.Combine(directory, "SDL3.dll");
            var edenPad = readSdlPads is not null && File.Exists(edenSdl) ? EdenInput.Choose(readSdlPads(edenSdl) ?? [], edenSlot, EdenInput.UsesSdl3(executablePath!)) : null;
            return PrepareEden(edenDirectory, edenPad, controls);
        }

        if (!isRetroArch && !isPcsx2 && !isDolphin)
            return false;

        var wiiSettings = isDolphin ? ReadMatchingSettings("unified-emulator-setup.dolphin-wii.json") : null;
        var isWii = wiiSettings is not null;
        var settings = wiiSettings ?? ReadMatchingSettings(isDolphin ? "unified-emulator-setup.dolphin.json"
            : isPcsx2 ? "unified-emulator-setup.pcsx2.json" : "unified-emulator-setup.json");
        if (settings is null && isRetroArch)
        {
            EmptyOverlay(directory);
            return false;
        }
        if (settings is null)
        {
            // PCSX2 and Dolphin anywhere: no settings file for this emulator, recognised by the executable's name.
            if (isRetroArch || !Path.IsPathFullyQualified(executablePath!)
                || Path.GetDirectoryName(Path.GetFullPath(executablePath!)) is not { } consoleDirectory || !IsLocalDirectory(consoleDirectory)
                || ReadOptional(isPcsx2 ? "unified-emulator-setup.pcsx2.json" : "unified-emulator-setup.dolphin.json")
                    is { Enabled: false } or { GenericXInput: false })
                return false;
            var first = readSlots?.Invoke()?.Where(slot => slot is >= 0 and < 4).Select(slot => (int?)slot).Min();
            // Dolphin without an XInput pad: a Switch-mode pad through Dolphin's SDL3 (named by PadHelper's SDL3).
            var sdlLibrary = Path.Combine(directory, "SDL3.dll");
            var sdlDevice = isDolphin && first is null && readSdlPads is not null && File.Exists(sdlLibrary)
                ? DolphinInput.SdlDevice(readSdlPads(sdlLibrary) ?? []) : null;
            return (isPcsx2 ? PreparePcsx2(consoleDirectory, first ?? 0, controls)
                : PrepareDolphin(consoleDirectory, commandLine, first ?? 0, controls, sdlDevice: sdlDevice,
                    stickMovesDpad: isDolphin && DolphinInput.StickMovesDpad(DolphinInput.DolphinGameId(readGamePath?.Invoke(), consoleDirectory))))
                && (first.HasValue || sdlDevice is not null);
        }
        var generic = settings.GenericXInput;
        var autoDetect = isDolphin && settings.AutoDetectXInput;
        if (!generic)
        {
            if (settings.DeviceGuid is null || settings.DeviceName is null)
                throw new InvalidDataException("DeviceGuid and DeviceName are required when enabled.");
            if (!autoDetect && settings.JoypadIndex is null)
                throw new InvalidDataException("JoypadIndex is required when automatic XInput is disabled.");
            if ((isPcsx2 || isDolphin) && settings.InputEncoding != "SdlGamepad")
                throw new InvalidDataException("The selected emulator requires InputEncoding to be SdlGamepad.");
            if (isDolphin && settings.Backend != "XInput")
                throw new InvalidDataException("Dolphin requires the XInput backend for this mapping.");
        }

        var input = Path.Combine(directory, "es_input.cfg");
        var output = isWii
            ? Path.Combine(directory, "dolphin-wii-user", "Config", "WiimoteNew.ini")
            : isDolphin ? Path.Combine(directory, "dolphin-user", "Config", "GCPadNew.ini")
            : isPcsx2
                ? Path.Combine(directory, "pcsx2-data", "PCSX2", "inputprofiles", Pcsx2Profile.FileName)
                : Path.Combine(directory, OverlayName);
        var previousFile = File.Exists(output) ? File.ReadAllText(output) : null;
        var previous = previousFile ?? "";
        var selected = generic ? readSlots?.Invoke()?.Where(slot => slot is >= 0 and < 4).Select(slot => (int?)slot).Min()
            : autoDetect ? XInputGamepad.FindUniqueSlot(settings.DeviceGuid!, readGamepads?.Invoke()) : settings.JoypadIndex;
        var trySdl = isRetroArch && generic && settings.RetroArchSdlFallback && selected is null;
        var sdl = trySdl ? readSdlGamepad?.Invoke() : null;
        if (sdl is not { Index: >= 0 and < 16 })
            sdl = null;
        var gunPort = sdl is not null && settings.RetroArchGyroAim ? findLightgunPort?.Invoke() : null;
        var releaseCoin = isRetroArch && generic && settings.RetroBatHotkeys
            && settings.RetroArchCoinOnSelectRelease && observeRetroArchCoin is not null;
        var contents = generic ? RenderGeneric(selected) : RenderCustom(selected);
        // The system's button changes from the Buttons tab (RetroArch gets no per-game ones from the plugin).
        if (isRetroArch)
            contents = RetroArchOverlay.ApplyRemap(contents, controls?.Remap);
        // ST-V games in Kronos: the test menu's keys, and the player's own back in the next game (see StvTestMenu).
        if (isRetroArch && Path.IsPathFullyQualified(executablePath!) && Path.GetDirectoryName(executablePath) is { } retroArch
            && Path.Combine(retroArch, "retroarch.cfg") is var retroArchConfig && File.Exists(retroArchConfig))
        {
            var saved = File.ReadAllText(retroArchConfig, Encoding.Latin1);
            var switches = PluginSettings.Load(directory);
            contents = StvTestMenu.Apply(contents, previous, saved,
                StvTestMenu.IsStv(Lightgun.CorePath(commandLine, retroArch), readGamePath?.Invoke())
                && switches.Get(StvTestMenu.Option));
            // RetroArch's own menu: a Nintendo pad's A is OK.
            contents = MenuLetters.Apply(contents, previous, saved,
                sdl is { NintendoLabels: true } && switches.Get(MenuLetters.Option), controls?.Remap);
        }

        var hotkeyConfig = isDolphin && generic ? ReadDolphinHotkeys(Path.GetDirectoryName(output)!, selected, settings.RetroBatHotkeys) : null;
        var changed = previous != contents;
        if (changed)
            Publish(output, Encoding.UTF8.GetBytes(contents));

        if (hotkeyConfig is { } hotkeys)
        {
            try
            {
                Publish(hotkeys.Path, Encoding.UTF8.GetBytes(hotkeys.Contents));
            }
            catch
            {
                if (changed)
                {
                    if (previousFile is null)
                        File.Delete(output);
                    else
                        Publish(output, Encoding.UTF8.GetBytes(previousFile));
                }
                throw;
            }
        }
        if (releaseCoin && selected is int coinSlot)
            observeRetroArchCoin!(coinSlot);
        if (gunPort is int aimPort)
            observeGyroAim?.Invoke(aimPort);
        return selected.HasValue || sdl.HasValue;

        string RenderGeneric(int? slot)
        {
            if (isRetroArch)
            {
                if (sdl is SdlGamepad pad)
                    return RetroArchOverlay.RenderSdl(pad, settings.RetroBatHotkeys, directExit: true)
                        + Lightgun.RenderResets(gunPort)
                        + (gunPort is int port ? Lightgun.RenderBindings(port, pad.Index) : Lightgun.RenderMenuMouse());
                return RetroArchOverlay.RenderGeneric(slot, settings.RetroBatHotkeys, directExit: true,
                    releaseCoin, settings.RetroArchSdlFallback)
                    + (slot is null ? "" : Lightgun.RenderResets(null) + Lightgun.RenderMenuMouse());
            }
            if (isPcsx2)
            {
                var baseline = Path.ChangeExtension(output, ".base.ini");
                var hasBaseline = File.Exists(baseline);
                var profile = Pcsx2Profile.MergeGeneric(hasBaseline ? File.ReadAllText(baseline) : previous, slot);
                return hasBaseline && settings.RetroBatHotkeys && slot is int profileSlot
                    ? EmulatorHotkeys.AddPcsx2(profile, profileSlot) : profile;
            }

            return slot is int index ? DolphinProfile.Merge(previous, DolphinProfile.RenderGeneric(index, isWii), isWii)
                : DolphinProfile.Merge(previous, UnassignedDolphinDevice, isWii, createSection: false);
        }

        string RenderCustom(int? slot)
        {
            var guid = settings.DeviceGuid!;
            var name = settings.DeviceName!;
            if (slot is not int index)
                return DolphinProfile.Merge(previous, UnassignedDolphinDevice, isWii, createSection: false);
            if (isDolphin)
                return DolphinProfile.Merge(previous, DolphinProfile.Render(input, guid, name, index, isWii), isWii);
            if (isPcsx2)
                return Pcsx2Profile.Merge(previous, input, guid, name, index);
            return RetroArchOverlay.Render(input, guid, name, index);
        }

        bool Model2Disabled() => ReadOptional("unified-emulator-setup.model2.json") is { Enabled: false } or { GenericXInput: false };

        // A settings file for an emulator the plugin recognises by itself: only its switches matter, not EmulatorId.
        Settings? ReadOptional(string filename)
        {
            var path = Path.Combine(directory, filename);
            if (!File.Exists(path))
                return null;
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<Settings>(stream);
        }

        Settings? ReadMatchingSettings(string filename)
        {
            var path = Path.Combine(directory, filename);
            if (!File.Exists(path))
                return null;

            using var stream = File.OpenRead(path);
            var candidate = JsonSerializer.Deserialize<Settings>(stream)
                ?? throw new InvalidDataException($"Expected a {filename} settings object.");
            if (!candidate.Enabled)
                return null;
            if (string.Equals(candidate.EmulatorId, emulatorId, StringComparison.OrdinalIgnoreCase))
                return candidate;
            // RetroArch anywhere: a settings file that names no emulator (a new install) is for any RetroArch,
            // with the generic pad.
            return isRetroArch && string.IsNullOrEmpty(candidate.EmulatorId) && filename == PluginSettings.FileName
                ? candidate with { GenericXInput = true } : null;
        }
    }

    private static (string Path, string Contents)? ReadDolphinHotkeys(string config, int? slot, bool enabled)
    {
        var baseline = Path.Combine(config, "Hotkeys.base.ini");
        if (!File.Exists(baseline) || !IsLocalDirectory(config) || !IsLocalDirectory(Path.GetDirectoryName(config)!))
            return null;

        var source = File.ReadAllText(baseline);
        var contents = enabled && slot is int index ? EmulatorHotkeys.AddDolphin(source, index) : source;
        var output = Path.Combine(config, "Hotkeys.ini");
        return !File.Exists(output) || File.ReadAllText(output) != contents ? (output, contents) : null;
    }

    /// <summary>PCSX2.ini (see <see cref="Pcsx2Input"/>); nothing until PCSX2 has made its settings file.</summary>
    internal static bool PreparePcsx2(string directory, int slot, ControlSetup? controls, string? documents = null)
    {
        var inis = Path.Combine(Pcsx2Input.DataDirectory(directory, documents), "inis");
        var ini = Path.Combine(inis, "PCSX2.ini");
        if (!File.Exists(ini) || !IsLocalDirectory(inis))
            return false;
        Update(ini, text => Pcsx2Input.Render(text, slot, controls));
        return true;
    }

    /// <summary>
    /// Dolphin's GameCube pad, Wii Remote and hotkeys (see <see cref="DolphinInput"/>); nothing until Dolphin has made
    /// its user folder. Without Hotkeys.ini the file is made from Dolphin's own defaults plus the pad chords.
    /// </summary>
    internal static bool PrepareDolphin(string directory, string? commandLine, int slot, ControlSetup? controls,
        string? documents = null, string? appData = null, string? sdlDevice = null, bool stickMovesDpad = false)
    {
        var user = DolphinInput.UserDirectory(directory, commandLine, documents, appData);
        if (!IsLocalDirectory(user))
            return false;
        var config = Path.Combine(user, "Config");
        Directory.CreateDirectory(config);
        if (!IsLocalDirectory(config))
            return false;
        Update(Path.Combine(config, "GCPadNew.ini"), text => DolphinProfile.Merge(text, DolphinInput.Render(slot, false, controls, sdlDevice, stickMovesDpad)));
        Update(Path.Combine(config, "WiimoteNew.ini"), text => DolphinProfile.Merge(text, DolphinInput.Render(slot, true, controls, sdlDevice), wii: true));
        // Without Hotkeys.ini Dolphin uses its defaults, so a new file starts from those.
        Update(Path.Combine(config, "Hotkeys.ini"),
            text => DolphinInput.Hotkeys(text.Length == 0 ? DolphinInput.DefaultHotkeys() : text, slot, sdlDevice));
        return true;
    }

    /// <summary>
    /// Ryujinx's Config.json and the plugin's keyboard profile (see <see cref="RyujinxInput"/>); nothing until Ryujinx
    /// has made its settings file. True when a pad was set.
    /// </summary>
    internal static bool PrepareRyujinx(string directory, (string Id, string Name)? pad, ControlSetup? controls, string? appData = null)
    {
        var data = RyujinxInput.DataDirectory(directory, appData);
        var config = Path.Combine(data, "Config.json");
        if (!File.Exists(config) || !IsLocalDirectory(data))
            return false;
        var profiles = Path.Combine(data, "profiles", "keyboard");
        Directory.CreateDirectory(profiles);
        if (IsLocalDirectory(profiles))
            Update(Path.Combine(profiles, RyujinxInput.ProfileName + ".json"), _ => RyujinxInput.KeyboardProfile(controls));
        Update(config, text => RyujinxInput.Render(text, pad, controls));
        return pad is not null;
    }

    /// <summary>
    /// Cemu's first GamePad profile (see <see cref="CemuInput"/>), on the keyboard without a pad; nothing until Cemu
    /// has made its settings folder. True when a pad was set.
    /// </summary>
    internal static bool PrepareCemu(string directory, int? slot, (string Uuid, string Name)? sdl, ControlSetup? controls, string? appData = null)
    {
        var data = CemuInput.DataDirectory(directory, appData);
        if (!File.Exists(Path.Combine(data, "settings.xml")) || !IsLocalDirectory(data))
            return false;
        var profiles = Path.Combine(data, "controllerProfiles");
        Directory.CreateDirectory(profiles);
        if (!IsLocalDirectory(profiles))
            return false;
        Update(Path.Combine(profiles, "controller0.xml"), text => CemuInput.Render(text, slot, sdl, controls));
        return slot is not null || sdl is not null;
    }

    /// <summary>
    /// Player 1 in Eden's qt-config.ini (see <see cref="EdenInput"/>), on the keyboard without a pad; nothing until Eden
    /// has made its settings file. True when a pad was set.
    /// </summary>
    internal static bool PrepareEden(string directory, EdenInput.Pad? pad, ControlSetup? controls, string? appData = null)
    {
        var data = EdenInput.DataDirectory(directory, appData);
        var config = Path.Combine(data, "config", "qt-config.ini");
        if (!File.Exists(config) || !IsLocalDirectory(data))
            return false;
        Update(config, text => EdenInput.Render(text, pad, controls));
        return pad is not null;
    }

    /// <summary>Writes the changed file when it differs; a file the player had is kept once as .original.</summary>
    private static void Update(string path, Func<string, string> change)
    {
        var exists = File.Exists(path);
        var text = exists ? File.ReadAllText(path) : "";
        var changed = change(text);
        if (changed == text)
            return;
        var original = path + ".original";
        if (exists && !File.Exists(original))
            File.Copy(path, original);
        Publish(path, Encoding.UTF8.GetBytes(changed));
    }

    private static bool PrepareSupermodel(string directory, bool hasFirstSlot, bool hotkeys, ControlSetup? controls, bool? pad = null)
    {
        var config = Path.Combine(directory, "Config");
        var output = Path.Combine(config, "Supermodel.ini");
        var baseline = Path.Combine(config, "Supermodel.base.ini");
        if (!IsLocalDirectory(config))
            return false;
        if (!File.Exists(baseline))
        {
            // Without a separate baseline the merge runs on Supermodel.ini itself: it only replaces the bindings of
            // inputs it knows, so running it again changes nothing. The file as it was before the first change is kept once.
            if (!File.Exists(output))
                return false;
            baseline = output;
        }

        // RetroArch's pad buttons and keys, with or without a pad; the coin hotkey only with one.
        var source = File.ReadAllText(baseline);
        var contents = SupermodelProfile.Render(source, hotkeys && hasFirstSlot, controls, pad: pad ?? hasFirstSlot);
        if (!File.Exists(output) || File.ReadAllText(output) != contents)
        {
            var original = output + ".original";
            if (baseline == output && !File.Exists(original))
                File.Copy(output, original);
            Publish(output, Encoding.UTF8.GetBytes(contents));
        }
        return hasFirstSlot;
    }

    /// <summary>
    /// With no pad connected, a known game gets the plugin's keyboard (see <see cref="Model2Input.RenderKeyboard"/>).
    /// The player's own file is kept once as .original.
    /// </summary>
    private static void ReleaseModel2(string directory, string? gamePath, ControlSetup? controls)
    {
        var game = Path.GetFileNameWithoutExtension(gamePath)?.ToLowerInvariant();
        if (string.IsNullOrEmpty(game) || !game.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
            || !Model2Input.IsKnown(game))
            return;
        var cfg = Path.Combine(directory, "CFG");
        if (!Directory.Exists(cfg))
            Directory.CreateDirectory(cfg);
        if (!IsLocalDirectory(cfg))
            return;
        var target = Path.Combine(cfg, game + ".input");
        var keyboard = Model2Input.RenderKeyboard(game, controls);
        var current = File.Exists(target) ? File.ReadAllBytes(target) : null;
        var original = target + ".original";
        if (current is not null && !File.Exists(original) && !IsPluginModel2File(game, current, controls))
            File.Copy(target, original);
        if (keyboard is not null && (current is null || !current.AsSpan().SequenceEqual(keyboard)))
            Publish(target, keyboard);
    }

    /// <summary>A file this plugin writes for the game, with these controls or the defaults: pad (any slot) or keyboard.</summary>
    private static bool IsPluginModel2File(string game, byte[] file, ControlSetup? controls) =>
        new[] { controls, null }.Any(setup =>
            Enumerable.Range(0, 4).Any(pad => Model2Input.Render(game, pad, setup) is { } written && file.AsSpan().SequenceEqual(written))
            || Model2Input.RenderKeyboard(game, setup) is { } keyboard && file.AsSpan().SequenceEqual(keyboard));

    private static bool PrepareModel2(string directory, string? gamePath, int pad, ControlSetup? controls,
        Action<int, IReadOnlyDictionary<string, byte>>? observePad = null)
    {
        var game = Path.GetFileNameWithoutExtension(gamePath)?.ToLowerInvariant();
        if (string.IsNullOrEmpty(game) || !game.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            return false;

        // Games with only buttons stay on the keyboard file; the plugin presses its keys for the pad (see Model2PadKeys).
        if (observePad is not null && Model2PadKeys.For(game, controls) is { } keys)
        {
            ReleaseModel2(directory, game, controls);
            observePad(pad, keys);
            return true;
        }

        // Known games: written every launch, so the pad and the analog controls are always right.
        if (Model2Input.Render(game, pad, controls) is { } driving)
        {
            var cfg = Path.Combine(directory, "CFG");
            Directory.CreateDirectory(cfg);
            if (!IsLocalDirectory(cfg))
                return false;
            var target = Path.Combine(cfg, game + ".input");
            if (File.Exists(target) && File.ReadAllBytes(target) is var existing && !existing.AsSpan().SequenceEqual(driving)
                && !IsPluginModel2File(game, existing, controls))
            {
                // The first file the plugin replaces is kept once, beside it.
                var original = target + ".original";
                if (!File.Exists(original))
                    File.Copy(target, original);
            }
            if (!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(driving))
                Publish(target, driving);

            var ini = Path.Combine(directory, "EMULATOR.INI");
            var text = File.ReadAllText(ini, Encoding.Latin1);
            var enabled = Model2Input.EnableXInput(text);
            if (enabled != text)
                Publish(ini, Encoding.Latin1.GetBytes(enabled));
            return true;
        }

        // Templates name the first XInput pad.
        if (pad != 0)
            return false;
        var filename = game + ".input";
        var template = Path.Combine(directory, "templates", "xinput", filename);
        if (!File.Exists(template))
            return false;

        var config = Path.Combine(directory, "CFG");
        Directory.CreateDirectory(config);
        if (!IsLocalDirectory(config))
            return false;

        var output = Path.Combine(config, filename);
        var contents = File.ReadAllBytes(template);
        if (contents.Length == 0)
            return false;
        try
        {
            if (!File.Exists(output))
                Publish(output, contents, overwrite: false);
        }
        catch (IOException) when (File.Exists(output)) { }

        return File.ReadAllBytes(output).AsSpan().SequenceEqual(contents);
    }

    private static bool IsLocalDirectory(string path) =>
        Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;

    // Off: RetroArch still reads the overlay through --appendconfig, so it must not keep the last game's pad.
    private static void EmptyOverlay(string directory)
    {
        var overlay = Path.Combine(directory, OverlayName);
        if (File.Exists(overlay) && File.ReadAllText(overlay) != OffOverlay)
            Publish(overlay, Encoding.UTF8.GetBytes(OffOverlay));
    }

    /// <summary>
    /// True when this emulator is paused (see <see cref="EmulatorRestore"/>): the plugin leaves it and its game alone,
    /// and RetroArch's overlay is emptied so the last game's pad does not stay.
    /// </summary>
    public static bool Paused(string directory, string? executablePath)
    {
        var kind = EmulatorRestore.KindOf(executablePath);
        if (!EmulatorRestore.IsPaused(directory, kind))
            return false;
        if (kind == GameControls.RetroArch)
            EmptyOverlay(directory);
        return true;
    }

    private static void Publish(string output, byte[] contents, bool overwrite = true)
    {
        var outputDirectory = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(outputDirectory);
        var temporary = Path.Combine(outputDirectory, $".unified-emulator-setup-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(contents);
            File.Move(temporary, output, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private sealed record Settings(bool Enabled, string? EmulatorId, string? DeviceGuid, string? DeviceName,
        int? JoypadIndex, string? InputEncoding, string? Backend, bool AutoDetectXInput, bool GenericXInput,
        bool RetroBatHotkeys, bool RetroArchDirectExit, bool RetroArchCoinOnSelectRelease, bool RetroArchSdlFallback, bool RetroArchGyroAim = true);
}
