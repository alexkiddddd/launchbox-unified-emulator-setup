# Ryujinx (Nintendo Switch)

Recognised by `Ryujinx.exe`, wherever it is installed. No plugin settings file is needed;
`unified-emulator-setup.ryujinx.json` with `{ "Enabled": false }` turns it off. Tested with Ryujinx 1.4 (Ryubing).

## Which settings file

`Config.json` in `portable` beside Ryujinx when that folder exists, otherwise `%AppData%\Ryujinx`. Only player 1's
entries change; other players and settings stay. Firmware and keys are not part of this project.

## Controls

- Ryujinx names a pad by its SDL3 GUID (with its own byte order and the CRC zeroed), which only SDL knows. The pad
  helper loads **Ryujinx's own `SDL3.dll`** to list the pads, so the name written is exactly what Ryujinx expects.
  Identical pads are numbered in SDL's order, as Ryujinx does.
- Player 1 gets the XInput pad's slot when there is one, otherwise the first pad, with RetroArch's layout by position
  and *Game controls* changes.
- **Pad and keyboard together** through Ryujinx's dynamic input swap: the keyboard keys come from a keyboard profile
  the plugin writes (`profiles\keyboard\UnifiedEmulatorSetup.json`). Without a pad, player 1 is the keyboard alone.
- **Esc**, or **Select + Start** held for 1.5 seconds, closes the emulator.

## Display options

| Option | Effect |
| --- | --- |
| Full screen | Start full screen, without Ryujinx's console window. |
| Resolution matching the screen | Resolution scale = screen height / 1080 (2× on 4K; a docked Switch is already 1080p), or native. Per game. |
| Stop without asking | No "are you sure" on exit. |
