# Changelog

## 1.1.2

- Hiding the Windows taskbar now checks the real state on every apply instead of trusting the flag. After
  the first hide, a full-screen app starting or stopping, a screen layout change, a scaling change or an
  Explorer restart all used to be ignored, so the taskbar could stay visible next to the bar.
- The settings rows are laid out with three columns (name, slider, value) and the range explanation on a
  second line, so nothing is cut off or pushed into a horizontal scrollbar at the minimum window size. The
  preview and the rows follow the window width on resize, and the rows are never rebuilt to do it.

## 1.1.1

- The About tab now has a card for the release page: a button and the address
  `https://github.com/himareda778-pixel/TaskEdit/releases`, so the release link can be found from inside
  the program instead of being lost in a chat.

## 1.1.0

- New layout mode "split": the centre section is centred on the screen, the right piece is sized to the
  measured clock text, and the space between them is real empty space (nothing is drawn there).
- A clock in the right piece, with its own size setting; its width is measured with the real font.
- Animations: the bar fades in at start, a new window's button grows into place, and the hover highlight
  fades instead of jumping. The animation timer only runs while something is moving.
- The author's name is in the program: the window title, an About tab, and the installer header.
- All user interface text is in Modern Standard Arabic, and the windows read right to left.
- The version now comes from `version.json` alone.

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
