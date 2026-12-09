# Settings

## The settings window

**Tools → Unified Emulator Setup** in LaunchBox. Changes apply to the next game you start.

| Tab | What it does |
| --- | --- |
| **Emulators** | Display options for all emulators and for each one, with a default per emulator and a *Per game* list (Default / Yes / No). Also opens each game's *Buttons…* list. |
| **Features** | The controller switches below. |
| **Aim speeds** | Gyro aiming speed: a default and per-game values (in %). |
| **Buttons** | Pictures of the console or arcade panel next to your pad: click a button on either to see where it goes. |
| **Game controls** | Move a Model 2 / Supermodel game's controls to other buttons (like a RetroArch remap). |
| **Keyboard** | The keyboard keys shared by all non-RetroArch emulators. |
| **Status and diagnostics** | Emulators found, connected pads, plugin files, recent game notices, known problems, *Open log*, *Open plugin folder*. |

## Features switches (`unified-emulator-setup.json`)

| Key | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `false` | Set up RetroArch's controller every time a game starts in the RetroArch emulator named by `EmulatorId`. |
| `EmulatorId` | – | LaunchBox's ID of the RetroArch emulator (from `Data\Emulators.xml`). Not shown in the window. |
| `GenericXInput` | `false` | Use the position-based layout (set it to `true`; `false` is the older device-specific mode). |
| `RetroBatHotkeys` | `false` | Select-button shortcuts (menu, exit, save/load state…) in RetroArch, PCSX2, Dolphin and Supermodel. |
| `RetroArchDirectExit` | `false` | Select + Start closes RetroArch on the first press. |
| `RetroArchSdlFallback` | `false` | With no XInput pad, use the pad RetroArch's SDL2 recognises (Switch mode and others). |
| `BigBoxSdlNavigation` | `true` | Turn an SDL pad into Big Box's keys (needs the three switches above that enable SDL). |
| `RetroArchGyroAim` | `true` | Gyro aiming in RetroArch light-gun games. |
| `RetroArchCoinOnSelectRelease` | `false` | Arcade coin (F13) when Select is released alone. XInput only. Not in the window. |

## Emulator options (also in `unified-emulator-setup.json`)

| Key | Default | Per game | Meaning |
| --- | --- | --- | --- |
| `FindRoms` | on | no | Model 2: add the game's ROM folder to `EMULATOR.INI`. |
| `MatchDesktopResolution` | on | no | Model 2, Supermodel, Flycast: use the main screen's resolution. |
| `Model2Widescreen` | off | yes | Model 2 widescreen through each game's LUA script. |
| `SupermodelWidescreen` | off | yes | Supermodel's widescreen hack. |
| `SupermodelVibration` | on | no | Supermodel force feedback as pad rumble. |
| `DolphinFullscreen`, `Pcsx2Fullscreen`, `RyujinxFullscreen` | on | no | Start full screen. |
| `DolphinSharp`, `Pcsx2Sharp`, `RyujinxSharp` | on | yes | Internal resolution that fits the screen (*Screen*) or native. |
| `DolphinVSync`, `Pcsx2VSync` | on | yes | Vertical sync. |
| `DolphinQuietExit`, `Pcsx2QuietExit`, `RyujinxQuietExit` | on | no | Stop the game without a confirmation dialog. |
| `DolphinWidescreen`, `Pcsx2Widescreen` | off | yes | 16:9 (see the emulator pages). |

Per-game choices are stored in `game-options.json`, only where they differ from the default.

## Other files in the plugin folder

| File | Written by | Content |
| --- | --- | --- |
| `unified-emulator-setup.<emulator>.json` | you | `{ "Enabled": false }` turns the plugin off for `dolphin`, `pcsx2`, `ryujinx`, `model2` or `supermodel`. |
| `unified-emulator-setup.input.cfg` | plugin | The RetroArch config added with `--appendconfig`. |
| `game-options.json` | window | Per-game display options. |
| `game-controls.json` | window | Per-game control changes, e.g. `{ "model2/daytona": { "r2_axis": "r_y" } }`. |
| `keyboard.json` | window | Keyboard keys that differ from the defaults, e.g. `{ "start": "num1", "l2": "" }`. |
| `gyro-speeds.json` | window / in game | Gyro aiming speed per game (`"Platform/Title"`) and a default. |
| `known-issues.json` | plugin | The last 10 game notices shown in *Status and diagnostics*. |
| `unified-emulator-setup.log` | plugin | Diagnostic log. |

Files from the plugin's earlier name (`controller-manager*`) are renamed to `unified-emulator-setup*` automatically.
