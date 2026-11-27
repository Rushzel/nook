# Nook

[![Latest release](https://img.shields.io/github/v/release/Rushzel/nook)](https://github.com/Rushzel/nook/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/Rushzel/nook/build.yml?branch=main)](https://github.com/Rushzel/nook/actions)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
[![AGPL-3.0 license](https://img.shields.io/github/license/Rushzel/nook)](LICENSE)

Three small taskbar icons in one app: switch your screen resolution, keep the PC awake, and see your WLmouse battery. One window holds every setting, including the mouse's own DPI, polling rate and sensor settings.

<p align="center"><img src="docs/mouse.png" width="720" alt="The Nook window on the Mouse page, showing the battery level and the DPI presets"></p>

Nook started as three separate apps: Resolution Switch, Mouse Nudge and Mouse Battery. Each did one job well, but three apps meant three things to install and update, three right-click menus, and no place to change their settings without editing a text file. Nook keeps the three icons exactly as they were and adds one window behind them.

**[Download Nook.exe](https://github.com/Rushzel/nook/releases/latest/download/Nook.exe)**

## Get it

1. Download `Nook.exe` from the [latest release](https://github.com/Rushzel/nook/releases/latest).
2. Put it in its own folder, like `%LOCALAPPDATA%\Programs\Nook`, and run it.
3. It isn't signed, so SmartScreen will warn you. Click **More info**, then **Run anyway**. Or build it yourself, see below.

It needs .NET Framework 4.8, which Windows 10 (1903 and later) and Windows 11 already have. If you used Resolution Switch, Nook picks up your modes on its first start and leaves the old file alone.

## The three icons

| Icon | Left-click | Hover |
|---|---|---|
| Display | Goes to the next mode in your list, then back to the first | The current mode and refresh rate |
| Cup | Turns stay awake on or off. The cup gains steam while it's on | Whether it's on |
| Battery | Opens Nook on the Mouse page | The battery level and whether it's charging |

Right-click any of them for **Open Nook** and **Exit**. Each icon can be hidden from the General page. With all three hidden, start Nook again to open its window.

The icons are drawn the way Windows draws its own: white on a dark taskbar, black on a light one, and they switch when you change the theme.

## The window

- **Display**: your list of modes. Pick one to switch to it, add, edit, reorder or delete modes. Each mode is a resolution, an optional refresh rate, and whether to stretch it to fill the screen. Changing resolution never drops your refresh rate to 60 Hz.
- **Stay awake**: how often the mouse is nudged, whether the screens black out after a while (good for OLED screens), and whether the cup starts on.
- **Mouse**: battery, DPI presets you can type or slide, polling rate, lift-off distance, click debounce, Motion Sync, high-speed and turbo modes, sensor angle, angle snapping, ripple control, sleep time and button combinations. Only what your mouse supports is shown.
- **General**: start with Windows, which icons to show, and a check for a newer version.

<p align="center"><img src="docs/stay-awake.png" width="720" alt="The Nook window on the Stay awake page"></p>

## Why it works the way it does

- **One app, same icons.** People already knew what each icon did, so the icons and their left-clicks stay the same. Everything new lives in the window, one right-click away.
- **Mouse changes are checked.** Every change is sent to the mouse, then read back. If the mouse kept something else, Nook says so instead of showing a value that isn't true.
- **A sleeping mouse keeps its changes.** WLmouse mice sleep after a while and stop answering. A change made then waits and is sent when the mouse wakes, and the battery icon keeps the last level rather than going blank.
- **Settings live in the mouse.** Nook doesn't keep its own copy of mouse settings, so they still apply on another PC or with another app.
- **Plain text settings.** Nook's own settings are in `%APPDATA%\Nook\settings.txt` and modes in `modes.txt` next to it, so they can be read and fixed by hand.

## Supported mice

WLmouse mice on their receiver or cable that OpenMouse supports: Beast X, Beast X Pro, Beast X Max, Beast Mini, Beast Mini Pro, Beast Miao, Beast G, Huan, Strider, Ying and Sword X. The Beast X 4K uses a different protocol and isn't supported yet. Other mice show "No WLmouse found" on the Mouse page; the display and stay awake icons still work.

## Limits

- Primary display only. It can only use resolutions your driver lists, and on some monitors stretch only works once scaling is set to the GPU in your graphics control panel.
- Stay awake moves the mouse 1 pixel and back. A game that reads raw mouse input may see that.
- The black out covers every screen but doesn't turn them off.

## Build it yourself

Run `build.ps1` in PowerShell. It uses the C# compiler that comes with .NET Framework 4.8, so there's nothing to install, then runs the self-test:

```powershell
.\build.ps1
```

Other commands:

- `Nook.exe --self-test` checks mode parsing, idle timing and every mouse command against recorded replies, without touching your screen or mouse.
- `Nook.exe --check` asks Windows whether each mode would apply, without changing anything.
- `Nook.exe --read` prints every setting it can read from the mouse, without changing anything.

## Credits

- Mouse settings are ported from [OpenMouse](https://github.com/OpenMouse-Project/mouse-protocol)'s WLmouse driver (AGPL-3.0-or-later).
- The battery reading started from [HaloBattery](https://github.com/HeyOkay/HaloBattery) (MIT).

## License

[AGPL-3.0](LICENSE), because the mouse code is ported from OpenMouse.
