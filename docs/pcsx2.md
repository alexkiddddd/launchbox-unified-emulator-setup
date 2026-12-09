# PCSX2

Recognised by `pcsx2-qt.exe`, wherever it is installed. No plugin settings file is needed.

## Which settings file

`inis\PCSX2.ini` in the folder PCSX2 uses: beside the executable when it is portable (`portable.ini` or
`portable.txt`), otherwise `Documents\PCSX2`. Nothing happens until PCSX2 has created that file, so run PCSX2 once on
its own (and set up your BIOS there; it is not part of this project).

## Controls

- Player 1 (`[Pad1]`) is a DualShock 2 with RetroArch's layout by position, the XInput pad and the plugin's keyboard
  together. The XInput input source is switched on.
- **Esc** always ends the game.
- Your own hotkeys stay; the plugin's pad chords are added once.

### Select hotkeys (`RetroBatHotkeys`)

| Select + | Action | Select + | Action |
| --- | --- | --- | --- |
| South button | Pause menu | Start | Shut down |
| West button | Save state | North button | Load state |
| D-pad up / down | State slot + / − | D-pad left | Slow motion |
| D-pad right | Turbo (hold) | R3 | Screenshot |
| L3 | Pause | | |

## Display options

| Option | Effect |
| --- | --- |
| Full screen | Start full screen. |
| Resolution matching the screen | Upscale that fits the screen, or native. Per game. |
| VSync | Per game. |
| Stop without asking | No confirmation when the game is stopped (otherwise PCSX2's dialog needs a keyboard or mouse). |
| Widescreen (hack) | Games with a PCSX2 widescreen patch are drawn in 16:9; the others stay 4:3. The patches widen the 3D scene, but menus, text and videos can be stretched. Per game; off by default. |
