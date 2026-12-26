# RetroArch

RetroArch is the reference layout, so the plugin changes as little as possible: it picks **which pad is player 1**,
adds optional hotkeys and handles light-gun games. Your cores, remaps and per-game settings stay yours.

## Setup

1. In LaunchBox, edit the RetroArch emulator and add to its command-line parameters:

   ```text
   --appendconfig "<LaunchBox>\Plugins\UnifiedEmulatorSetup\unified-emulator-setup.input.cfg"
   ```

2. Create `unified-emulator-setup.json` in the plugin folder with `"Enabled": true`, `"GenericXInput": true` and
   `"EmulatorId"` set to that emulator's ID from `Data\Emulators.xml` (see [settings.md](settings.md)).

Before each launch the plugin rewrites `unified-emulator-setup.input.cfg`; RetroArch reads it on top of
`retroarch.cfg`. Removing the `--appendconfig` argument turns the plugin off for RetroArch.

## What the generated config does

- **Player 1's pad**: the lowest occupied XInput slot, on the `xinput` driver.
- **SDL2 fallback** (`RetroArchSdlFallback`): with no XInput pad, the pad RetroArch's own SDL2 sees (Switch mode and
  other HID pads), on the `sdl2` driver, with the Nintendo face-button layout matched by position.
- **A is OK in RetroArch's menu with a Nintendo pad** (`MenuNintendoLetters`): `menu_swap_ok_cancel_buttons` is set to `false`
  for that game. RetroArch saves it on exit, so the next game with another pad gets the player's own value back.
- **Select hotkeys** (`RetroBatHotkeys`), Select held as the hotkey-enable button:

  | Select + | Action | Select + | Action |
  | --- | --- | --- | --- |
  | Start | Exit | South button | Menu |
  | West button | Save state | North button | Load state |
  | D-pad up / down | State slot + / − | D-pad left / right | Rewind / fast-forward (hold) |
  | L3 | Pause | R3 | Screenshot |
  | L1 | Disk eject | L2 / R2 | Previous / next disk |
  | R1 | AI service | | |

- **Direct exit** (`RetroArchDirectExit`): Select + Start exits on the first press.
- **Coin on Select release** (`RetroArchCoinOnSelectRelease`, XInput only): tapping Select alone sends F13, for arcade
  cores where Select must stay a hotkey button. Pressing another button while Select is held cancels the coin.

## Light-gun games with the gyro

When a game's RetroArch remap sets a port's **Device Type** to a light gun (*Quick Menu → Controls*), and the pad is
an SDL pad with a gyro, the plugin:

- binds that port's gun to the pad (trigger, reload and the other gun buttons on the pad);
- starts the pad helper, which moves the mouse from the gyro, so the crosshair follows the pad;
- turns RetroArch's menu mouse off during the game.

In game: **R3** centres the crosshair; **R3 + D-pad up/down** changes that game's speed in 15 % steps, shown on screen
and remembered per game (the *Aim speeds* tab sets the default and per-game values).

Because RetroArch saves its running settings on exit, every launch puts RetroArch's defaults back on the ports that
are not the gun port, so a gun game's bindings do not leak into other games.

## Flycast resolution

With **Match the desktop resolution** on, games launched with the Flycast core get the sharpest 4:3 internal
resolution that fits the main screen (for example 2880×2160 on a 4K screen, 1440×1080 on 1080p), in Flycast's core
options (`config\Flycast\Flycast.opt`, or the shared options file when `global_core_options` is on).
