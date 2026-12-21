using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Finds the RetroArch port a game has set to a light gun (Quick Menu → Controls → Device Type, saved as a
/// remap file) and renders the pad bindings that drive that gun.
/// </summary>
public static partial class Lightgun
{
    private const int LightgunDevice = 4; // RETRO_DEVICE_LIGHTGUN; subclasses (Super Scope = 260) keep it in the low byte
    private const int MaxPorts = 8;

    /// <summary>Returns the core named by -L/--libretro, resolved against the RetroArch folder.</summary>
    public static string? CorePath(string? commandLine, string retroArchDirectory)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return null;
        var match = CoreArgument().Match(commandLine);
        if (!match.Success)
            return null;
        var core = match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["plain"].Value;
        return Path.GetFullPath(Path.IsPathRooted(core) ? core : Path.Combine(retroArchDirectory, core));
    }

    /// <summary>
    /// Returns the 1-based port whose RetroArch device type is a light gun for this core and content, using the
    /// same remap files RetroArch loads (game, then content folder, then core), or null when there is none.
    /// </summary>
    public static int? FindPort(string retroArchDirectory, string corePath, string contentPath)
    {
        var config = ReadConfig(Path.Combine(retroArchDirectory, "retroarch.cfg"));
        if (config.TryGetValue("auto_remaps_enable", out var auto) && auto == "false")
            return FromDevices(config);

        var coreName = ReadCoreName(retroArchDirectory, config, corePath);
        if (coreName is null)
            return FromDevices(config);
        var remaps = ResolveDirectory(retroArchDirectory,
            config.GetValueOrDefault("input_remapping_directory"), Path.Combine("config", "remaps"));
        var folder = Path.Combine(remaps, coreName);
        var contentFolder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(contentPath)));
        foreach (var name in new[] { Path.GetFileNameWithoutExtension(contentPath), contentFolder, coreName })
        {
            if (string.IsNullOrEmpty(name))
                continue;
            var remap = Path.Combine(folder, name + ".rmp");
            if (File.Exists(remap))
                return FromDevices(ReadConfig(remap));
        }
        return FromDevices(config);
    }

    /// <summary>Gun bindings for an SDL pad (SDL button numbers) on the given 1-based port.</summary>
    public static string RenderBindings(int port, int joypadIndex)
    {
        var player = $"input_player{port}_";
        var result = new StringBuilder();
        Add("joypad_index", joypadIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add("mouse_index", "0");
        Add("gun_trigger_btn", "nul");
        Add("gun_trigger_axis", "+5");   // ZR / right trigger
        Add("gun_aux_a_btn", "10");      // right shoulder
        Add("gun_aux_a_axis", "nul");
        Add("gun_aux_b_btn", "9");       // left shoulder
        Add("gun_aux_b_axis", "nul");
        Add("gun_start_btn", "6");
        Add("gun_select_btn", "4");
        // The gyro moves the system cursor; keep it from taking over RetroArch's own menu.
        result.Append("menu_mouse_enable = \"false\"\n");
        return result.ToString();

        void Add(string key, string value) => result.Append(player).Append(key).Append(" = \"").Append(value).Append("\"\n");
    }

    /// <summary>Restores RetroArch's default menu mouse for games without a gun (a gun game turns it off).</summary>
    public static string RenderMenuMouse() => "menu_mouse_enable = \"true\"\n";

    /// <summary>
    /// Puts RetroArch's defaults back on every port except the gun port (and player 1's pad index, which the
    /// overlay sets itself). RetroArch saves its running settings on exit, so a gun game's port bindings would
    /// otherwise leak into later games, e.g. player 2 reading player 1's pad and mouse.
    /// </summary>
    public static string RenderResets(int? gunPort)
    {
        var result = new StringBuilder();
        for (var port = 1; port <= ResetPorts; port++)
        {
            if (port == gunPort)
                continue;
            var player = $"input_player{port}_";
            var index = (port - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (port > 1)
                Add("joypad_index", index);
            Add("mouse_index", index);
            foreach (var control in new[] { "gun_trigger", "gun_aux_a", "gun_aux_b", "gun_start", "gun_select" })
            {
                Add(control + "_btn", "nul");
                Add(control + "_axis", "nul");
            }

            void Add(string key, string value) => result.Append(player).Append(key).Append(" = \"").Append(value).Append("\"\n");
        }
        return result.ToString();
    }

    private const int ResetPorts = 4;

    private static int? FromDevices(IReadOnlyDictionary<string, string> values)
    {
        for (var port = 1; port <= MaxPorts; port++)
            if (values.TryGetValue($"input_libretro_device_p{port}", out var text) && int.TryParse(text, out var device)
                && (device & 0xFF) == LightgunDevice)
                return port;
        return null;
    }

    private static string? ReadCoreName(string retroArchDirectory, IReadOnlyDictionary<string, string> config, string corePath)
    {
        var infoDirectory = ResolveDirectory(retroArchDirectory, config.GetValueOrDefault("libretro_info_path"), "info");
        var info = Path.Combine(infoDirectory, Path.GetFileNameWithoutExtension(corePath) + ".info");
        if (!File.Exists(info))
            return null;
        return ReadConfig(info).GetValueOrDefault("corename") is { Length: > 0 } name
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? name : null;
    }

    private static string ResolveDirectory(string retroArchDirectory, string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value) || value == "default")
            return Path.Combine(retroArchDirectory, fallback);
        // RetroArch writes ":\" for paths relative to its own folder.
        if (value.StartsWith(':'))
            return Path.GetFullPath(Path.Combine(retroArchDirectory, value.TrimStart(':', '\\', '/')));
        return Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(retroArchDirectory, value));
    }

    private static Dictionary<string, string> ReadConfig(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
            return values;
        foreach (var line in File.ReadLines(path))
        {
            var match = ConfigLine().Match(line);
            if (match.Success)
                values[match.Groups["key"].Value] = match.Groups["value"].Value;
        }
        return values;
    }

    [GeneratedRegex("""(?:^|\s)(?:-L|--libretro)(?:\s+|=)(?:"(?<quoted>[^"]+)"|(?<plain>\S+))""")]
    private static partial Regex CoreArgument();

    [GeneratedRegex("""^\s*(?<key>[A-Za-z0-9_]+)\s*=\s*"?(?<value>[^"]*)"?\s*$""")]
    private static partial Regex ConfigLine();
}

/// <summary>Turns gyro rates into relative cursor movement, tracking the resting bias while the pad is still.</summary>
public sealed class GyroAim
{
    public const float DefaultSpeed = 2000f;
    public const float MinSpeed = 300f, MaxSpeed = 12000f, SpeedStep = 1.15f;
    private const float StillThreshold = 0.03f;   // rad/s: below this the pad counts as resting
    private const float Deadzone = 0.008f;        // rad/s after removing the bias
    private const float BiasTimeConstant = 2f;    // seconds
    private float biasPitch, biasYaw, restX, restY;
    private bool hasBias;

    public float Speed { get; set; } = DefaultSpeed;

    /// <summary>Returns whole pixels to move for gyro rates (rad/s: pitch about X, yaw about Y) over dt seconds.</summary>
    public (int X, int Y) Update(float pitch, float yaw, float dt)
    {
        if (dt <= 0 || dt > 0.25f)
            return (0, 0);
        if (MathF.Abs(pitch - biasPitch) < StillThreshold && MathF.Abs(yaw - biasYaw) < StillThreshold)
        {
            // The first resting sample sets the bias at once; later ones only nudge it.
            var blend = hasBias ? MathF.Min(1f, dt / BiasTimeConstant) : 1f;
            hasBias = true;
            biasPitch += (pitch - biasPitch) * blend;
            biasYaw += (yaw - biasYaw) * blend;
        }
        var x = Filter(yaw - biasYaw);
        var y = Filter(pitch - biasPitch);
        restX += -x * Speed * dt;
        restY += -y * Speed * dt;
        var moveX = (int)restX;
        var moveY = (int)restY;
        restX -= moveX;
        restY -= moveY;
        return (moveX, moveY);

        static float Filter(float rate) => MathF.Abs(rate) < Deadzone ? 0 : rate;
    }

    /// <summary>The speed people see: a percentage of <see cref="DefaultSpeed"/> (100% is the normal speed).</summary>
    public static int ToPercent(float speed) => (int)MathF.Round(speed / DefaultSpeed * 100f);

    public static float FromPercent(float percent) => percent / 100f * DefaultSpeed;

    public void Faster() => Speed = MathF.Min(MaxSpeed, Speed * SpeedStep);

    public void Slower() => Speed = MathF.Max(MinSpeed, Speed / SpeedStep);
}

/// <summary>
/// Remembers the cursor speed chosen for each game ("Platform/Title") in a small JSON file, plus an optional
/// <see cref="DefaultKey"/> entry for games without their own speed.
/// </summary>
/// <summary>
/// Aims a light gun with a stick when the pad has no gyro (Model 2 Emulator, which only aims with the mouse): the
/// stick's tilt is the cursor's speed, past a dead zone and on a curve so small tilts aim finely. The speed is the
/// gyro's (<see cref="GyroAim.Speed"/>), so R3 + d-pad up/down changes both and each game keeps its own.
/// </summary>
public sealed class StickAim
{
    /// <summary>Pixels a second at full tilt for each unit of speed (the default speed: 1500 pixels a second).</summary>
    public const float PixelsPerSpeed = 0.75f;
    public const float DeadZone = 0.15f;

    public float Speed { get; set; } = GyroAim.DefaultSpeed;
    private float restX, restY;

    /// <summary>The cursor's move for this reading: the stick from -32768 to 32767, Y growing downwards (SDL).</summary>
    public (int X, int Y) Update(short x, short y, float dt)
    {
        restX += Curve(x) * Speed * PixelsPerSpeed * dt;
        restY += Curve(y) * Speed * PixelsPerSpeed * dt;
        var (moveX, moveY) = ((int)restX, (int)restY);
        (restX, restY) = (restX - moveX, restY - moveY);
        return (moveX, moveY);
    }

    private static float Curve(short raw)
    {
        var value = Math.Clamp(raw / 32767f, -1f, 1f);
        var past = (Math.Abs(value) - DeadZone) / (1 - DeadZone);
        return past <= 0 ? 0 : Math.Sign(value) * past * past;
    }
}

public static class GyroSpeeds
{
    public const string FileName = "gyro-speeds.json";
    public const string DefaultKey = "Default";

    public static float Read(string path, string game)
    {
        var speeds = ReadAll(path);
        return speeds.TryGetValue(game, out var speed) || speeds.TryGetValue(DefaultKey, out speed)
            ? speed : GyroAim.DefaultSpeed;
    }

    /// <summary>Returns every valid entry, including <see cref="DefaultKey"/>; an unreadable file reads as empty.</summary>
    public static Dictionary<string, float> ReadAll(string path)
    {
        try
        {
            var speeds = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, float>>(File.ReadAllText(path)) ?? [] : [];
            return speeds.Where(entry => IsValid(entry.Value)).ToDictionary(entry => entry.Key, entry => entry.Value);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return [];
        }
    }

    public static void Write(string path, string game, float speed)
    {
        var speeds = ReadAll(path);
        speeds[game] = speed;
        WriteAll(path, speeds);
    }

    /// <summary>Replaces the file with these entries; speeds outside the allowed range are clamped.</summary>
    public static void WriteAll(string path, IReadOnlyDictionary<string, float> speeds)
    {
        var rounded = speeds.ToDictionary(entry => entry.Key,
            entry => MathF.Round(Math.Clamp(entry.Value, GyroAim.MinSpeed, GyroAim.MaxSpeed)));
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(rounded, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }

    public static bool IsValid(float speed) => speed is >= GyroAim.MinSpeed and <= GyroAim.MaxSpeed;
}
