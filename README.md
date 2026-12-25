# rcmd for Windows

Hold right Alt and press a letter to focus an app, or launch it if it isn't running.
The Windows version of [rcmd-kde](https://github.com/andriyor/rcmd-kde), with the same rules.

https://github.com/user-attachments/assets/6611e77c-57e7-4e14-bcbb-7f7c1d1ddd69

![Overlay with app letters](https://github.com/user-attachments/assets/0fb0458e-3c38-44cb-8907-fd2778f4309a)

- **Automatic letters:** every running app gets the first letter of its program name: `chrome.exe` is C, and Edge is M,
  because its program is `msedge.exe`. Apps with the same letter take turns, starting with the assigned one.
- **Assign a letter:** right Alt + Shift + letter (or right Alt + right Ctrl + letter) gives it to the focused app;
  again removes it. Assigned apps are launched if they aren't running.
- **Press again when focused:** next window with the same letter, or hide if there is only one. Can be changed for
  everything or for one letter: next window, next app, hide or do nothing.
- **Hold right Alt:** shows all apps with their letters.
- **Tray icon:** click it for the app list and letters, right-click to pause, open the settings or exit.

Letters are physical keys, so they work in any layout. Right Alt + U is left alone, for typing `ґ` in the Ukrainian
layout. Other right Alt + letter characters are not available while rcmd runs; the settings can leave more letters alone,
or use right Win instead. Pressed alone, right Win still opens Start.

## App list and settings

<img src="https://github.com/user-attachments/assets/2ce3f778-6fc6-422e-a194-6e0c879f7147" alt="App list, opened from the tray icon" width="280">

<img src="https://github.com/user-attachments/assets/adb65460-6284-4465-8821-3c68f0e254c7" alt="Settings: General" width="500">

<img src="https://github.com/user-attachments/assets/8686f98e-fbd6-442a-91ec-e9bac7f7793e" alt="Settings: Apps" width="500">

## Download

Get `rcmd.exe` from the [latest release](https://github.com/andriyor/rcmd-windows/releases/latest) and run it: nothing to
install, for 64-bit Windows 10 and 11. Put it in a folder where it can stay before turning on "Start rcmd with Windows" in
the settings.

Windows may warn that it protected your PC, because the file is not signed: choose More info > Run anyway.

## Build and run

Needs Windows 10 or 11 (64-bit) and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet build src -c Release
    src\bin\Release\net10.0-windows\rcmd.exe

To get a single `dist\rcmd.exe` that also runs on PCs without .NET (about 70 MB):

    dotnet publish src -p:PublishProfile=SingleFile

Settings are in `%APPDATA%\rcmd\settings.json`; another file can be given as an argument. If a window ever fails to come
forward, `settings.log` next to it says when and which. rcmd sees every key, as any program with such shortcuts must, but
only looks for its own: nothing typed is stored or sent.

## How it works

| In `src` | Does |
|---|---|
| `Core` | The letter and switching rules, the settings, and which keys are ours. Nothing specific to Windows, so it can be tested |
| `Platform` | Catches the keys, on a thread of its own; finds, focuses and hides windows; lists installed apps |
| `UI` | Tray icon and its list, overlay, settings window |
| `Controller.cs` | Ties them together |

`src/rcmd.ico` is drawn by `tools/make-icon.ps1`, from the same sign as rcmd-kde's icon.

## Todo

Enhancements, most useful first. Those marked * are planned for [rcmd-kde](https://github.com/andriyor/rcmd-kde#todo) too.

- [ ] Search while holding right Alt: keep typing to narrow down, so Z, E, D goes straight to Zed instead of Zen *
- [ ] Go to windows on other virtual desktops, instead of launching the app again
- [ ] Give web apps installed from a browser their own letter
- [ ] Pick an app in the overlay with a number or Tab *
- [ ] Right Alt + `` ` `` cycles the current app's windows, whatever its letter is set to; Shift goes backwards *
- [ ] Right Alt + `-` hides apps, right Alt + `=` opens the app list *
- [ ] Filter field and window counts in the app list *
- [ ] Single App Mode: hide all other apps when switching *

Project:

- [ ] Test with several monitors, in dark mode, and after sleep and unlocking
- [ ] Build and test on GitHub Actions, and make releases from there
- [ ] Publish to winget
- [ ] Sign `rcmd.exe`, so Windows shows no warning

## Technical decisions

- **Right Alt is never blocked, only the letters pressed with it.** AltGr characters and other shortcuts keep working, and
  the key cannot get stuck.
- **Right Win is blocked,** or right Win + L would lock the PC. Other shortcuts with it are passed on as left Win.
- **The keyboard hook has a thread of its own,** so a busy window of rcmd never slows down typing.
- **rcmd keeps its own order of recently used windows.** The order Windows gives puts always-on-top windows first, and
  then apps with the same letter would not take turns.
- **An empty mouse event is sent before each switch.** Windows only lets the program behind the latest input change the
  focus; without it, the taskbar button may just flash.
- **Automatic letters come from the program's file name,** not its title, so they are the same in every language.
- **The rules are shared with rcmd-kde:** both versions run the same `switching.json`, so they behave alike.
- **The download has .NET inside.** That makes it about 70 MB, but there is nothing else to install.

## Known limits

- Doesn't work while an administrator window is focused, unless it also runs as administrator.
- Windows on other virtual desktops are ignored, so an assigned app there is launched again.
- Web apps installed from a browser count as that browser.
- There is no "show all windows of the app" action, because Windows has no such view.

## Tests

    dotnet run --project tests\Rcmd.Tests
    AutoHotkey64.exe /ErrorStdOut tests\desktop.ahk src\bin\Release\net10.0-windows\rcmd.exe | more

The first runs the rules, keys and settings. `tests/switching.json` is a copy: rcmd-kde owns it, so change it there first.
The second needs [AutoHotkey v2](https://www.autohotkey.com/) and presses real keys on throwaway windows: exit rcmd first and
don't touch the keyboard for 20 seconds.

## The prototype

`prototype` is the AutoHotkey version this grew from, with the same rules but no overlay or settings window. Open
`prototype\rcmd.ahk` to run it; its settings are in `rcmd.ini` next to it. Run only one of the two at a time.
