# Changelog

All notable changes to this project. Dates are when the change was first used in a real LaunchBox install.

## [Unreleased]

## [1.5.0] — 2026-12-30

### RetroArch
- **Close RetroArch when an MS-DOS game ends** (DOSBox Pure): leaving the game from its own menu goes back to LaunchBox
  instead of leaving DOS's command line on the screen. For a zip whose
  `dosbox.conf` does not end with `exit`, a copy that does goes in the game's saves; the zip is not changed. New option on RetroArch's page, on by default.
- **Neo Geo games keep the normal buttons in FBNeo** (A B below, C D above) with the arcade-stick (Modern) option on, whose
  layout put A above B. The Per game tab can still choose Modern for one of them.

### Menus
- **A selects with a Nintendo (Switch-mode) pad** in the menus of Big Box and RetroArch, where the bottom button (B) used
  to select. New option on the General page, on by default. Games are not affected.

## [1.4.0] — 2026-12-25

### RetroArch
- **Arcade-stick buttons in FBNeo (Modern)**: the core's "Modern" layout for players 1 to 4, which puts the three punches
  and the three kicks of six-button games in two rows on an arcade stick. An option on RetroArch's page (off by
  default) for every game, and a Buttons column in its Per game tab to choose Modern or normal for one game. Written to
  the core's remap file before each game; a game with its own remap keeps it unless it is chosen in the table.

### Settings window
- Per-game tables: the choice columns are as wide as their text ("Default (Screen)" was cut), and the window opens wider.
- The arcade panel shows FBNeo's Modern buttons while that option is on, with a note of its own.

### Documentation
- Dolphin: what some Triforce games ask for the first time (camera off in Mario Kart Arcade GP, calibration in F-Zero AX
  and Virtua Striker 4), and how to use the test menu with a pad.

## [1.3.0] — 2026-12-24

### RetroArch
- Sega ST-V (Titan) games in Kronos: **Start held 2 s** opens the test menu (Test, key 0) and the right face button is
  Service (key 9), as in the other arcade emulators. The core has these buttons switched off by default, on L2 and R2.
  New option on RetroArch's page, on by default.
- MS-DOS zips in DOSBox Pure: the core reads the `dosbox.conf` inside the zip (as eXoDOS zips have) and starts the game
  instead of showing the list of programs. New option on RetroArch's page, on by default.
- **VSync** option, on by default, as the other emulators have. It also fixes tearing in DOSBox Pure on 60 Hz screens:
  DOS games run at 70 frames a second and RetroArch drops VSync for a game faster than the screen, so the core now gives
  60 there, with the game at its normal speed.
- MS-DOS games (DOSBox Pure, rust-dos): a tap of **Esc** goes to the game, which uses it for menus and to skip videos;
  Esc held 1.5 s closes the game. It closed RetroArch at once before.

### Gyro aiming (RetroArch, Model 2, Supermodel)
- A guard for pads that disconnect and reconnect during a light-gun game: the gyro is switched on again when its
  readings stop, and the left stick no longer takes over from a pad whose gyro is only slow to come back. The log says
  what happened. A precaution: the loss of gyro that was reported is in Eden itself (see STATUS.md).

### Arcade test menu (Model 2, Supermodel, Triforce, ST-V)
- Once Start held 2 s has opened the test menu, a **short press of Start** chooses in it, with no need to hold again. A coin
  (Select) or 30 seconds without using the menu gives Start and the right button back to the game.

### Settings window
- The options of each emulator are in titled groups, the same in all of them: Picture, Controller, and Starting and
  leaving games. General and Diagnostics have the same kind of titles.
- Buttons tab: the boxes are in two tidy columns beside the pad, each joined to its button by a dotted line of level and
  45-degree pieces that does not cross the others or go over another button. Buttons nothing presses have no box.
- Buttons tab: one general arcade panel with eight buttons instead of three (fighting, Neo Geo, Virtua Fighter), as a
  change there is for every arcade game; driving games keep their own drawing, which now shows the
  gears and view buttons (they were assigned, but drawn as unused). The light-gun drawing is gone: the arcade note says
  that the gyro aims and what fires, reloads and recentres.

## [1.2.1] — 2026-12-22

### Eden (Switch)
- Switch-mode and PlayStation pads work in Eden builds that read pads with SDL3 (development builds since May 2026):
  the plugin wrote the GUID and button numbers of the SDL2 builds, so Eden waited for a pad that was not there. It now
  looks in `eden.exe` for which one it is; SDL2 builds (such as 0.2.1) are written as before. The log says which.

## [1.2.0] — 2026-12-22

### Restore originals
- Each emulator's page has **Restore originals**: after listing the files and asking, it puts back the `.original`
  copies the plugin kept before its first change to each file, and pauses the emulator, so the plugin leaves it and
  its games alone until **Turn back on**. Refused while the emulator is open. A paused RetroArch gets an empty
  `--appendconfig` file, so the last game's pad does not stay.

### Settings window
- The settings window asks GitHub for the latest published version when it opens (**General → Check for updates** asks
  again). A newer one shows its notes and an install button there (checked against GitHub's SHA-256); it is
  installed when LaunchBox and Big Box close, all files or none, and the settings stay. Works for updates from this version on.
- RetroArch's page matches the other emulators': the video driver and PGXP are on **Default**, and the Picture tab is
  now **Per platform** (shader, 3D resolution and integer scaling), next to **Per game**.
- Shaders: "All cores" is now "All platforms", and "Don't change" says what applies instead: RetroArch's own, or the
  shader for all platforms by name. Taking back the shader for all platforms removes the preset the plugin wrote (or
  brings back the player's own `global.slangp`); before, it stayed on.
- Buttons tab: pointing at a box no longer resizes the pad, and a stick that moves the D-pad or the C buttons is
  named as a stick (Left stick / D-pad), not by its click (L3).
- The plugin's version, with the commit it was built from, shows in the window's title and on the Diagnostics page,
  and each game launch writes it to the log.
- **Buttons → Plugin shortcuts**: pick an emulator to see on your pad what the plugin adds there, built from the
  same tables it writes into each emulator: Select + Start held to close, Start held for the test menu and the right
  face button for Service (Model 2, Supermodel, Triforce), R3 for the light-gun sight, and the Select shortcuts
  (RetroArch, PCSX2, Dolphin, Supermodel), with a note when their switch is off. Click a button to see its own.
- **Buttons** redrawn: only the chosen console's pad (or arcade panel) is shown, with a box beside each button
  naming the button on your pad that presses it, joined by a line; a dashed box means no button of yours does.
  Select/Start sit in a row above the pad, the analogue sticks in a row below it. *Systems* (consoles and arcade
  panels in one list) and *Plugin shortcuts* are now two choices at the top instead of entries at the end of the
  console list, and the note lists your buttons the system does not use. Point at a box or a button to see both
  highlighted. *Plugin shortcuts* is now a plain list (buttons, then what they do), with no pad drawn.
- **Buttons: change a system's buttons.** Click a box, then press a button on your controller (read by the helper
  through SDL3, any pad): that console button moves to it and the one it had swaps over, so none is lost. Changed
  boxes turn orange; *Reset this system* puts the defaults back. Saved per system in `system-controls.json` and used
  by every game of the system from the next launch: RetroArch gets them in its pad file, PCSX2, Dolphin, Model 2 and
  Supermodel through the same changes as a game's own (which still win). Arcade panels share one set. Sticks, the
  d-pad and analogue pedals do not move.
- The boxes and the shortcut list use the names on your pad: B/A/Y/X, L/R/ZL/ZR and −/+ on a Switch-mode pad,
  ✕○□△ and L1/R1/L2/R2 on a PlayStation pad, Xbox names otherwise. Buttons still go by position.
- The Per game tables list a game under every emulator its platform lists, not only the platform's default: Model 2
  games launched from RetroArch by default now show in the Model 2 Emulator's table too.

### Arcade test menu
- Start held alone for 2 s opens the test menu in the Model 2 Emulator, Supermodel and Dolphin's Triforce games
  (it presses Test, key 0, once), as FBNeo's "Hold Start" does in RetroArch. XInput and Switch-mode pads; one switch
  per emulator, on by default.
- Once Start held has opened the test menu, the right face button (Xbox B) presses Service (key 9), as in RetroArch,
  so the pad moves between the menu's items and Start held picks one (Model 2 Emulator, Supermodel, Triforce). 30 s
  after the menu's last use the button is only the game's again.

### Model 2 Emulator
- "Find the Model 2 ROMs" no longer adds the game's folder when the emulator already finds the game in a listed
  folder or its own roms folder, so a second romset (FBNeo's, where LaunchBox points) can live beside the emulator's.
- Light-gun games: when the plugin sets its own sight, the emulator's sight (`DrawCross` in EMULATOR.INI) is turned
  off, so only one shows.
- Light-gun games with a pad without a gyro (an Xbox pad): the left stick moves the sight, as in RetroArch; RT fires
  and RB reloads (mouse buttons). R3 recentres and R3 + d-pad changes the speed, as with the gyro.
- The widescreen option's text says that, off, a 4:3 game's black bars come from the graphics card's scaling (keep the
  aspect ratio): the emulator's full screen always fills the display mode and draws no bars itself.

### Eden (Switch)
- Eden's full screen is borderless, at the desktop's resolution, when the full screen option is on. Full screen itself
  comes from `-f -g` on the emulator's command line in LaunchBox (tested on a second PC).
- New option **Switch mode**, docked by default and per game: Eden starts docked (the Switch's higher resolution) or
  handheld as chosen, even after Home + X or F10 switched the last game (handheld text looked blurrier in Breath of
  the Wild).

### RetroArch
- The Per platform tab sets the 3D resolution per platform for the Nintendo 64 (Mupen64Plus-Next, GLideN64 and
  ParaLLEl-RDP), PlayStation (SwanStation), PSP (PPSSPP), DS (DeSmuME), Flycast and FBNeo's Model 2 games:
  automatic (native under a shader, since CRT shaders draw one scanline per line of the game; the largest size that
  fits the screen without one), screen or native. It replaces the "3D resolution matching the screen" option.
- Integer scaling per platform (on, off, or RetroArch's own setting).
- A shader per game (RetroArch's Per game tab), over its platform's: for example a 480i preset for a
  high-resolution PlayStation game.
- The Per platform tab's table keeps its column names in place while its rows scroll. Shaders are shown by name; the full
  path is the tooltip. PGXP is on the Default tab.
- Emulator pages list only the platforms LaunchBox has, on one line.
- A chosen shader preset whose folder was renamed is found by its name (same subfolder when there are several);
  one gone for good counts as no choice (the core's own preset comes back, never another platform's), is
  logged, and shows as "(not found)" in the tables.
- PGXP on PlayStation (SwanStation), on by default: steady polygons and textures that no longer bend, also at the
  native resolution under a CRT shader.

## [1.1.0] — 2026-12-19

### Exit
- Back + Start (Select + Start) held for 1.5 seconds now closes the game in every emulator the plugin sets up:
  RetroArch, Dolphin, PCSX2, Supermodel, Model 2, Cemu, Ryujinx and Eden, so pressing both by accident never quits a
  game without saving. Esc still closes at once. The emulators' own immediate Select + Start exit chords are no longer
  written (earlier ones are removed; the player's own bindings stay), and the "Exit RetroArch without confirming"
  switch is gone.

### RetroArch on a new install
- RetroArch works with no manual setup: settings that name no emulator (a new install) apply to any RetroArch, and
  at LaunchBox / Big Box startup the plugin adds `--appendconfig` for its pad settings to RetroArch's command lines
  (the emulator's, each platform's and a game's own; an older path of the file is replaced). While the controller
  part is off, RetroArch gets an empty overlay instead of the last game's pad.
- A game's own command line (another core, say) is now used to find the core.
- Big Box navigation with SDL pads also works without a chosen emulator (any RetroArch).

### Model 2
- Full screen works on a fresh Model 2 Emulator: the plugin also sets `FullMode=4` (the Video menu's "Custom (Set
  in .ini)"), so the emulator uses the size the plugin writes. A fresh EMULATOR.INI has `FullMode=0` (640x480), and
  the emulator closed at once on a 1920x1080 monitor.

### Eden (Switch) — new
- Player 1 on the pad by position: Switch-mode and other HIDAPI pads with Eden's own button order, other pads through
  SDL's mapping; motion (gyro) on. With no pad, the keyboard from the RetroArch keyboard binds. Game control changes
  are followed. Display: resolution for the screen and stop without asking. Esc or Back + Start held closes Eden.
- The pad helper's `--sdl-pads` prints SDL's gamepad mapping as a fourth column.

### Settings window
- New layout, like LaunchBox's own options: a list on the left (General, one page per emulator LaunchBox has,
  Controller, Diagnostics) instead of tabs inside tabs. Each emulator's page shows the platforms it runs and
  whether it is set up; the *Per game* list has a Platform column.
- RetroArch has its own page, with the two RetroArch options that were on the main page.
- "Match the desktop resolution" became one option per emulator (Model 2, Supermodel, RetroArch's Flycast core);
  existing settings keep their choice.
- The Tools menu entry has an icon.
- RetroArch's page has a Picture tab: the video driver (Vulkan, Direct3D 11/12, OpenGL) and a shader preset per
  LaunchBox platform (shader packs such as RetroCrisis are made for one system), picked from the presets in
  RetroArch's own shader folder. Before each game the platform's shader is written as its core's preset, so
  platforms sharing a core can differ; a core preset the user had is kept aside and comes back for platforms
  without a choice. Nothing changes until a choice is made.
- New RetroArch option to turn off FBNeo's "Allow patched romsets" (off by default).
- New RetroArch option, on by default: the left stick also works the d-pad in games that only read the d-pad
  (SNES, Mega Drive...). It sets "Analog to Digital Type" to "Left Analog" for players 1-4 in retroarch.cfg and
  in the game's remap file; cores that read the stick themselves keep it.
- Sega Model 2 games in RetroArch's FBNeo core are drawn at the screen's size (the game's "Resolution" DIP switch),
  with the option that already did this for Flycast.
- The Model 2 Emulator's page names the games that have no widescreen script in the emulator's scripts folder.
- New Model 2 Emulator option, on by default: VSync (`ForceSync=1`). A fresh install has it off, and the games
  juddered as if at 30 frames a second.
- Gyro aiming has its own switch on the Model 2 and Supermodel pages too (on by default), beside RetroArch's.
- Game notices and known problems are shown on the page of the emulator they are about; Diagnostics keeps the
  ones of no emulator.
- The main page's option texts were rewritten in all six languages to say plainly what each option does.
- The status tab shows the emulators the plugin recognises by itself (PCSX2, Dolphin, Ryujinx, Eden, Cemu) as set up,
  instead of "not set up".

### Cemu (Wii U) — new
- The Wii U GamePad is set on the first XInput pad, or on a Switch-mode pad through SDL with motion (gyro) on.
  With no pad, the keyboard is mapped to the GamePad from the RetroArch keyboard binds. Buttons go by position and
  follow the plugin's button remaps; the profile's other settings are kept.
- Display: fullscreen, V-Sync and a "sharp" option. Sharp picks, in the game's resolution graphic pack, the largest
  16:9 preset that fits the screen; native keeps 720p.
- On a clean Cemu with no graphic packs, the official set is downloaded once from
  github.com/cemu-project/cemu_graphic_packs before the first launch.
- Esc or Back + Start closes Cemu. Back + Start also works on Switch-mode pads (Cemu and Ryujinx): the pad helper's new
  `--exit-pad` mode reads them through SDL3 while the emulator runs.
- Switch-mode pads are named with the GUID Cemu's SDL2 gives them: SDL2 puts every HIDAPI pad on the USB bus,
  where SDL3 reports Bluetooth.
- Nintendo pads on SDL (Switch mode) get A/B and X/Y swapped in Cemu's profile: Cemu's SDL2 names their face
  buttons by label, so without the swap A and B were reversed.
- Resolution presets are also found in packs not named "Resolution" that have a Resolution category (Breath of the
  Wild's "Graphics" pack, Mario Kart 8, Splatoon, Xenoblade Chronicles X and about 30 more).
- The Back + Start helper waits 10 s after the emulator starts before opening the pad: opening a Switch-mode pad
  while the emulator opened it too left the emulator's left stick reading off centre (the player walked left).

## [1.0.1] — 2026-12-09

### Display
- Dolphin and PCSX2 widescreen options are now labelled "Widescreen (hack)" in every language, and their details
  say menus, text and videos can be stretched (PCSX2 wrongly said "without stretching").

### Settings window
- "Find the Model 2 ROMs" moved from the *All emulators* page to the Model 2 Emulator page (same key and default).

## [1.0.0] — 2026-12-09 — first public version

### Controllers
- One position-based layout (RetroArch's RetroPad) for RetroArch, Dolphin, PCSX2, Model 2 Emulator, Supermodel and
  Ryujinx; the same keyboard scheme for every non-RetroArch emulator.
- XInput pads by lowest occupied slot; Switch-mode and other HID pads through SDL (RetroArch's SDL2, Dolphin's and
  Ryujinx's SDL3, or the plugin's SDL3 pad helper turning the pad into keys for Model 2 and Supermodel).
- Select-button hotkeys for RetroArch, Dolphin, PCSX2 and Supermodel.
- Gyro aiming for light-gun games in RetroArch, Model 2 and Supermodel (and Star Wars Trilogy's stick), with
  per-game speed and in-game centre/speed controls.
- Rumble from Model 3 force-feedback commands (Daytona USA 2, Scud Race, Le Mans 24, Sega Rally 2, Emergency Call
  Ambulance, Dirt Devils, Ski Champ, Star Wars Trilogy).
- Analog steering, levers and reels through the mouse in Supermodel for pads that are not XInput.
- Triforce games in Dolphin: coin, test and service; D-pad movement where the game reads no stick.
- Big Box menu and Pause Screen navigation with SDL pads.

### Display
- Desktop resolution for Model 2, Supermodel and Flycast; screen-fitting resolution for Dolphin, PCSX2 and Ryujinx.
- Widescreen options: Dolphin (game codes or hack), PCSX2 (patches), Model 2 (LUA scripts), Supermodel (hack); gun
  games stay 4:3.
- Full screen, VSync and quiet-exit options; per-game overrides.
- Model 2 ROM folder discovery.

### Settings window
- Tools menu window with Emulators, Features, Aim speeds, Buttons, Game controls, Keyboard and Status tabs, in
  English, Portuguese, Spanish, French, German and Italian.
- Known-problem notices per game.

### History
- 2026-11: started as *Controller Manager* (RetroArch, then PCSX2 and Dolphin from EmulationStation profiles).
- 2026-12-01: SDL3 moved into a separate helper process after in-process SDL hung Big Box.
- 2026-12-04: merged with the *Unified Display* plugin and renamed *Unified Emulator Setup*; old settings files are
  renamed automatically.
