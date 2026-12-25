# Troubleshooting

## Where to look

- **Tools → Unified Emulator Setup → Status and diagnostics**: emulators found, connected pads (*Detect
  controllers* shows each pad as XInput or HID/DirectInput read through SDL, and whether it has a gyro), plugin files
  present or missing, the last game notices, and known problems.
- **`unified-emulator-setup.log`** in the plugin folder (*Open log*): one line per launch with the emulator, the pads
  seen and whether the emulator was prepared, plus the pad helper's messages.
- **`<file>.original`** beside any emulator file the plugin changed: the file as it was before the first change.

## Common problems

| Symptom | Check |
| --- | --- |
| Nothing changes in an emulator | Run the emulator once on its own so it creates its settings; check the emulator is not turned off with `{ "Enabled": false }`; the emulator folder must not be reached through a link or junction. |
| RetroArch ignores the pad choice | The `--appendconfig` argument is missing, or `EmulatorId` does not match the emulator in `Data\Emulators.xml`, or `Enabled` / `GenericXInput` is not `true`. |
| "UnifiedEmulatorSetup.PadHelper.exe is missing" or the helper does not answer | Copy all the helper files (`.exe`, `.dll`, `.runtimeconfig.json`, `.deps.json`, `SDL3.dll`); install the .NET 10 Desktop Runtime (x64). |
| Switch-mode pad not seen | Use *Detect controllers*. If it says "not recognised as a game controller", SDL has no mapping for it. |
| No gyro aiming | The pad must report a gyro in *Detect controllers*; in RetroArch the game's remap must set the port to a light gun. |
| Pause Screen does not open with Select + east | Set *Game Pause* to a key in LaunchBox / Big Box settings. |
| Switch-mode pad lights turn on | Known: SDL3 turns them on while it reads the pad. |

## Reporting a problem

Use the [bug report form](https://github.com/alexkiddddd/launchbox-unified-emulator-setup/issues/new?template=bug_report.yml).
Include the plugin and LaunchBox versions, the emulator and its version, the pad (and whether it is in XInput or Switch mode),
and the relevant lines of `unified-emulator-setup.log`. **Remove personal paths from the log** before posting it.
Never attach BIOS, firmware, keys or game files.
