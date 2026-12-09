# How it works

## When the plugin runs

The plugin implements LaunchBox's `IGameLaunchingPlugin`. Just **before** a game launches (from LaunchBox or Big Box)
it looks at the emulator's executable, finds which emulator it is, checks which pads are connected, and rewrites that
emulator's input and display settings. The emulator then starts and reads those files as usual.

If anything goes wrong (a file is locked, a setting file is malformed), the plugin writes the reason to its log and
lets the game launch anyway.

## One layout, by physical position

RetroArch's **RetroPad** is the common language. For every emulator that is not RetroArch, each control is given the
RetroPad input RetroArch would put it on, then that input's pad button and keyboard key. So:

- The **bottom face button** is the same button in every emulator, whatever letter it has. A Nintendo-layout pad
  (B at the bottom) and an Xbox pad (A at the bottom) behave the same.
- **Arcade games** (Model 2, Model 3, Triforce) use RetroArch's arcade layouts: Select inserts a coin, Start is start.
  Driving games steer with the left stick and use **RT to accelerate and LT to brake**, analog where the emulator
  allows it.
- **Per-game changes** are possible for non-RetroArch emulators in the settings window (*Game controls*), like a
  RetroArch remap. RetroArch games are changed in RetroArch itself (*Quick Menu → Controls*).

## Which pad is used

- **XInput first.** Player 1 is the lowest occupied XInput slot (0–3). If no pad is connected when the game starts,
  the emulator is still set up on slot 0, so a pad connected later works.
- **SDL for the rest.** Pads that are not XInput (Switch Pro, Joy-Con, 8BitDo in Switch mode, and other HID pads) are
  identified through SDL:
  - RetroArch uses its own SDL2 driver (the plugin reads the pad through RetroArch's `SDL2.dll`).
  - Dolphin and Ryujinx ship SDL3; the helper asks *their* `SDL3.dll` for the pad's name and GUID, so the name written
    to the config matches exactly what the emulator sees.
  - Model 2 and Supermodel read only XInput, so the helper reads the pad through SDL3 and **presses the keyboard keys**
    for the game (and moves the mouse for analog steering or gyro aiming).

## The keyboard scheme

All non-RetroArch emulators get the same keyboard keys, in every game, so a game can always be played on the
keyboard and so the pad helper can drive emulators that do not read the pad. Where RetroArch has a default key for
player 1, it is that key:

| RetroPad | Key | RetroPad | Key |
| --- | --- | --- | --- |
| B / A / Y / X | Z / X / A / S | L / R | Q / W |
| L2 / R2 | E / R | Select (coin) | Right Shift |
| Start | Enter | D-pad and left stick | Arrows |
| Right stick | I / J / K / L | Analog triggers as pedals | Up / Down |
| Service / Test (arcade) | 9 / 0 | | |

The *Keyboard* tab of the settings window changes these; only the differences are stored, in `keyboard.json`.

## The pad helper (SDL3)

`UnifiedEmulatorSetup.PadHelper.exe` is a separate process that loads `SDL3.dll`. SDL is kept **out of the
LaunchBox/Big Box process on purpose**: loading SDL inside the frontend caused Big Box to hang after games. The helper:

- lists pads for the settings window (*Detect controllers*) and for emulators that name pads by SDL GUID;
- reads the **gyro** for light-gun aiming (relative mouse movement, with drift compensation while the pad is still);
- turns a Switch-mode pad into **keyboard keys and mouse movement** for Model 2 and Supermodel;
- plays **rumble** from Supermodel's force-feedback output;
- shows small **on-screen notices** (gyro speed, crosshair centred);
- navigates **Big Box** with SDL pads (see [bigbox.md](bigbox.md)).

It starts with a game and exits when the emulator process ends.

## How files are changed

- Only the keys the plugin manages are written. Every other line, comment and the file's line endings stay.
- The first time the plugin changes a file, the file as it was is kept once beside it as **`<name>.original`**.
- Writes go to a temporary file first and then replace the target, so a crash cannot leave a half-written file.
- Folders reached through a symbolic link or junction are left alone.
- The plugin never creates an emulator's main settings file from nothing: run each emulator once on its own first.

## Older device-specific mode

Before the position-based layout, the plugin rendered RetroArch/Dolphin/PCSX2 bindings from an EmulationStation
`es_input.cfg` for one named pad (`DeviceGuid`, `DeviceName`, `JoypadIndex`). That mode still exists for files that
set `"GenericXInput": false`, and `tools/Generate` renders such a RetroArch config from the command line. See
`dev-notes-pt/` for the original notes.
