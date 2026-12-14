# Changelog

## 1.0.0

First release.

- A centred bar with the Windows button, search, pinned apps and the apps that are open now, plus a
  separate capsule on the right with network, volume, notifications and the tray settings shortcut.
- Registered with the shell as an AppBar, so maximised windows stop above it and the shell tells the bar
  when the screen layout changes.
- Every setting is applied through a real API and read back; slider ranges are measured from the screen,
  the DPI and the real taskbar height.
- The settings window's preview is drawn by the same renderer as the bar.
- Hiding the Windows taskbar is recorded in a session journal and put back on exit, on crash, on
  `--restore`, and before an uninstall.
- Watchdog process for a kill from Task Manager.
- Built-in self-test that measures the running app and writes a report.
- Installer with a per-user install, a Start menu shortcut with an AppUserModelID, an uninstall entry,
  and settings kept on uninstall unless the user asks for them to be deleted.
