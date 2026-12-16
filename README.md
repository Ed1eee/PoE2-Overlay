# [⬇ Download](https://github.com/Ed1eee/PoE2-Overlay/releases/latest)

Download **`PoE2Overlay.exe`** from the release page and start it. That one file is the whole app: nothing to install or unzip.

The app is not signed, so Windows may show "Windows protected your PC" the first time. Click **More info**, then **Run anyway**.

# PoE2 Overlay

Build guides, trade, videos and notes on top of **Path of Exile 2**, without leaving the game.

![The overlay with its start page, and the notes pulled out into their own window](docs/screenshot.png)

## Features

**Everything you look up, in one place**
- **Mobalytics**, **Maxroll**, **PoE2 Trade**, **PoE2DB**, **Google** and **YouTube**, each one click away
- **Notes** that save while you type
- **Ad blocker built in** (uBlock Origin Lite), active on every site

**Tabs, the way you want them**
- Open as many tabs as you like and drag them into your own order
- **Pull any tab out** into its own small window, for example a video that keeps playing next to your game
- Move and resize each pulled-out window and set its opacity
- **Ignore mouse:** clicks go straight through a pulled-out window to the game, so you never hit it by accident

**Made for playing**
- Shows only while you are in Path of Exile 2 and disappears when you switch to another program
- **Ctrl+Shift+G** shows and hides it
- A trade **live search** keeps running while the overlay is hidden
- Adjustable opacity

**Picks up where you left off**
- Tabs, scroll positions, notes, pulled-out windows and their settings all come back after a restart
- Can start together with Windows

**Light and careful**
- Hidden pages are paused, and unloaded after 10 minutes, so the game keeps your PC's power
- Websites cannot start downloads, open other programs, or use your camera, microphone or location
- The title bar always shows which site you are really on
- It does not read or change the game. It only checks which window is in front.

## How to use it

| Action | How |
| --- | --- |
| Show or hide the overlay | `Ctrl+Shift+G` while in the game |
| Open a site or the notes | `＋` |
| Reorder tabs | Drag a tab left or right |
| Pull a tab out | Drag it off the tab bar, or click `⧉` |
| Put it back | `⤶` in its title bar |
| Move or resize a pulled-out window | Drag its title, or any edge |
| Let clicks through to the game | Check **Ignore mouse**, then hide the tabs with `Ctrl+Shift+G` |
| Use that window again | Press `Ctrl+Shift+G` |
| Video in full screen, inside its window | YouTube's own full screen button |
| Opacity and starting with Windows | `⚙` |
| Close the app | Right-click its icon behind the arrow in the taskbar, then **Close** |

## Good to know

- Needs Windows 10 or 11 (64-bit). It uses Microsoft's WebView2, which is part of Windows 11 and of most Windows 10 PCs. If it is missing, the app says so and offers Microsoft's download page.
- Run the game in **windowed** or **borderless** mode. Overlays may not show over exclusive full screen.
- Your tabs, notes and website logins stay on your PC, in `%LOCALAPPDATA%\PoE2Overlay`. The app has no account and no server of its own. Notes are not encrypted.
- The ad blocker's filters are updated with new versions of the app.
- Google may refuse signing in to YouTube inside an app like this. Watching works without it.

## Feedback

Found a bug or have an idea? [Open an issue](https://github.com/Ed1eee/PoE2-Overlay/issues/new).

## Build from source

Needs only Windows; the C# compiler that ships with it is enough. In PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The finished app is `dist\PoE2Overlay.exe`.

| File | Content |
| --- | --- |
| `Overlay.cs` | The overlay: tabs, pages, notes, saving, following the game |
| `PopOut.cs` | Pulled-out windows and the tab bar |
| `build.ps1` | Builds the app and checks the address rules |
| `lib`, `ublock.zip` | Bundled parts, see below |

## Licences

PoE2 Overlay itself currently has no licence: you may look at the code here, but all rights are reserved. The bundled parts keep their own licences, see [THIRD-PARTY.md](THIRD-PARTY.md).

This is a fan project. It is not made, endorsed or supported by Grinding Gear Games or by any of the websites it opens. All names and logos belong to their owners.
