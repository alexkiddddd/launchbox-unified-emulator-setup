# Unified Emulator Setup

A LaunchBox / Big Box plugin that gives every emulator the **same controller layout** and sensible **display
settings**, with no per-emulator setup. Plug in one gamepad, start a game from LaunchBox or Big Box, and the plugin
writes that emulator's input and display files just before the game launches.

- **One layout everywhere.** RetroArch's RetroPad is the reference. Every other emulator gets the same controls *by
  physical position*: the bottom face button is always the bottom face button, whatever letter it has (Xbox, Nintendo
  and PlayStation layouts all behave the same).
- **XInput first, SDL3 for the rest.** Xbox-style (XInput) pads are used directly. Pads that are not XInput, such as
  Switch-mode pads (Switch Pro, 8BitDo in Switch mode, Joy-Con), are read through SDL3 by a small helper process.
- **Keyboard always works too.** A fixed keyboard scheme based on RetroArch's default keys is written next to the
  pad bindings, so a game can always be played on the keyboard.
- **Gyro aiming** for light-gun games, **rumble** from arcade racing games' force-feedback commands, **widescreen**
  and **resolution** options per emulator and per game.
- **Settings window** in LaunchBox's *Tools* menu, translated into English, Portuguese, Spanish, French, German and
  Italian (it follows LaunchBox's interface language).

The plugin only changes the keys it manages. Every other line, comment and setting in an emulator's file stays as it
was, and the first time a file is changed the original is kept beside it as `.original`.

## Screenshots

*Tools → Unified Emulator Setup* in LaunchBox (the games are examples):

| | |
| --- | --- |
| ![Options of one emulator, in groups](docs/images/emulator-options.png)<br>Each emulator's options | ![Table of games with a choice for each](docs/images/per-game.png)<br>Choices for one game |
| ![SNES pad with the button of your controller for each of its buttons](docs/images/buttons-snes.png)<br>Your controller's buttons on each system | ![Arcade panel with the same boxes](docs/images/buttons-arcade.png)<br>The arcade panel |

![List of the shortcuts the plugin adds in RetroArch](docs/images/shortcuts.png)

## Supported emulators

| Emulator | Systems | Controller | Display / other |
| --- | --- | --- | --- |
| **RetroArch** | everything RetroArch runs | Player 1 pad slot (XInput, or SDL2 fallback for Switch-mode pads); Select-button hotkeys; gyro aiming in light-gun games; left stick as d-pad in d-pad-only games | Video driver; a shader preset per LaunchBox platform; Flycast and FBNeo Model 2 resolution that fits the screen |
| **Dolphin** | GameCube, Wii, **Triforce** | GameCube pad, Wii Remote + Nunchuk; XInput or SDL3 (Switch-mode) pads; Triforce coin / test / service | Full screen, resolution, VSync, widescreen (game codes or hack), quiet exit |
| **PCSX2** (Qt) | PlayStation 2 | DualShock 2 on player 1; Select-button hotkeys | Full screen, resolution, VSync, widescreen patches, quiet exit |
| **Model 2 Emulator** (ElSemi) | Sega Model 2 | Per-game input files for every known game (analog steering and pedals with XInput); Switch-mode pads as keys; gyro light guns | ROM folder discovery, full screen at the desktop resolution, VSync, 4:3 centred window or widescreen LUA scripts |
| **Supermodel** | Sega Model 3 | Every input of every game in `Games.xml`; Switch-mode pads with analog steering through the mouse; gyro light guns | Desktop resolution, widescreen hack, **rumble** from the drive board |
| **Ryujinx** | Nintendo Switch | Player 1 pad + keyboard (dynamic input swap) | Full screen, resolution scale, quiet exit |
| **Eden** | Nintendo Switch | Player 1 pad by position (gyro on), keyboard with no pad | Borderless full screen (with `-f -g` as LaunchBox's command line), resolution for the screen, docked or handheld, quiet exit |
| **Cemu** | Wii U | Wii U GamePad on an XInput or Switch-mode pad (gyro on), keyboard with no pad | Full screen, V-Sync, resolution graphic pack that fits the screen |

Holding **Back + Start** (Select + Start) for 1.5 seconds closes the game in every one of them; Esc closes at once, except in
RetroArch's MS-DOS games, where a tap goes to the game and Esc closes when held as long.

Detailed behaviour, the files each emulator gets and known limits are in [`docs/`](docs/README.md).

## Requirements

- **Windows 10/11, x64.**
- **LaunchBox / Big Box 14.1 or later** (built and tested against 14.1, which runs on .NET 10).
- **.NET 10 Desktop Runtime (x64)** for the pad helper (`UnifiedEmulatorSetup.PadHelper.exe`). LaunchBox carries its
  own copy of .NET, but the helper runs as a separate process and uses the runtime installed on the system.
- A gamepad. XInput (Xbox-style) pads give the best results. Switch-mode pads work through SDL3; gyro aiming needs a
  pad whose gyro SDL3 can read (Switch Pro, Joy-Con, 8BitDo in Switch mode, DualShock 4 / DualSense).
- The emulators themselves, installed and working on their own first. **The plugin does not include or download any
  emulator, BIOS, firmware or game.** Use your own legally obtained copies.

## Install

1. Close LaunchBox and Big Box (they lock the plugin DLLs).
2. Download `UnifiedEmulatorSetup-vX.Y.Z.zip` from the [Releases](../../releases) page and extract it into
   `<LaunchBox>\Plugins`, so the files end up in `<LaunchBox>\Plugins\UnifiedEmulatorSetup`. (Windows may block
   files downloaded from the internet: if the plugin does not load, right-click the zip → *Properties* → *Unblock*
   before extracting.)
3. Or, from your own build (see below), create `<LaunchBox>\Plugins\UnifiedEmulatorSetup` and copy into it:
   - `UnifiedEmulatorSetup.LaunchBox.dll`, `UnifiedEmulatorSetup.Core.dll` and the `art` folder;
   - `UnifiedEmulatorSetup.PadHelper.exe`, `UnifiedEmulatorSetup.PadHelper.dll`,
     `UnifiedEmulatorSetup.PadHelper.runtimeconfig.json`, `UnifiedEmulatorSetup.PadHelper.deps.json` and `SDL3.dll`.
4. Start LaunchBox and open **Tools → Unified Emulator Setup**. Each emulator LaunchBox has gets a page with its
   options (and a *Per game* list where an option can differ per game); *Diagnostics* lists the connected pads and
   whether the plugin files are present.

### Update

**Tools → Unified Emulator Setup** (from version 1.2.0) looks for a newer release on GitHub when it opens and offers
it on the *General* page. **Download and install** installs it when LaunchBox and Big Box close; nothing is downloaded
before you press it. From 1.1.0 or earlier,
close LaunchBox and extract the new zip over the old folder; your settings stay.

### Per-emulator notes

- **Dolphin, PCSX2, Ryujinx, Eden, Cemu, Model 2 Emulator, Supermodel** are recognised by their executable (and, for the arcade
  emulators, by `EMULATOR.INI` / `Config\Supermodel.ini` beside it), wherever they are installed. Nothing else to set.
  Run each emulator once on its own first, so it creates its settings files; the plugin does not create them from
  nothing.
- **RetroArch** needs no setup either: when LaunchBox or Big Box starts, the plugin adds
  `--appendconfig "<plugin folder>\unified-emulator-setup.input.cfg"` to RetroArch's command lines in LaunchBox, and
  RetroArch reads the pad settings from that file. See [docs/retroarch.md](docs/retroarch.md).
- **Cemu** with no graphic packs gets the official set, downloaded once from the Cemu project's repository.
- To turn the plugin off for one of the automatically recognised emulators, put `{ "Enabled": false }` in its own
  file: `unified-emulator-setup.dolphin.json`, `.pcsx2.json`, `.ryujinx.json`, `.eden.json`, `.cemu.json`,
  `.model2.json` or `.supermodel.json`.

### Uninstall

Close LaunchBox, delete `Plugins\UnifiedEmulatorSetup` and remove the `--appendconfig` argument the plugin added to
RetroArch's command lines in LaunchBox.
Emulator files the plugin changed keep their last settings; each has its untouched copy as `<file>.original` if you
want to go back.

## Build from source

You need the **.NET 10 SDK** and LaunchBox's plugin API, `Unbroken.LaunchBox.Plugins.dll`, from your own LaunchBox
install (it is LaunchBox's file and is **not** included in this repository).

```powershell
# Core library tests (console runner; prints PASS/FAIL per case and exits non-zero on failure)
dotnet run -c Release --project tests

# The LaunchBox plugin (Core + LaunchBox DLLs and art)
dotnet build src/LaunchBox -c Release "-p:LaunchBoxSdk=C:\path\to\LaunchBox\Core\Unbroken.LaunchBox.Plugins.dll"

# The pad helper (SDL3 process; copies SDL3.dll next to it)
dotnet build src/GyroHelper -c Release
```

Output goes to `src/LaunchBox/bin/Release/net10.0-windows` and `src/GyroHelper/bin/Release/net10.0-windows`. Copy
both into `Plugins\UnifiedEmulatorSetup` as described under *Install*.

`tools/Generate` is a small command-line tool that renders a RetroArch config for one pad from an EmulationStation
`es_input.cfg` (used for the older, device-specific mode).

### Repository layout

| Path | What it is |
| --- | --- |
| `src/Core` | All emulator logic: input files, display settings, per-game options, translations. No LaunchBox dependency, fully testable. |
| `src/LaunchBox` | The plugin: LaunchBox hooks (`IGameLaunchingPlugin`, Big Box navigation), settings window, XInput/SDL2 readers. |
| `src/GyroHelper` | `UnifiedEmulatorSetup.PadHelper.exe`: the SDL3 process (pad detection, gyro aiming, Switch-mode pads as keys, rumble, on-screen notices). Kept out of the LaunchBox process on purpose. |
| `src/GyroHelper/native/SDL3.dll` | SDL 3.4.12, x64, unmodified ([zlib licence](THIRD-PARTY-NOTICES.md)). |
| `tests` | Console test runner and fixtures. |
| `STATUS.md` | What works, what is in progress and what is still to do. |
| `docs` | Per-emulator documentation; `docs/dev-notes-pt` holds the original development notes (Portuguese). |

## Known issues

- **Switch-mode pads:** while the plugin reads the pad through SDL3, the pad's player/stick lights turn on (SDL3 sets
  them; the hints that should prevent it had no effect in testing).
- **Switch-mode pads in Model 2 and Supermodel:** these emulators only read XInput, so a Switch-mode pad is played
  through keyboard keys. Steering and pedals are all-or-nothing in Model 2; Supermodel steers analog through the
  mouse cursor. For full analog control use an XInput pad.
- **L.A. Machineguns (Supermodel):** the crosshair does not move, although the service menu reads the gun.
  Emulation issue, not fixable by the plugin.
- **Sega Bass Fishing (Supermodel):** with an XInput pad the reel keeps showing "Winding opposite!".
- **Daytona USA 2 (Supermodel):** may stop at "network board not present" until Link ID is set to *Single* in the test
  menu once. The plugin shows a notice with the exact steps.
- **PCSX2:** the exit shortcut can open a confirmation dialog unless *Stop without asking* is on.
- **Gun games stay 4:3** in Model 2 and Supermodel even with widescreen on: the guns aim in 4:3, so a wider picture
  would put shots beside the sight.
- **Supermodel cannot open ROM paths with accented characters.**

More per emulator in [`docs/`](docs/README.md).

## Acknowledgements

The input layouts for Model 2 and Supermodel follow the XInput layouts of RetroBat's emulatorLauncher; Model 3
force-feedback command sets follow Supermodel's own drive-board code and the FFB Arcade Plugin's reading of them;
Dolphin's default hotkeys are reproduced from Dolphin so a missing `Hotkeys.ini` behaves the same. See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

LaunchBox and Big Box are products of Unbroken Software. This project is not affiliated with Unbroken Software, Sega,
Nintendo, Sony, Microsoft or any emulator project.

## Licence

[MIT](LICENSE). `SDL3.dll` is under the zlib licence (see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).
