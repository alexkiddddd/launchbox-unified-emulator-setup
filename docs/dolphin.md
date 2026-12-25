# Dolphin (GameCube, Wii, Triforce)

Recognised by `Dolphin.exe`, wherever it is installed. No plugin settings file is needed.

## Which user folder

The plugin writes to the user folder Dolphin itself uses: `--user` / `-u` on the command line, else `User` beside
`Dolphin.exe` when it is portable (`portable.txt`), else `Documents\Dolphin Emulator` when it exists, else
`%AppData%\Dolphin Emulator`. Run Dolphin once on its own so the folder exists.

## Controls

- **GameCube pad** (`Config\GCPadNew.ini`, `[GCPad1]`) and **Wii Remote with Nunchuk** (`Config\WiimoteNew.ini`,
  `[Wiimote1]`) get RetroArch's layout by position, the XInput pad and the plugin's keyboard together.
- **Wii**: the right stick points at the screen, pressing it is Home, RB and RT shake the Wii Remote.
- **Switch-mode pads**: with no XInput pad, the pad is bound through Dolphin's own SDL3 under the exact name Dolphin
  gives it (the pad helper asks Dolphin's `SDL3.dll`). SDL buttons answer to the same names as XInput's, so the
  bindings are the same.
- Other ports and every other setting stay as they are.

### Triforce

Triforce arcade games run in Dolphin builds with Triforce support (mainline Dolphin since release 2603). Dolphin
detects a Triforce game by its boot ID and attaches the arcade baseboard by itself; the plugin does not change
`SIDevice`. It adds:

- **Coin** on Select, as in the other arcade emulators;
- **Test** and **Service** on keys **0** and **9**, as in Supermodel;
- **Start held alone for 2 seconds** presses Test, which opens the game's test menu (`DolphinTestHold`); in the menu, a
  short press of Start chooses and the right face button (Xbox B) is Service;
- D-pad movement where Dolphin's game adapter reads no stick (Virtua Striker 2002).

The game ID is read with `DolphinTool` beside Dolphin, because Triforce games are known by their boot ID rather than
the disc ID. The Triforce system software and the games are not part of this project: use your own copies.

#### First-time setup of some games

Some games stop at a check the real cabinet needed. You do this once per Dolphin installation, inside the game: Dolphin
keeps the result in its user folder, so it is asked again on a new installation. The plugin does not do it for you.

| Game | What it shows | What to do |
| --- | --- | --- |
| Mario Kart Arcade GP and GP 2 | Stops at the camera check ("CAMERA ERROR") | Open the test menu, then **SYSTEM MENU → ENTER GAME TEST → GAME OPTIONS → CAMERA**, and turn it off. |
| F-Zero AX | Steering calibration on start | Move the left stick all the way in every direction, press both triggers fully, then press Start. |
| F-Zero AX Monster Ride | "Searching cycraft": it looks for the cabinet's moving seat, which Dolphin does not emulate | Its test menu cannot turn this off. It needs a Gecko code that skips the seat check, not included here; after that, calibrate as in F-Zero AX. |
| Virtua Striker 4 and 4 Ver. 2006 | Lever calibration on start | Move the player 1 stick all the way in every direction, then press Start. |
| Virtua Striker 4 and 4 Ver. 2006 | "BOOT/FIRM VERSION DOES NOT FULFILL" | The Triforce system software is missing or too old for the game. |

Virtua Striker 2002 and Gekitou Pro Yakyuu need none of this.

To use the test menu: hold **Start** alone for 2 seconds (or press **0**), move with the right face button (or **9**) and
choose with a short press of Start (or **0**). The cursor often starts on EXIT, and some menus do not show it. The test
menu needs the Triforce system software (`segaboot.gcm`, in the `Triforce` folder of Dolphin's user folder); without it,
Dolphin says at each start that it could not open the file.

### Select hotkeys (`RetroBatHotkeys`)

Added to `Config\Hotkeys.ini` alongside your own hotkeys (a `Hotkeys.ini` that does not exist yet starts from
Dolphin's own defaults):

| Select + | Action | Select + | Action |
| --- | --- | --- | --- |
| South button | Pause | Start | Exit |
| West button | Save state | North button | Load state |
| D-pad up / down | State slot + / − | D-pad left / right | Speed − / + |
| R3 | Screenshot | L3 | Full screen |
| L1 | Eject disc | L2 | Change disc |

## Display options

| Option | Effect |
| --- | --- |
| Full screen | Start full screen. |
| Resolution matching the screen | Internal resolution that fits the screen (3× on 1080p, 4× on 1440p, 6× on 4K), or native. Per game. |
| VSync | Per game. |
| Stop without asking | No confirmation when stopping a game. |
| Widescreen (hack) | GameCube and Triforce games in 16:9: the game's own widescreen code from Dolphin's game settings when there is one, otherwise Dolphin's Widescreen Hack. Menus, text and videos can be stretched. Wii games choose for themselves. Per game; off by default. |
