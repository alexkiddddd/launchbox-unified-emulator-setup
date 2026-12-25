using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UnifiedEmulatorSetup.Core;

// UnifiedEmulatorSetup.PadHelper runs the plugin's SDL work outside LaunchBox/Big Box. It lives next to the plugin.
//   --pid <emulator> --game <key>
//     Aims light guns with the pad's gyro by moving the system cursor while the emulator shows a running game.
//     R3 recentres the cursor; holding R3 with D-pad up/down changes the speed, remembered per game.
//     Exits with the emulator.
//     --keys b=2C,start=1C,... (Model 2 and Supermodel light-gun games, Star Wars Trilogy): ZR is the left mouse button (trigger), R the
//     right one (reload), and every other button holds the DirectInput key the game's keyboard file gives its RetroPad input.
//     --gyro off (with --keys): any SDL3 pad, no gyro, no mouse; every button presses its key (Model 2 and Supermodel
//     games with a pad that is not XInput, such as a Switch-mode pad).
//     --steer l_x (Supermodel, with --gyro off): that stick steers through the cursor, which Supermodel reads as the mouse
//     (analog steering), instead of pressing its keys. --rumble 1|rally: rumble from the game's force-feedback commands
//     (Supermodel's RawDrive output, see DriveOutputs and DriveRumble). --steer-range 0.625: the stick reaches only that
//     share of the wheel's travel (from the game's InputJoy1XSaturation). --steer-y r_x: that stick moves the cursor's y
//     the same way (Ski Champ's tilt, its swing being --steer; Magical Truck's lever). --reel on (Sega Bass Fishing): keeps the cursor
//     half way down the picture's lower half, where the reel's mouse binding reads it as still (0x80).
//   --navigate <Big Box pid> --sdl <emulator exe whose SDL2.dll to use> --root <LaunchBox folder>
//     Turns the pad into Big Box's keyboard keys while Big Box owns the foreground. Exits with Big Box.
//   --install-update <plugin folder>
//     Installs the update waiting there once LaunchBox and Big Box are closed (see UpdateInstaller).
//   --exit-pad <emulator pid>
//     Back + Start on any pad SDL3 reads (Switch-mode pads included) closes the emulator while it owns the foreground
//     (Cemu, Ryujinx: they have no exit button of their own). Exits with the emulator.
//   --tap-clicks <emulator pid>
//     Lengthens touchpad taps while the emulator is in front (MS-DOS games in RetroArch, see TapClicks). Exits with it.

const int RightStick = 8, DpadUp = 11, DpadDown = 12, DpadLeft = 13, DpadRight = 14;
var directory = AppContext.BaseDirectory;
var log = Path.Combine(directory, "unified-emulator-setup.log");
if (args is ["--install-update", var updated])
{
    // Started from a copy outside the plugin's folder; the log stays the plugin's.
    log = Path.Combine(updated, "unified-emulator-setup.log");
    try
    {
        return UnifiedEmulatorSetup.PadHelper.UpdateInstaller.Run(updated, Write);
    }
    catch (Exception ex)
    {
        Write($"Update: failed with {ex.GetType().Name}: {ex.Message}");
        return 1;
    }
}
if (args is ["--notice", var notice])
{
    // Shows the on-screen notice once, to check how it looks.
    using var preview = new Osd();
    preview.Show(notice, Win32.Foreground(), 2500);
    Thread.Sleep(3000);
    Console.WriteLine(Osd.LastPlacement);
    return 0;
}
if (args is ["--probe"])
{
    // For the settings window: one line per controller, "name<TAB>xinput|other<TAB>gamepad|joystick<TAB>gyro|nogyro".
    using var probe = GyroPad.Load(Path.Combine(directory, "SDL3.dll"), classicDrivers: true);
    if (probe is null)
    {
        Console.WriteLine("error\tSDL3.dll is missing or could not start");
        return 1;
    }
    foreach (var (name, xinput, gamepad, gyro) in probe.Describe())
        Console.WriteLine($"{name.Replace('\t', ' ')}\t{(xinput ? "xinput" : "other")}\t{(gamepad ? "gamepad" : "joystick")}\t{(gyro ? "gyro" : "nogyro")}");
    return 0;
}
if (args is ["--press", var secondsText] && int.TryParse(secondsText, out var seconds))
{
    // For the settings window's Buttons tab: "kind xbox|nintendo|playstation|none" for the first gamepad SDL3 sees,
    // then (with seconds > 0) "button <id>" for the next button pressed on it within that time, by position (Xbox
    // names: a is the bottom face button on any pad), or "button none".
    using var reader = GyroPad.Load(Path.Combine(directory, "SDL3.dll"));
    if (reader is null || !reader.TryOpen(out _, requireGyro: false))
    {
        Console.WriteLine("kind none");
        return reader is null ? 1 : 0;
    }
    Console.WriteLine("kind " + reader.Kind());
    if (seconds <= 0)
        return 0;
    var deadline = DateTime.UtcNow.AddSeconds(seconds);
    var released = false;
    string? pressed = null;
    while (pressed is null && DateTime.UtcNow < deadline)
    {
        Thread.Sleep(15);
        if (!reader.TryRead(out var state))
            continue;
        pressed = PressedButton(state);
        // A button still held from before the question does not count.
        if (!released)
        {
            released = pressed is null;
            pressed = null;
        }
    }
    Console.WriteLine("button " + (pressed ?? "none"));
    return 0;

    static string? PressedButton(GyroState state)
    {
        string[] names = ["a", "b", "x", "y", "view", "", "menu", "ls", "rs", "lb", "rb", "dpad", "dpad", "dpad", "dpad"];
        for (var index = 0; index < names.Length; index++)
            if (names[index].Length > 0 && (state.Buttons & (1 << index)) != 0)
                return names[index];
        return state.LeftTrigger ? "lt" : state.RightTrigger ? "rt" : null;
    }
}
if (args is ["--tap-clicks", var tapped] && int.TryParse(tapped, out var tappedId))
{
    try
    {
        return TapClicks.Run(tappedId, Write);
    }
    catch (ArgumentException)
    {
        return 0; // the emulator has already closed
    }
}
if (args is ["--sdl-pads", var emulatorSdl])
{
    // For emulators that name pads by their SDL3 GUID (Ryujinx): their own SDL3.dll with their joystick hints, one
    // line per gamepad in SDL's order, "guid bytes as hex<TAB>XInput player index or -1<TAB>name<TAB>SDL mapping".
    using var lister = GyroPad.Load(emulatorSdl, ryujinxHints: true);
    if (lister is null)
    {
        Console.WriteLine("error\tSDL3.dll is missing or could not start");
        return 1;
    }
    foreach (var (guid, player, name, mapping) in lister.Gamepads())
        Console.WriteLine($"{guid}\t{player}\t{name.Replace('\t', ' ')}\t{mapping.Replace('\t', ' ')}");
    return 0;
}
var arguments = ReadArguments(args);
if (arguments.TryGetValue("navigate", out var frontendText) && int.TryParse(frontendText, out var frontendId)
    && arguments.TryGetValue("sdl", out var sdlEmulator) && arguments.TryGetValue("root", out var root))
{
    try
    {
        return Navigation.Run(frontendId, sdlEmulator, root, Write);
    }
    catch (Exception ex)
    {
        Write($"Big Box navigation: failed with {ex.GetType().Name}: {ex.Message}");
        return 1;
    }
}
if (arguments.TryGetValue("exit-pad", out var exitText) && int.TryParse(exitText, out var exitPid))
{
    try
    {
        return ExitPad.Run(exitPid, Path.Combine(directory, "SDL3.dll"), Write,
            string.Equals(arguments.GetValueOrDefault("test"), "on", StringComparison.OrdinalIgnoreCase));
    }
    catch (Exception ex)
    {
        Write($"Pad exit: failed with {ex.GetType().Name}: {ex.Message}");
        return 1;
    }
}
if (!arguments.TryGetValue("pid", out var pidText) || !int.TryParse(pidText, out var pid)
    || !arguments.TryGetValue("game", out var game) || string.IsNullOrWhiteSpace(game))
{
    Write("Gyro aim: usage --pid <emulator> --game <key>.");
    return 2;
}

try
{
    using var emulator = Process.GetProcessById(pid);
    // Never shut SDL down: closing the pad sends it reconfiguration reports while the frontend's SDL2 still
    // reads it, which has left Big Box waiting on its game shutdown screen. The OS closes the handles at exit.
    var pad = GyroPad.Load(Path.Combine(directory, "SDL3.dll"));
    if (pad is null)
    {
        Write("Gyro aim: SDL3.dll is missing or could not start.");
        return 1;
    }
    // Put the cursor back where the frontend left it: a cursor parked over Big Box's game list makes the list
    // fire mouse-over events while it scrolls under it, and Big Box locks up on its game details page.
    var home = Win32.CursorPosition();
    var speeds = Path.Combine(directory, "gyro-speeds.json");
    var aim = new GyroAim { Speed = GyroSpeeds.Read(speeds, game) };
    var gunKeys = Model2GunPad.Parse(arguments.GetValueOrDefault("keys"));
    var mouseButtons = arguments.ContainsKey("keys");
    var gyro = !string.Equals(arguments.GetValueOrDefault("gyro"), "off", StringComparison.OrdinalIgnoreCase);
    // --mouse-buttons off (Sega Bass Fishing): ZR and R press their keys; the gyro only moves the cursor.
    var mouseClicks = gyro && !string.Equals(arguments.GetValueOrDefault("mouse-buttons"), "off", StringComparison.OrdinalIgnoreCase);
    var heldKeys = new HashSet<byte>();
    var steer = arguments.GetValueOrDefault("steer") is "l_x" or "l_y" or "r_x" or "r_y" ? arguments["steer"] : null;
    var steerRange = float.TryParse(arguments.GetValueOrDefault("steer-range"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var range) && range is > 0 and <= 1 ? range : 1f;
    var outputs = DriveRumble.Parse(arguments.GetValueOrDefault("rumble")) is { } commands ? DriveOutputs.Start(pid, Write, commands) : null;
    (ushort Low, ushort High) lastMotors = (0, 0);
    long nextRumble = 0;
    var steerY = arguments.GetValueOrDefault("steer-y") is "l_x" or "l_y" or "r_x" or "r_y" ? arguments["steer-y"] : null;
    (float X, float Y)? lastSteer = null;
    var reel = string.Equals(arguments.GetValueOrDefault("reel"), "on", StringComparison.OrdinalIgnoreCase);
    long nextReel = 0;
    bool heldTrigger = false, heldReload = false;
    var exitHold = new ExitHold(releaseFirst: false);
    // --test on (Model 2, Supermodel): Start held alone 2 s presses Test (key 0) once.
    var testHold = string.Equals(arguments.GetValueOrDefault("test"), "on", StringComparison.OrdinalIgnoreCase) ? new TestHold(releaseFirst: false) : null;
    // Light guns with keys (Model 2): a pad without a gyro aims with its left stick instead (see StickAim).
    var stickAim = new StickAim { Speed = aim.Speed };
    var stickMode = false;
    // An XInput pad's buttons are pressed by the plugin itself (and its exit and test hold): then only aim and click.
    var xinputPad = false;
    // The gyro of a pad that reconnects during the game (see GyroWatch).
    var watch = new GyroWatch();
    var hadGyro = false;
    long? seenWithoutGyro = null;
    bool OpenPad(out string padName)
    {
        stickMode = false;
        watch.Reset();
        if (pad.TryOpen(out padName, gyro))
        {
            (hadGyro, seenWithoutGyro) = (gyro, null);
            return true;
        }
        if (!gyro || !mouseButtons || !pad.TryOpen(out padName, requireGyro: false))
        {
            seenWithoutGyro = null;
            return false;
        }
        var seen = Environment.TickCount64;
        if (!GyroWatch.StickMayAim(hadGyro, seenWithoutGyro ??= seen, seen))
        {
            if (seenWithoutGyro == seen)
                Write($"Gyro aim: {padName} is back without its gyro yet, waiting for it.");
            pad.Close();
            return false;
        }
        seenWithoutGyro = null;
        (stickMode, xinputPad) = (true, Win32.AnyXInputPad());
        return true;
    }
    var open = OpenPad(out var name);
    Write($"Gyro aim: watching pid {pid}, pad open={open} ({name}), speed={aim.Speed:F0}{(stickMode ? $", left stick aims (XInput pad={xinputPad})" : "")}{(reel ? ", reel parked" : "")}.");
    using var osd = new Osd();
    var texts = Texts.ForPluginDirectory(directory);
    long nextScan = 0, last = Environment.TickCount64;
    nint lastFront = 0;
    bool holding = false, adjusted = false, wasUp = false, wasDown = false, hinted = false;
    while (!emulator.HasExited)
    {
        var now = Environment.TickCount64;
        var dt = (now - last) / 1000f;
        last = now;
        if (!pad.TryRead(out var state))
        {
            holding = false;
            ReleaseButtons();
            if (now >= nextScan)
            {
                nextScan = now + 1000;
                if (OpenPad(out name))
                    Write($"Gyro aim: pad reopened ({name}){(stickMode ? ", left stick aims" : "")}.");
            }
            Thread.Sleep(20);
            continue;
        }

        if (gyro && !stickMode)
        {
            var restarts = watch.Restarts;
            if (watch.Update(state.Pitch, state.Yaw, now))
                Write($"Gyro aim: the gyro's readings stopped, switched on again={pad.RestartGyro()} ({watch.Restarts}/{GyroWatch.MaxRestarts}).");
            else if (restarts > 0 && watch.Restarts == 0)
                Write("Gyro aim: the gyro's readings are back.");
        }

        var active = Win32.ShowsRunningGame(pid);
        // Which window is in front, logged when it changes (full-screen emulators and the frontend trade focus).
        var front = Win32.Foreground();
        if (front != lastFront)
        {
            lastFront = front;
            Write($"Gyro aim: in front now {Win32.Describe(front)}, game active={active}.");
        }
        if (gyro && !stickMode && active && !hinted)
        {
            hinted = true;
            osd.Show(texts.Format("OsdHint", GyroAim.ToPercent(aim.Speed)),
                Win32.Foreground(), 4000);
        }
        stickAim.Speed = aim.Speed;
        var (dx, dy) = stickMode ? stickAim.Update(state.LeftX, state.LeftY, dt) : gyro ? aim.Update(state.Pitch, state.Yaw, dt) : (0, 0);
        if (active && (dx != 0 || dy != 0))
            Win32.MoveCursor(dx, dy);
        if (mouseButtons)
        {
            if (active)
            {
                // Aiming with the left stick: it presses no direction keys.
                var pressed = Model2GunPad.Pressed(state.Buttons, state.LeftTrigger, state.RightTrigger, gyro,
                    stickMode ? (short)0 : state.LeftX, stickMode ? (short)0 : state.LeftY, state.RightX, state.RightY);
                if (steer is not null || steerY is not null)
                {
                    // The steering stick moves the cursor instead of holding its keys (the d-pad steers fully).
                    var amount = 0f;
                    if (steer is not null)
                    {
                        pressed.ExceptWith([steer + "_minus", steer + "_plus"]);
                        amount = SteeringAmount(Stick(state, steer));
                        if (steer == "l_x" && state.Pressed(DpadLeft)) amount = -1;
                        if (steer == "l_x" && state.Pressed(DpadRight)) amount = 1;
                    }
                    var amountY = 0f;
                    if (steerY is not null)
                    {
                        pressed.ExceptWith([steerY + "_minus", steerY + "_plus"]);
                        amountY = SteeringAmount(Stick(state, steerY));
                    }
                    var place = (amount * steerRange, amountY);
                    if (place != lastSteer && Win32.Place(place.Item1, place.Item2) is not null)
                        lastSteer = place;
                }
                if (reel && now >= nextReel)
                {
                    // Placed again now and then, in case the mouse moved it.
                    nextReel = now + 200;
                    Win32.Place(0, 0.5f);
                }
                HoldButtons(pressed);
                // Select + Start held leaves the game as Esc does (the plugin closes the emulator on Esc).
                if (!(stickMode && xinputPad) && exitHold.Update(Model2GunPad.IsExit(pressed), now))
                {
                    Write("Gyro aim: Select + Start held, sending Esc.");
                    Win32.SendDirectInputKey(Model2GunPad.Escape, released: false);
                    Thread.Sleep(60);
                    Win32.SendDirectInputKey(Model2GunPad.Escape, released: true);
                }
                if (!(stickMode && xinputPad) && testHold?.Update(pressed.Contains("start"), pressed.Contains("select"), now) == true
                    && TestHold.TryTakeGate())
                {
                    Write("Gyro aim: Start, pressing Test.");
                    Win32.SendDirectInputKey(TestHold.TestKey, released: false);
                    Thread.Sleep(80);
                    Win32.SendDirectInputKey(TestHold.TestKey, released: true);
                }
                if (!(stickMode && xinputPad) && testHold?.Service(pressed.Contains("start"), pressed.Contains("a"), now) == true
                    && TestHold.TryTakeServiceGate())
                {
                    Write("Gyro aim: right button in the test menu, pressing Service.");
                    Win32.SendDirectInputKey(TestHold.ServiceKey, released: false);
                    Thread.Sleep(80);
                    Win32.SendDirectInputKey(TestHold.ServiceKey, released: true);
                }
            }
            else
            {
                ReleaseButtons();
                lastSteer = null;
                exitHold.Update(false, now);
                testHold?.Update(false, false, now);
            }
        }
        if (outputs is not null)
        {
            // Refreshed often with a short duration, so the rumble stops on its own if this process stops.
            var motors = active ? outputs.Motors : (Low: (ushort)0, High: (ushort)0);
            // Every 40 ms at most (the pulses fade step by step), and once more when it reaches zero.
            if (now >= nextRumble && (motors != lastMotors || motors != (0, 0)))
            {
                pad.Rumble(motors.Low, motors.High, 300);
                lastMotors = motors;
                nextRumble = now + 40;
            }
        }

        if (gyro && state.Pressed(RightStick))
        {
            if (!holding)
                (holding, adjusted) = (true, false);
            var up = state.Pressed(DpadUp);
            var down = state.Pressed(DpadDown);
            if (up && !wasUp || down && !wasDown)
            {
                if (up)
                    aim.Faster();
                else
                    aim.Slower();
                adjusted = true;
                GyroSpeeds.Write(speeds, game, aim.Speed);
                Write($"Gyro aim: speed {aim.Speed:F0} for {game}.");
                var limit = aim.Speed >= GyroAim.MaxSpeed ? texts["OsdMax"] : aim.Speed <= GyroAim.MinSpeed ? texts["OsdMin"] : "";
                osd.Show(texts.Format("OsdSpeed", GyroAim.ToPercent(aim.Speed)) + limit, Win32.Foreground());
            }
            (wasUp, wasDown) = (up, down);
        }
        else if (holding)
        {
            (holding, wasUp, wasDown) = (false, false, false);
            if (!adjusted && active)
            {
                Win32.CenterCursor();
                osd.Show(texts["OsdCentred"], Win32.Foreground(), 800);
            }
        }
        Thread.Sleep(4);
    }
    ReleaseButtons();
    if (outputs is not null)
    {
        // Some pads (Switch Pro) keep the last rumble until told otherwise; SDL's own timeout needs this process alive.
        pad.StopRumble();
        Write($"Gyro aim: force feedback {outputs.Summary()}.");
    }
    Win32.SetCursorPosition(home);
    Write($"Gyro aim: stopped, cursor returned to {home.X},{home.Y}.");
    return 0;

    void HoldButtons(HashSet<string> pressed)
    {
        var wanted = stickMode && xinputPad ? new HashSet<byte>() : Model2GunPad.Keys(gunKeys, pressed, gyro, mouseClicks);
        foreach (var key in heldKeys.Except(wanted).ToList())
            if (Win32.SendDirectInputKey(key, released: true))
                heldKeys.Remove(key);
        foreach (var key in wanted.Except(heldKeys).ToList())
            if (Win32.SendDirectInputKey(key, released: false))
                heldKeys.Add(key);
        var trigger = mouseClicks && pressed.Contains(Model2GunPad.Trigger);
        if (trigger != heldTrigger && Win32.SendMouseButton(right: false, released: !trigger))
            heldTrigger = trigger;
        var reload = mouseClicks && pressed.Contains(Model2GunPad.Reload);
        if (reload != heldReload && Win32.SendMouseButton(right: true, released: !reload))
            heldReload = reload;
    }

    void ReleaseButtons()
    {
        if (heldKeys.Count > 0 || heldTrigger || heldReload)
            HoldButtons([]);
    }
}
catch (Exception ex)
{
    Write($"Gyro aim: failed with {ex.GetType().Name}: {ex.Message}");
    return 1;
}

void Write(string message)
{
    var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}:pad helper] {message}{Environment.NewLine}";
    // The plugin appends to the same file from the frontend process; retry briefly when it holds the file.
    for (var attempt = 0; attempt < 5; attempt++)
    {
        try
        {
            File.AppendAllText(log, line);
            return;
        }
        catch (IOException)
        {
            Thread.Sleep(20);
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }
    }
}

// A stick's position from -1 to 1 with a small dead zone in the middle.
static short Stick(GyroState state, string id) =>
    id switch { "l_x" => state.LeftX, "l_y" => state.LeftY, "r_x" => state.RightX, _ => state.RightY };

static float SteeringAmount(short raw)
{
    const float DeadZone = 0.08f;
    var value = Math.Clamp(raw / 32767f, -1f, 1f);
    return Math.Abs(value) < DeadZone ? 0 : Math.Sign(value) * (Math.Abs(value) - DeadZone) / (1 - DeadZone);
}

static Dictionary<string, string> ReadArguments(string[] args)
{
    var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var index = 0; index + 1 < args.Length; index += 2)
        if (args[index].StartsWith("--", StringComparison.Ordinal))
            values[args[index][2..]] = args[index + 1];
    return values;
}

internal readonly record struct GyroState(int Buttons, float Pitch, float Yaw, bool LeftTrigger = false, bool RightTrigger = false,
    short LeftX = 0, short LeftY = 0, short RightX = 0, short RightY = 0)
{
    internal bool Pressed(int button) => (Buttons & (1 << button)) != 0;
}

/// <summary>SDL3 reader for the first pad that reports a gyro.</summary>
internal sealed class GyroPad : IDisposable
{
    private const uint GamepadSubsystem = 0x00002000;
    private const int Gyro = 2, ButtonCount = 16, LeftTriggerAxis = 4, RightTriggerAxis = 5, LeftXAxis = 0, LeftYAxis = 1, RightXAxis = 2, RightYAxis = 3;
    private readonly nint module;
    private readonly Quit quit;
    private readonly GetGamepads getGamepads;
    private readonly Free free;
    private readonly OpenGamepad openGamepad;
    private readonly CloseGamepad closeGamepad;
    private readonly GamepadName gamepadName;
    private readonly HasSensor hasSensor;
    private readonly EnableSensor enableSensor;
    private readonly Pump update, pump;
    private readonly Connected connected;
    private readonly SensorData sensorData;
    private readonly GamepadButton button;
    private readonly GamepadAxis axis;
    private readonly RumbleGamepad rumble;
    private readonly float[] rates = new float[3];
    private nint gamepad;
    private bool gyroOn;

    private GyroPad(nint module)
    {
        this.module = module;
        quit = Resolve<Quit>("SDL_Quit");
        getGamepads = Resolve<GetGamepads>("SDL_GetGamepads");
        free = Resolve<Free>("SDL_free");
        openGamepad = Resolve<OpenGamepad>("SDL_OpenGamepad");
        closeGamepad = Resolve<CloseGamepad>("SDL_CloseGamepad");
        gamepadName = Resolve<GamepadName>("SDL_GetGamepadName");
        hasSensor = Resolve<HasSensor>("SDL_GamepadHasSensor");
        enableSensor = Resolve<EnableSensor>("SDL_SetGamepadSensorEnabled");
        update = Resolve<Pump>("SDL_UpdateGamepads");
        pump = Resolve<Pump>("SDL_PumpEvents");
        connected = Resolve<Connected>("SDL_GamepadConnected");
        sensorData = Resolve<SensorData>("SDL_GetGamepadSensorData");
        button = Resolve<GamepadButton>("SDL_GetGamepadButton");
        axis = Resolve<GamepadAxis>("SDL_GetGamepadAxis");
        rumble = Resolve<RumbleGamepad>("SDL_RumbleGamepad");
    }

    /// <summary>The open pad's button names: nintendo (Switch layout), playstation or xbox (the rest).</summary>
    internal string Kind() => gamepad == 0 ? "none" : Resolve<GamepadType>("SDL_GetGamepadType")(gamepad) switch
    {
        >= 4 and <= 6 => "playstation",
        >= 7 and <= 11 => "nintendo",
        _ => "xbox"
    };

    /// <summary>Rumbles the open pad for the given time (0, 0 stops it).</summary>
    internal bool Rumble(ushort low, ushort high, uint milliseconds) => gamepad != 0 && rumble(gamepad, low, high, milliseconds);

    /// <summary>Stops the rumble and lets SDL send it (its pad drivers write on their update) before this process exits.</summary>
    internal void StopRumble()
    {
        if (!Rumble(0, 0, 0))
            return;
        for (var round = 0; round < 10; round++)
        {
            pump();
            update();
            Thread.Sleep(20);
        }
    }

    /// <param name="classicDrivers">
    /// Read pads only through XInput, DirectInput and HIDAPI, so XInput pads keep SDL's XInput marker (for the probe).
    /// </param>
    /// <param name="ryujinxHints">Ryujinx's own joystick hints, so SDL picks the same driver and GUID for each pad.</param>
    internal static GyroPad? Load(string library, bool classicDrivers = false, bool ryujinxHints = false)
    {
        if (!File.Exists(library) || !NativeLibrary.TryLoad(library, out var module))
            return null;
        try
        {
            var setHint = Marshal.GetDelegateForFunctionPointer<SetHint>(NativeLibrary.GetExport(module, "SDL_SetHint"));
            var init = Marshal.GetDelegateForFunctionPointer<Init>(NativeLibrary.GetExport(module, "SDL_Init"));
            var pad = new GyroPad(module);
            // The emulator owns the foreground, so SDL must keep reading while this process is in the background.
            setHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
            if (classicDrivers)
                foreach (var driver in new[] { "SDL_JOYSTICK_RAWINPUT", "SDL_JOYSTICK_WGI", "SDL_JOYSTICK_GAMEINPUT" })
                    setHint(driver, "0");
            if (ryujinxHints)
            {
                setHint("SDL_APP_NAME", "Ryujinx");
                setHint("SDL_JOYSTICK_ENHANCED_REPORTS", "1");
                setHint("SDL_JOYSTICK_HIDAPI_SWITCH_HOME_LED", "0");
                setHint("SDL_JOYSTICK_HIDAPI_JOY_CONS", "1");
                setHint("SDL_JOYSTICK_HIDAPI_COMBINE_JOY_CONS", "0");
            }
            if (init(GamepadSubsystem))
                return pad;
        }
        catch (EntryPointNotFoundException) { }
        NativeLibrary.Free(module);
        return null;
    }

    /// <param name="requireGyro">False: the first gamepad SDL3 sees, gyro or not (read with no gyro rates).</param>
    internal bool TryOpen(out string name, bool requireGyro = true)
    {
        name = "";
        Close();
        pump();
        update();
        var list = getGamepads(out var count);
        try
        {
            for (var index = 0; index < count; index++)
            {
                var candidate = openGamepad((uint)Marshal.ReadInt32(list, index * 4));
                if (candidate == 0)
                    continue;
                if (!requireGyro || hasSensor(candidate, Gyro) && enableSensor(candidate, Gyro, true))
                {
                    gamepad = candidate;
                    gyroOn = requireGyro;
                    name = Marshal.PtrToStringUTF8(gamepadName(candidate)) ?? "";
                    return true;
                }
                closeGamepad(candidate);
            }
        }
        finally
        {
            if (list != 0)
                free(list);
        }
        return false;
    }

    /// <summary>
    /// Describes every joystick SDL3 sees: its name, whether it is an XInput device, whether SDL knows it as a
    /// gamepad (standard layout) and whether it reports a gyro.
    /// </summary>
    internal List<(string Name, bool XInput, bool Gamepad, bool Gyro)> Describe()
    {
        const byte XInputMarker = (byte)'x';
        var joysticks = Resolve<GetGamepads>("SDL_GetJoysticks");
        var joystickName = Resolve<NameForId>("SDL_GetJoystickNameForID");
        var isGamepad = Resolve<IsGamepad>("SDL_IsGamepad");
        var guid = Resolve<GuidForId>("SDL_GetJoystickGUIDForID");
        var found = new List<(string, bool, bool, bool)>();
        pump();
        update();
        var list = joysticks(out var count);
        try
        {
            for (var index = 0; index < count; index++)
            {
                var id = (uint)Marshal.ReadInt32(list, index * 4);
                var name = Marshal.PtrToStringUTF8(joystickName(id)) ?? "?";
                var xinput = (byte)(guid(id).High >> 48) == XInputMarker;
                var gamepadKnown = isGamepad(id);
                var gyro = false;
                if (gamepadKnown && openGamepad(id) is var candidate and not 0)
                {
                    gyro = hasSensor(candidate, Gyro);
                    closeGamepad(candidate);
                }
                found.Add((name, xinput, gamepadKnown, gyro));
            }
        }
        finally
        {
            if (list != 0)
                free(list);
        }
        return found;
    }

    /// <summary>
    /// Every gamepad in SDL's order: its GUID bytes as hex, its XInput player index (-1 if none), name and SDL's
    /// gamepad mapping (which joystick button, hat or axis is each gamepad input; empty if SDL gives none).
    /// </summary>
    internal List<(string Guid, int Player, string Name, string Mapping)> Gamepads()
    {
        var joysticks = Resolve<GetGamepads>("SDL_GetJoysticks");
        var joystickName = Resolve<NameForId>("SDL_GetJoystickNameForID");
        var isGamepad = Resolve<IsGamepad>("SDL_IsGamepad");
        var guid = Resolve<GuidForId>("SDL_GetJoystickGUIDForID");
        var player = Resolve<PlayerForId>("SDL_GetJoystickPlayerIndexForID");
        var mappingFor = Resolve<NameForId>("SDL_GetGamepadMappingForID");
        var found = new List<(string, int, string, string)>();
        pump();
        update();
        var list = joysticks(out var count);
        try
        {
            for (var index = 0; index < count; index++)
            {
                var id = (uint)Marshal.ReadInt32(list, index * 4);
                if (!isGamepad(id))
                    continue;
                var value = guid(id);
                var bytes = new byte[16];
                BitConverter.TryWriteBytes(bytes.AsSpan(0, 8), value.Low);
                BitConverter.TryWriteBytes(bytes.AsSpan(8, 8), value.High);
                var text = mappingFor(id);
                var mapping = text == 0 ? "" : Marshal.PtrToStringUTF8(text) ?? "";
                if (text != 0)
                    free(text);
                found.Add((Convert.ToHexStringLower(bytes), player(id), Marshal.PtrToStringUTF8(joystickName(id)) ?? "?", mapping));
            }
        }
        finally
        {
            if (list != 0)
                free(list);
        }
        return found;
    }

    internal bool TryRead(out GyroState state)
    {
        state = default;
        if (gamepad == 0)
            return false;
        pump();
        update();
        if (!connected(gamepad))
        {
            Close();
            return false;
        }
        if (gyroOn && !sensorData(gamepad, Gyro, rates, 3))
            return false;
        if (!gyroOn)
            Array.Clear(rates);
        var buttons = 0;
        for (var index = 0; index < ButtonCount; index++)
            if (button(gamepad, index))
                buttons |= 1 << index;
        const short TriggerThreshold = 16384;
        state = new GyroState(buttons, rates[0], rates[1],
            axis(gamepad, LeftTriggerAxis) >= TriggerThreshold, axis(gamepad, RightTriggerAxis) >= TriggerThreshold,
            axis(gamepad, LeftXAxis), axis(gamepad, LeftYAxis), axis(gamepad, RightXAxis), axis(gamepad, RightYAxis));
        return true;
    }

    /// <summary>Switches the open pad's gyro off and on: SDL only sends the pad a change, and still counts it as on.</summary>
    internal bool RestartGyro()
    {
        if (gamepad == 0 || !gyroOn)
            return false;
        enableSensor(gamepad, Gyro, false);
        return enableSensor(gamepad, Gyro, true);
    }

    internal void Close()
    {
        if (gamepad != 0)
            closeGamepad(gamepad);
        gamepad = 0;
    }

    public void Dispose()
    {
        Close();
        quit();
    }

    private T Resolve<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module, name));

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool SetHint([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool Init(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Quit();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint GetGamepads(out int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Free(nint memory);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint OpenGamepad(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CloseGamepad(nint gamepad);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint GamepadName(nint gamepad);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool HasSensor(nint gamepad, int type);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool EnableSensor(nint gamepad, int type, [MarshalAs(UnmanagedType.U1)] bool enabled);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Pump();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool Connected(nint gamepad);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool SensorData(nint gamepad, int type, [Out] float[] data, int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool GamepadButton(nint gamepad, int button);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GamepadType(nint gamepad);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate short GamepadAxis(nint gamepad, int axis);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool RumbleGamepad(nint gamepad, ushort low, ushort high, uint milliseconds);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint NameForId(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)]
    private delegate bool IsGamepad(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate JoystickGuid GuidForId(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PlayerForId(uint id);

    [StructLayout(LayoutKind.Sequential)]
    private struct JoystickGuid
    {
        public ulong Low, High;
    }
}

internal static class Win32
{
    /// <summary>
    /// True when the emulator owns the foreground and its title names a running core. RetroArch titles its
    /// window "RetroArch" alone until content runs, so a failed load or the bare menu never captures the cursor.
    /// </summary>
    internal static bool ShowsRunningGame(int processId)
    {
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var owner) == 0 || owner != processId)
            return false;
        var title = new StringBuilder(256);
        GetWindowTextW(window, title, title.Capacity);
        var text = title.ToString().Trim();
        return text.Length > 0 && !string.Equals(text, "RetroArch", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether any XInput slot has a pad.</summary>
    internal static bool AnyXInputPad()
    {
        for (uint slot = 0; slot < 4; slot++)
            try
            {
                if (XInputGetState(slot, out _) == 0)
                    return true;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint slot, out XInputState state);

    internal static void MoveCursor(int dx, int dy)
    {
        var input = new Input { Type = 0, Mouse = new MouseInput { X = dx, Y = dy, Flags = 0x0001 } };
        SendInput(1, in input, Marshal.SizeOf<Input>());
    }

    internal static nint Foreground() => GetForegroundWindow();

    /// <summary>A key by its DirectInput code (the scan code; 0x80 and up are the extended keys such as the arrows).</summary>
    internal static bool SendDirectInputKey(byte code, bool released)
    {
        const uint ScanCode = 0x0008, KeyUp = 0x0002, Extended = 0x0001;
        var input = new KeyInput
        {
            Type = 1,
            Key = new KeyboardInput
            {
                Scan = (ushort)(code & 0x7F),
                Flags = ScanCode | (released ? KeyUp : 0) | ((code & 0x80) != 0 ? Extended : 0)
            }
        };
        return SendKeyInput(1, in input, Marshal.SizeOf<KeyInput>()) == 1;
    }

    /// <summary>"pid 123 'title'" for the log.</summary>
    internal static string Describe(nint window)
    {
        if (window == 0)
            return "nothing";
        GetWindowThreadProcessId(window, out var owner);
        var title = new StringBuilder(256);
        GetWindowTextW(window, title, title.Capacity);
        return $"pid {owner} '{title}'";
    }

    internal static bool SendMouseButton(bool right, bool released)
    {
        uint flags = right ? (released ? 0x0010u : 0x0008u) : (released ? 0x0004u : 0x0002u);
        var input = new Input { Type = 0, Mouse = new MouseInput { Flags = flags } };
        return SendInput(1, in input, Marshal.SizeOf<Input>()) == 1;
    }

    [DllImport("user32.dll", ExactSpelling = true, EntryPoint = "SendInput")]
    private static extern uint SendKeyInput(uint count, in KeyInput inputs, int size);

    // The INPUT union is as large as its mouse member, so the keyboard form is padded to that size.
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInput
    {
        public uint Type;
        public KeyboardInput Key;
        private readonly long padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    internal static (int X, int Y) CursorPosition() =>
        GetCursorPos(out var point) ? (point.X, point.Y) : (0, 0);

    internal static void SetCursorPosition((int X, int Y) position) => SetCursorPos(position.X, position.Y);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    /// <summary>
    /// Puts the cursor where Supermodel reads the given steering (-1 full left, 1 full right): across its picture, which
    /// keeps the Model 3 shape (496 by 384) centred in the window, as Supermodel's mouse axes measure it. Returns the
    /// x placed, or null when nothing moved.
    /// </summary>
    internal static int? Steer(float amount, int? last) => Place(amount, 0, last);

    /// <summary>
    /// Puts the cursor where Supermodel's mouse axes read these amounts (-1 to 1 from the picture's centre, y growing
    /// downwards) in the foreground window. Returns the x placed, or null when nothing moved (same x as last).
    /// </summary>
    internal static int? Place(float amountX, float amountY, int? last = null)
    {
        var window = GetForegroundWindow();
        if (!GetClientRect(window, out var client) || client.Right <= 0 || client.Bottom <= 0)
            return null;
        var origin = new Point();
        if (!ClientToScreen(window, ref origin))
            return null;
        // The Model 3 picture (496 by 384) as large as fits, centred.
        var width = Math.Min(client.Right, (int)(client.Bottom * 496.0 / 384.0));
        var height = Math.Min(client.Bottom, (int)(client.Right * 384.0 / 496.0));
        var x = origin.X + client.Right / 2 + (int)Math.Round(amountX * (width / 2 - 1));
        var y = origin.Y + client.Bottom / 2 + (int)Math.Round(amountY * (height / 2 - 1));
        if (x == last)
            return null;
        SetCursorPos(x, y);
        return x;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out Rect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint window, ref Point point);

    internal static void CenterCursor()
    {
        if (GetWindowRect(GetForegroundWindow(), out var rect))
            SetCursorPos((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(nint window, StringBuilder text, int count);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint SendInput(uint count, in Input inputs, int size);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }
}
