# Model 2 Emulator (ElSemi)

Recognised by `emulator.exe` or `emulator_multicpu.exe` with an `EMULATOR.INI` that has an `[Input]` section beside
it. No plugin settings file is needed; `unified-emulator-setup.model2.json` with `{ "Enabled": false }` turns it off.

## Controls

- **Per-game input files** (`CFG\<rom>.input`) are written for every known game and its clones, in the emulator's own
  binary format, with each control on the pad button RetroArch's layout gives it (or the one chosen in *Game
  controls*). `XInput=1` is set in `EMULATOR.INI`.
- **Driving games**: left stick steers, **RT accelerates, LT brakes**, all analog, as on a cabinet. Other analog games
  (Wave Runner, skiing, Desert Tank…) are analog too.
- **Without an XInput pad** (for example a Switch-mode pad), the game gets a keyboard input file with the plugin's
  keys, and the pad helper presses those keys from the pad. Steering and pedals are then all-or-nothing.
- **Esc**, or **Select + Start** held for 1.5 seconds, closes the emulator.

### Light-gun games (gyro)

House of the Dead, Virtua Cop 1 and 2, Gunblade NY, Behind Enemy Lines and Rail Chase 2 aim with the pad's gyro: the
helper moves the mouse, **ZR** is the trigger (left mouse button), **R** reloads (right mouse button), **R3** centres
and **R3 + D-pad up/down** changes the speed. The plugin installs a bold, high-contrast crosshair style
(`artwork\crosshairs`) for player 1. Gun games always stay 4:3, because the gun aims in 4:3.

## Emulator options

| Option | Effect |
| --- | --- |
| Find the Model 2 ROMs | LaunchBox only passes the game's name, and the emulator only looks in the folders in `EMULATOR.INI`. The game's ROM folder is added there (replacing a folder that does not exist on this PC, or as a new one). |
| Match the desktop resolution | Full-screen width and height set to the desktop's. The 4:3 picture runs in a 4:3 window centred over the monitor with black bars (the emulator's own full screen would stretch it). |
| Widescreen (hack) | Each game's LUA script (`scripts\<rom>.lua`, `wide=true`) shows more of the scene to the sides, in the emulator's own full screen. **F5** toggles it in game. Some 2D is stretched; objects may appear late at the edges. Per game; off by default. |
