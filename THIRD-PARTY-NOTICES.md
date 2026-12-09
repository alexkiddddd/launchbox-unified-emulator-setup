# Third-party notices

## SDL 3 (Simple DirectMedia Layer)

`src/GyroHelper/native/SDL3.dll` is an unmodified x64 build of SDL 3.4.12, redistributed under the zlib licence.
Source: <https://github.com/libsdl-org/SDL>.

```text
Simple DirectMedia Layer
Copyright (C) 1997-2026 Sam Lantinga <slouken@libsdl.org>

This software is provided 'as-is', without any express or implied
warranty.  In no event will the authors be held liable for any damages
arising from the use of this software.

Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it
freely, subject to the following restrictions:

1. The origin of this software must not be misrepresented; you must not
   claim that you wrote the original software. If you use this software
   in a product, an acknowledgment in the product documentation would be
   appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be
   misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.
```

## LaunchBox plugin API

The plugin is built against `Unbroken.LaunchBox.Plugins.dll`, which belongs to Unbroken Software and comes with
LaunchBox. It is **not** included in this repository; the build takes it from your own LaunchBox install.

## Reference material

No code from the projects below is included. The plugin reproduces facts about their file formats and behaviour so
that the files it writes are the ones those programs expect:

- **RetroBat** emulatorLauncher (Model 2 and Supermodel XInput layouts, Model 2 input-file layout).
- **Supermodel** (Model 3 drive-board and ski-board commands, input names, built-in shortcut keys).
- **FFB Arcade Plugin** (how Sega Rally 2, Emergency Call Ambulance and Dirt Devils force-feedback commands are read).
- **Dolphin** (default hotkeys on Windows, used when `Hotkeys.ini` does not exist yet; Triforce inputs).
- **PCSX2**, **Ryujinx**, **RetroArch** and **Flycast** (settings keys and pad naming).

All trademarks belong to their owners. This project is not affiliated with any of them.
