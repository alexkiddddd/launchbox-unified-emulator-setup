# Project status

Last updated: 2026-12-25 · Current release: **1.4.0** · What changed in each version: [CHANGELOG.md](CHANGELOG.md)

This file says where the project stands: what works, what is being worked on and what is still to do. It is updated
with every change that lands on `main`.

## Works (tested with real games and pads)

| Emulator | State |
| --- | --- |
| RetroArch | Pad by slot, SDL2 fallback for Switch-mode pads, Select hotkeys, gyro light guns, 3D resolution per platform (automatic: native under a shader, the screen's otherwise; N64 tested, PS1/PSP/DS/Flycast/FBNeo Model 2 not yet), integer scaling per platform, a shader per game over its platform's (tested), PGXP on PlayStation (tested), left stick as d-pad in d-pad-only games (Mega Drive) while N64 games keep the stick, a shader per platform (Per platform tab; Master System, Mega Drive and Mega-CD share one core and each kept its own). Works on a new LaunchBox install with no manual setup; Select + Start held 1.5 s closes it (tested on a second PC). |
| Dolphin (GameCube, Wii) | Pad and Wii Remote by position, XInput and Switch-mode pads (the pad's gyro also moves the Wii Remote), hotkeys, display options. |
| Dolphin (Triforce) | All 8 tested games boot and play. Coin / test / service on the pad and keyboard; Start held 2 s opens the test menu (tested). |
| PCSX2 | DualShock 2 by position, hotkeys, display options. |
| Model 2 Emulator | Every known game, analog driving with XInput, Switch-mode pads as keys, gyro light guns, 4:3 window / widescreen (with community scripts; the settings window lists games without one). Full screen tested on a fresh install on a second PC. Start held 2 s opens the test menu (tested). Its own romset can sit beside FBNeo's (tested). Light guns aim with the left stick on pads without a gyro (tested). In the test menu the right face button is Service (tested). |
| Supermodel | All 25 tested Model 3 games except L.A. Machineguns; analog steering and rumble with Switch-mode pads; gyro guns and Star Wars Trilogy; Start held 2 s opens the test menu (tested). |
| Big Box | Menu and Pause Screen navigation with Switch-mode pads. |

## Partly tested

- **Settings window**: one page per emulator with its options, per-game rows and its own game notices; gyro aiming
  switch per emulator; dark Windows theme. Tested on a second PC. The Vulkan driver choice works with Slang shaders.
- **Gyro after a reconnect** (light-gun games): a precaution, unit tested, not yet tried with a real pad.
- **Eden loses the gyro of a Switch-mode pad that reconnects during a game** (buttons go on working). Not the plugin's:
  from the source, SDL's Switch driver counts sensor time from zero for each connection, while Eden's
  `SDLJoystick::UpdateMotion` drops readings older than `last_motion_update`, which it does not reset in `SetSDLJoystick`.
  Restarting Eden brings it back. Not yet reproduced here, nor reported to Eden.
- **FBNeo's Modern (arcade stick) buttons**, for every game or one: unit tested, the table looked at in a rendered
  window with sample games; not yet tried from LaunchBox. The layout itself was confirmed by the user with an arcade stick.
- **MS-DOS zips start directly in DOSBox Pure**: confirmed by the user from LaunchBox with Museum Madness.
- **Esc in MS-DOS games** (held 1.5 s closes, a tap is the game's): confirmed by the user from LaunchBox.
- **RetroArch closes when an MS-DOS game ends** (DOSBox Pure): confirmed by the user from LaunchBox with Doom. For zips whose `dosbox.conf` has no `exit` a copy with it goes in the
  game's saves: confirmed by the user with Museum Madness.
- **Touchpad taps in MS-DOS games**: measured on the test laptop, a tap lasts about 225 ms and does reach RetroArch. With
  Windows' mouse buttons swapped, a precision touchpad's raw input arrives already swapped and RetroArch swaps it again,
  so the tap is the right button in DOS. No plugin code: with the buttons not swapped the tap clicks (confirmed by the user in SimFarm).
- **A selects in the menus of Big Box and RetroArch with Switch-mode pads** (`MenuNintendoLetters`): Big Box confirmed by the user; RetroArch's menu unit tested, not yet tried with a pad.
- **Neo Geo games keep FBNeo's normal buttons under Modern**: chosen by the user after trying Modern on an arcade stick; unit
  tested, not yet tried from LaunchBox.
- **RetroArch VSync option**: confirmed by the user in an MS-DOS game (DOSBox Pure at 60 on a 60 Hz screen).
- **Restore originals** (each emulator's page): puts back the `.original` copies and pauses the emulator; unit
  tested, not yet used in LaunchBox.
- **Check for updates** (General page): unit tested, the check, the download and the install by the helper tried on a
  copy; not yet used in a real LaunchBox.
- **Plugin shortcuts picture** (Buttons tab): unit tested against the emulators' tables, seen in LaunchBox.
- **Buttons tab with boxes in two columns**: placement unit tested, every system looked at in a rendered window; not
  yet seen in LaunchBox.
- **System button changes (Buttons tab)**: swap, storage, RetroArch pad file and launch merge unit tested; the
  helper's button reading and the changes in real games not yet tested with a pad.
- **Model 2 VSync option** (`ForceSync=1`, on by default): setting it by hand fixed judder in Virtua Fighter 2; the
  option itself has not yet been seen to set it on a launch.

- **Cemu (Wii U)**: Yoshi's Woolly World boots in a test LaunchBox at the screen's resolution (graphic packs fetched
  on first launch), with V-Sync, keyboard controls and Esc exit. Breath of the Wild (base, update and DLC in one .wua) plays with a
  Switch-mode pad, buttons by position, and Back + Start closes Cemu. Gyro aiming and XInput mode not yet confirmed.
- **Ryujinx**: set up and installed in a test LaunchBox, not yet played with a game.
- **Eden (Switch)**: pad by position (Switch-mode order taken from Eden's own mapping), keyboard, display options and
  exit. Played on a second PC with an XInput pad (game with update and DLC installed to NAND): borderless full screen
  with `-f -g` on LaunchBox's command line; Select + Start held closes it. Switch mode option (docked/handheld; not yet tested).
- **Eden builds with SDL3** (pad GUID and binds as SDL3 gives them): a Switch-mode pad over Bluetooth works in a game on
  the second PC (2026-12-22). Its gyro works too (Tears of the
  Kingdom). PlayStation pads not yet tried there.
- **Short press of Start in the arcade test menu**: unit tested, not yet tried in a game (opening the menu and Service
  work in ST-V games on the desktop PC).
- **Held Select + Start exit** in PCSX2: written, not yet tested with a game (Dolphin and Supermodel tested).
- **Release zip**: the 1.0.0 zip installs and loads in LaunchBox / Big Box, and the pad helper starts (the later
  zips are built the same way and were not installed separately); a game launch from the
  zip install has not been tried yet.

## To do

- Nothing planned: what is left is trying the items above with real games.

## Known problems (not fixable in the plugin)

See [README.md → Known issues](README.md#known-issues).
