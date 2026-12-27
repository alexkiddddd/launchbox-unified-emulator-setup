# Settings

## The settings window

**Tools → Unified Emulator Setup** in LaunchBox. Changes apply to the next game you start.

The window has a list on the left and the chosen page on the right, like LaunchBox's own options. Each emulator's
options are in titled groups: *Picture*, *Controller*, and *Starting and leaving games*.

| Page | What it does |
| --- | --- |
| **General** | The plugin's version with **Check for updates**, and the switches for every emulator: set up the controller, Select shortcuts, Big Box navigation. |
| **Emulators → *each emulator*** | Only the emulators LaunchBox has. The page shows the platforms LaunchBox runs on it, whether the plugin has it set up, its options (*Default*, with *Restore originals*) and a *Per game* list (Default / Yes / No, with a Platform column) that also opens each game's *Buttons…* list. |
| **Controller → Buttons** | Pick *Systems* (consoles and arcade panels) or *Plugin shortcuts* at the top. The system's pad (or the arcade panel) is drawn between two columns of boxes, each joined by a dotted line to its button and naming the button on your pad that presses it (dimmed buttons without a box: none). Point at a box or a button for its full name. Click a box, then press a button on your controller to give it that console button (the two swap; changed boxes are orange, *Reset this system* undoes them); every game of the system uses it from the next launch. The boxes use your pad's own names (Switch, PlayStation or Xbox). *Plugin shortcuts* lists what the plugin adds to your pad in each emulator (Select + Start held to close, Start held for the test menu, the Select shortcuts, the light-gun sight buttons). |
| **Controller → Keyboard** | The keyboard keys shared by all non-RetroArch emulators. |
| **Controller → Aim speeds** | Gyro aiming speed: a default and per-game values (in %). |
| **Diagnostics** | Connected pads, plugin files, recent game notices, known problems, *Open log*, *Open plugin folder*. |

## General and RetroArch switches (`unified-emulator-setup.json`)

| Key | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `false` | Set up RetroArch's controller every time a game starts in the RetroArch emulator named by `EmulatorId`. |
| `EmulatorId` | – | LaunchBox's ID of the RetroArch emulator (from `Data\Emulators.xml`). Not shown in the window. |
| `GenericXInput` | `false` | Use the position-based layout (set it to `true`; `false` is the older device-specific mode). |
| `RetroBatHotkeys` | `false` | Select-button shortcuts (menu, exit, save/load state…) in RetroArch, PCSX2, Dolphin and Supermodel. |
| `RetroArchDirectExit` | `false` | Select + Start closes RetroArch on the first press. |
| `RetroArchSdlFallback` | `false` | With no XInput pad, use the pad RetroArch's SDL2 recognises (Switch mode and others). |
| `BigBoxSdlNavigation` | `true` | Turn an SDL pad into Big Box's keys (needs the three switches above that enable SDL). |
| `MenuNintendoLetters` | `true` | In the menus of Big Box and RetroArch a Nintendo (Switch-mode) pad's buttons count by letter: A selects, B goes back. Off: the bottom button (B) selects in Big Box, and RetroArch keeps its own `menu_swap_ok_cancel_buttons`. |
| `RetroArchGyroAim` | `true` | Gyro aiming in RetroArch light-gun games. |
| `RetroArchCoinOnSelectRelease` | `false` | Arcade coin (F13) when Select is released alone. XInput only. Not in the window. |

## Emulator options (also in `unified-emulator-setup.json`)

| Key | Default | Per game | Meaning |
| --- | --- | --- | --- |
| `FindRoms` | on | no | Model 2: add the game's ROM folder to `EMULATOR.INI`. |
| `Model2Fullscreen` | on | no | Model 2: full screen at the main screen's resolution. |
| `SupermodelFullscreen` | on | no | Supermodel: full screen at the main screen's resolution. |
| `RetroArchPlatformResolution` | (unset) | no | Object: per LaunchBox platform, `"screen"` or `"native"` internal resolution for RetroArch's 3D cores (Flycast, Mupen64Plus-Next, SwanStation, PPSSPP, DeSmuME; FBNeo's Sega Model 2 games through their `Resolution` DIP switch). A platform without an entry is automatic: native when a shader applies to it, the largest size that fits the screen otherwise. Replaces `RetroArchFlycastSharp`. |
| `RetroArchPlatformInteger` | (unset) | no | Object: per LaunchBox platform, `"true"` or `"false"` for RetroArch's `video_scale_integer`, written before each of its games; a platform without an entry leaves RetroArch's setting. |
| `MatchDesktopResolution` | – | – | Older name for the three above; a file that still has it gives them its value and loses it on the next save. |
| `Model2Widescreen` | off | yes | Model 2 widescreen through each game's LUA script. Off, the game is 4:3 in a 4:3 display mode; black bars on a wide screen need the graphics card's scaling to keep the aspect ratio. |
| `SupermodelWidescreen` | off | yes | Supermodel's widescreen hack. |
| `SupermodelVibration` | on | no | Supermodel force feedback as pad rumble. |
| `SupermodelTestHold` | on | no | Supermodel: Start held alone 2 s presses Test (key 0) once, opening the game's test menu, as FBNeo's "Hold Start" in RetroArch. Select + Start still closes the game. |
| `RetroArchFbneoStrict` | off | no | Turns off FBNeo's "Allow patched romsets" core option; off puts the core's default back. |
| `RetroArchStickDpad` | on | no | Sets RetroArch's "Analog to Digital Type" to "Left Analog" for players 1-4 (retroarch.cfg and the game's remap), so the left stick moves d-pad-only games; cores that read the stick keep it. Off puts "Left Analog" back to none. |
| `RetroArchFbneoModern` | off | no | FBNeo's "Modern" button layout (device type 517) for players 1-4, in the core's remap file (created when missing), since RetroArch reads device types only from remaps. Games or content folders with their own remap keep it; guns and mice are never changed. Neo Geo games (by platform, or by FBNeo's own list of sets) keep the normal buttons unless chosen per game. Off gives back what the remap's `.original` has; a Modern you saved in RetroArch yourself stays. |
| `RetroArchGamePads` | (unset) | no | Object: `"modern"` or `"classic"` per FBNeo game, keyed like `RetroArchGameShaders`; wins over `RetroArchFbneoModern` and also changes the game's own remap file. |
| `RetroArchPgxp` | on | no | SwanStation (PlayStation): PGXP geometry, texture correction and culling on, in the core's options file; off sets them to false. The CPU mode and depth buffer are left alone. |
| `RetroArchStvService` | on | no | Sega ST-V (Titan) games in Kronos: Start held alone 2 s presses Test (key 0) and in the menu a short press of Start chooses and the right face button is Service (key 9), as in the other arcade emulators. Turns on `kronos_service_enabled` and, in these games only, puts the keys on RetroPad L2 and R2 and frees the pad's L2, R2 and L3; your own L2/R2 keys come back in the next game. |
| `RetroArchDosConf` | on | no | DOSBox Pure: `dosbox_pure_conf = "inside"` in the core's options file, so a zip with its own `dosbox.conf` (eXoDOS style) starts its game instead of showing the list of programs. Off turns only `"inside"` back to `"false"`; `"outside"` is left alone. |
| `RetroArchDosExit` | on | no | DOSBox Pure: a game that ends closes RetroArch instead of leaving DOS's prompt (started directly with the option above). When the zip's `dosbox.conf` does not end with `exit`, a copy that does is put in the game's saves (`saves\DOSBox-pure\NAME.pure.zip`), which the core lays over the zip; the zip itself is not changed. Writes `dosbox_pure_menu_time = "3"` in the core's options file (another time chosen there stays; `"-1"` is left alone) and `load_dummy_on_core_shutdown = "false"` in the core's override file `config\DOSBox-pure\DOSBox-pure.cfg`, so other cores are not affected. Off puts `"99"` back and removes the line. |
| `RetroArchVSync` | on | no | RetroArch's `video_vsync`. On, and with `video_refresh_rate` under 70, DOSBox Pure also gets `dosbox_pure_force60fps = "true"`: DOS games run at 70 frames a second and RetroArch drops VSync for a game faster than the screen. Another rate set in the core is left alone; off turns `"true"` back to `"false"`. |
| `RetroArchVideoDriver` | (unset) | no | Text: `vulkan`, `d3d11`, `d3d12` or `glcore`, written to `retroarch.cfg`; unset leaves RetroArch's own. |
| `RetroArchShaders` | (unset) | no | Object: `"*"` is the shader for all platforms without their own (`config\global.slangp`, removed again when unset, `"none"` for no shader); a core id (`"fbneo"`) is a per-core choice from earlier versions, still honoured. |
| `RetroArchPlatformShaders` | (unset) | no | Object: a shader preset per LaunchBox platform (`"Sega Genesis": "shaders_slang/crt/crt-geom.slangp"`). Before each game it is written as the core's preset (`config\Core\Core.slangp`, first line marks it as the plugin's); a core preset the user had is kept as `.user` and restored for a platform without a choice. |
| `RetroArchGameShaders` | (unset) | no | Object: a shader preset per RetroArch game, keyed `"retroarch/" + the ROM's file name in lower case`; wins over the platform's and is written the same way (the core's preset). Empty or missing: the platform's. |
| `Model2VSync` | on | no | `ForceSync=1` in the Model 2 Emulator's `EMULATOR.INI` (a fresh file has 0, and the games judder). |
| `Model2TestHold` | on | no | Model 2 Emulator: Start held alone 2 s presses Test (key 0) once, opening the game's test menu, as FBNeo's "Hold Start" in RetroArch. Select + Start still closes the game. |
| `Model2GyroAim`, `SupermodelGyroAim` | on | no | Gyro aiming in that emulator's light-gun games (RetroArch has `RetroArchGyroAim`). In the Model 2 Emulator a pad without a gyro aims with its left stick (Supermodel and RetroArch read the stick themselves). |
| `DolphinFullscreen`, `Pcsx2Fullscreen`, `RyujinxFullscreen` | on | no | Start full screen. |
| `DolphinSharp`, `Pcsx2Sharp`, `RyujinxSharp` | on | yes | Internal resolution that fits the screen (*Screen*) or native. |
| `DolphinVSync`, `Pcsx2VSync` | on | yes | Vertical sync. |
| `DolphinQuietExit`, `Pcsx2QuietExit`, `RyujinxQuietExit` | on | no | Stop the game without a confirmation dialog. |
| `DolphinWidescreen`, `Pcsx2Widescreen` | off | yes | 16:9 (see the emulator pages). |
| `DolphinTestHold` | on | no | Dolphin, Triforce games only: Start held alone 2 s presses Test (key 0) once, opening the game's test menu, as FBNeo's "Hold Start" in RetroArch. Select + Start still closes the game. |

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
| `paused-emulators.json` | window | Emulators whose originals were restored, e.g. `["eden"]`: the plugin leaves them and their games alone until *Turn back on*. |
| `unified-emulator-setup.log` | plugin | Diagnostic log. |

Before its first change to an emulator's file, the plugin keeps the file as it was beside it, as `<file>.original`.
**Restore originals**, on each emulator's page, puts those copies back (after listing them and asking), removes them
and pauses the emulator. It does nothing while that emulator is open. Files the plugin made from nothing stay, unused.

Files from the plugin's earlier name (`controller-manager*`) are renamed to `unified-emulator-setup*` automatically.
