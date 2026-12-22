# Supermodel (Sega Model 3)

Recognised by `supermodel.exe` with `Config\Supermodel.ini` (or `Config\Supermodel.base.ini`) beside it. No plugin
settings file is needed; `unified-emulator-setup.supermodel.json` with `{ "Enabled": false }` turns it off.

## Controls

- Every input of every game listed in `Config\Games.xml` gets RetroArch's layout by position (`[ Global ]` in
  `Supermodel.ini`), with the XInput pad binding and the plugin's keyboard key. Per-game changes from *Game controls*
  move inputs like a RetroArch remap. Mouse bindings already in the file (light guns) are kept.
- **Fighting games** (Virtua Fighter 3, Fighting Vipers 2): Guard, Punch, Kick, Escape on the face buttons.
- **Driving games**: left stick steers, RT accelerates, LT brakes. Games whose wheel turns too far from a stick (Dirt
  Devils, Daytona USA 2) get a narrower steering range. The right stick is the 4-speed lever, RB/LB shift up
  and down, and the face buttons are the view buttons.
- **Without an XInput pad** (Switch mode): Supermodel would read the pad through DirectInput with other button
  numbers, so no pad bindings are written; the pad helper presses the keys instead and steers **analog through the
  mouse cursor** (also the Ski Champ skis, the Magical Truck lever and the Sega Bass Fishing reel).
- **Select hotkeys** (`RetroBatHotkeys`, on by default for Supermodel), through Supermodel's own keys while the game
  is in front: Select + Start exit, Select + south pause, Select + west / north save / load state, Select + D-pad up
  next slot, Select + R3 screenshot, Select + L3 full screen. Select alone inserts a coin.

### Gyro aiming

Light-gun games and **Star Wars Trilogy**'s flight stick aim with the pad's gyro through the mouse, as in Model 2.

### Rumble (`SupermodelVibration`)

Model 3 racing games send commands to their force-feedback (drive) board. Supermodel passes them on as its
`RawDrive` output (the plugin sets `Outputs = win` only when the file has none). The pad helper turns them into short
rumble pulses that fade, since a pad motor that held a wheel force would just buzz. Known command sets: Daytona USA 2,
Scud Race, Le Mans 24, Sega Rally 2, Emergency Call Ambulance, Dirt Devils, Ski Champ, Star Wars Trilogy; any other
game with a wheel or joystick board in `Games.xml` gets the Daytona USA 2 set. With an XInput pad, Supermodel's own
`ForceFeedback` is switched on.

## Display options

| Option | Effect |
| --- | --- |
| Match the desktop resolution | `XResolution` / `YResolution` in `[ Global ]` set to the desktop's, full screen unless a game's section asks for a window. |
| Widescreen (hack) | `WideScreen = 1`: more of the 3D scene to the sides without stretching; the 2D stays 4:3 and objects may appear late at the edges. Gun games stay 4:3. Per game; off by default. |

## Notices

- **Daytona USA 2** may stop at "network board not present": press Test, open *Game Assignments*, set *Link ID* to
  *Single* and leave through *Exit*. The plugin shows this notice until the game's settings have been saved once.
- **L.A. Machineguns**: the crosshair does not move, although the test menu reads the gun (emulation issue).
- **Sega Bass Fishing**: with an XInput pad the reel keeps showing "Winding opposite!".
- Supermodel cannot open ROM paths that contain accented characters.
