# Big Box navigation with SDL pads

Big Box and LaunchBox read XInput and DirectInput pads, but not every pad: a Switch-mode pad, for example, does
nothing in Big Box's menus. With `BigBoxSdlNavigation` on (and RetroArch's SDL fallback set up, see
[retroarch.md](retroarch.md)), the plugin starts the pad helper with Big Box and turns the SDL pad into the keyboard
keys Big Box is configured with.

- **D-pad and left stick** → arrow keys (directions repeat while held).
- **Select, Back, Page up, Page down** follow Big Box's own controller bindings (`InputBindings.xml`), and the
  keys set in `BigBoxSettings.xml`; Big Box defaults fill the gaps.
- On a Nintendo pad (Switch mode) those bindings go **by letter**: A selects and B goes back, as Big Box shows them, though A
  is on the right. With `BigBoxNintendoLetters` off they go by position: the bottom button selects. Games are not affected.
- Buttons fire once per press. Anything held when watching starts, or while Select is held for hotkeys, must be
  released first.
- **XInput pads are ignored**, because Big Box already reads them.
- In LaunchBox, the translation is only active during a game, while a LaunchBox window (the Pause Screen) is in front.

## Pause Screen during a game

LaunchBox and Big Box do not read SDL pads, so during a game the plugin watches **Select + east button** and sends the
frontend's **Game Pause** key (`KeyboardGamePause` in `Data\Settings.xml` and `Data\BigBoxSettings.xml`). Set that key
in the frontend's settings; an unused key such as F14 avoids clashing with the emulator. Without it the Pause Screen
does not open and the log says why.

The change takes effect the next time Big Box starts.
