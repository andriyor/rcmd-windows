# rcmd for Windows

Hold right Alt and press a letter to focus an app, or launch it if it isn't running.
The Windows version of [rcmd-kde](https://github.com/andriyor/rcmd-kde), with the same rules.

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

## Build and run

Needs Windows 10 or 11 (64-bit) and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet build src -c Release
    src\bin\Release\net10.0-windows\rcmd.exe

Settings are in `%APPDATA%\rcmd\settings.json`; another file can be given as an argument. If a window ever fails to come
forward, `settings.log` next to it says when and which. rcmd sees every key, as any program with such shortcuts must, but
only looks for its own: nothing typed is stored or sent.

## How it works

| File in `src` | Does |
|---|---|
| `KeyboardHook.cs`, `KeyTracker.cs` | Catches the keys on a thread of its own; decides which are ours |
| `Engine.cs` | The letter and switching rules, without anything specific to Windows |
| `Desktop.cs` | Finds, focuses and hides windows |
| `Controller.cs` | Ties them together and saves the settings |
| `Popup`, `Overlay`, `SettingsWindow`, `TrayIcon` | What you see |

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

`rcmd.ahk` and `lib` are the AutoHotkey prototype this grew from, with the same rules but no overlay or settings window.
Its settings are in `rcmd.ini`. Run only one of the two at a time.
