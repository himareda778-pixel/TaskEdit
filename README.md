# Task Edit

A taskbar of your own for Windows 10: one centred bar with the Windows button, search, pinned apps and
the apps that are open right now, and a separate capsule on the right with live indicators.

This is version 1.0.0. The whole program is in this repository: the source, the tests, the build script
and the installer. Nothing is compiled anywhere else.

## Install

Download `TaskEdit-Setup-1.0.0.exe` from Releases and run it. It installs into
`%LOCALAPPDATA%\Programs\TaskEdit`, needs no administrator password, and adds an entry to
Settings > Apps so it can be removed the normal way.

The installer:
- asks the app to put the Windows taskbar back before it replaces any file;
- writes the Start menu shortcut with the AppUserModelID the shell needs to recognise the app;
- can turn on "start with Windows" for you;
- **keeps your settings and logs when you uninstall**, unless you tick "also delete my settings and logs".

A portable ZIP is attached to the same release. Unzip it anywhere and run `TaskEdit.exe`.
`Restore-Taskbar.bat` sits next to it and brings the real taskbar back if anything ever goes wrong.

## What is on the bar

The bar has two layouts. **Dock** (the default): one centre section and one section on the right.
**Split**: the centre section is centred on the screen, a separate piece on the right is sized to the
clock, and the space between them is empty. Choose it in Settings > Elements.

| Part | What it does | How |
| --- | --- | --- |
| Windows button | opens the Start menu | the Win key is sent with `SendInput`; Windows has no supported call to open Start |
| Search | opens the search box | `SendInput` Win+S |
| Pinned apps | the shortcuts Windows keeps in the TaskBar pinned folder, plus anything you pin from the bar's right-click menu | `ShellExecute` on the shortcut |
| Open apps | one button per open window, with its real icon | `EnumWindows`, `WM_GETICON`, `SetForegroundWindow` |
| Network | connected or not | `NetworkInterface.GetAllNetworkInterfaces` |
| Volume | level and mute | `waveOutGetVolume` |
| Notifications | opens the Action Center | `SendInput` Win+A |
| Tray settings | opens the Windows page where tray icons are chosen | `ms-settings:taskbar` |
| Clock | the time, in the right piece; its width is measured from the real font | GDI+ text, measured with `MeasureString` |

Right-click the bar for settings, pinning, the self-test, "bring back the Windows taskbar", and exit.

## The one thing Windows will not let any program do

Other programs' tray icons cannot be moved into another program's window. The notification area belongs
to Explorer. Any app that claims to "move the tray icons into my bar" is either reparenting Explorer's
own windows (which Explorer undoes at the next restart) or drawing its own copies. Task Edit does
neither: the right capsule shows its own live readings, and the tray shortcut opens the Windows page
where the real icons are chosen.

## Who made it

Task Edit, by Ibrahim Reda. The About tab in Settings shows the version, the folders it uses, and a
button that opens the release page: https://github.com/himareda778-pixel/TaskEdit/releases

## Where things live

- Settings: `%APPDATA%\TaskEdit\settings.json` (written atomically, with a `.bak` kept)
- Session journal: `%APPDATA%\TaskEdit\session.json` (what is currently changed outside the app folder)
- Log: `%APPDATA%\TaskEdit\logs\taskedit.log`
- Self-test report: `%APPDATA%\TaskEdit\self-test.txt`

## Getting out

Any of these puts the Windows taskbar back:

- the right-click menu on the bar, or the tray icon: **Bring back the Windows taskbar**
- `Ctrl+Alt+Shift+R`
- `TaskEdit.exe --restore`
- `Restore-Taskbar.bat`
- uninstalling from Settings > Apps (the installer runs `--restore` first)

If the app is killed from Task Manager, a small watchdog process notices and puts the taskbar back. If
even that fails, the next start of the app restores the system before doing anything else.

## Self-test

`TaskEdit.exe --self-test`, or the button in Settings > System. It measures the running app: the window
rectangle against the settings, the pixels on screen before and after changing opacity and corner radius,
the taskbar hide and show, the tray icon after an Explorer restart, autostart read back from the task
scheduler, the second-copy handover, and more. It writes `self-test.txt` and names what it could not
measure. See `docs/TESTING.md`.

## Build from the repo

```bash
dotnet build src/TaskEdit/TaskEdit.csproj -c Release
dotnet build src/TaskEdit.Setup/TaskEdit.Setup.csproj -c Release -p:PayloadDir=src/TaskEdit/bin/Release/net472
```

or `build/build.sh` (Linux or Windows), which runs the tests, builds both, and writes `out/`.
The app targets .NET Framework 4.7.2, which every Windows 10 install already has, so there is no
runtime to download and the whole program is about 160 KB.

## Layout

```
src/TaskEdit.Core/     settings model, layout geometry, colour maths, atomic settings store  (no Windows calls, unit tested)
src/TaskEdit/          the bar window, the renderer, the shell services, the settings window
src/TaskEdit.Setup/    the installer and uninstaller
tests/                 the unit tests for TaskEdit.Core
docs/                  architecture and testing notes
```

## ملخص بالعربي

البرنامج ده نسخة جديدة (1.0.0) من بار المهام: بار واحد في النص فيه زرار ويندوز والبحث والتطبيقات
المثبتة والمفتوحة، وكبسولة على اليمين فيها حالة الشبكة والصوت وزر الإشعارات. بيشتغل بـ AppBar مدعوم
من ويندوز نفسه، مش بتحريك شريط ويندوز. الإعدادات في `%APPDATA%\TaskEdit`. لو حصل أي مشكلة:
كليك يمين على البار ← "Bring back the Windows taskbar"، أو `Ctrl+Alt+Shift+R`، أو شغّل
`Restore-Taskbar.bat`. إلغاء التثبيت بيسيب إعداداتك ولوجاتك إلا لو علّمت على الخيار بنفسك.
