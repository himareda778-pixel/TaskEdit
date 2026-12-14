# How Task Edit works, setting by setting

The rule this program is built around: a setting that does not call a real API, and does not read the
result back, is not allowed in the window. `SettingRegistry` in `src/TaskEdit.Core/SettingRegistry.cs`
lists every setting with its API and its proof, and a unit test fails if `BarSettings` grows a property
that is not in that list.

## One value, one path

`AppSettings` (in `TaskEdit.Core`) is the only copy of every value. The settings window writes it, the
bar reads it, the preview reads it. The bar has exactly one apply method, `BarForm.ApplyAll`, and every
change goes through it: startup, a slider, an Explorer restart, a display scaling change, a new open
window. `ApplyAll`:

1. clamps the settings to what this screen allows (`SettingsRules.Apply`) and records every value it had
   to change, with the reason;
2. computes the layout (`BarLayout.Compute`, pure geometry, unit tested);
3. asks the shell for the final rectangle (`ABM_QUERYPOS` then `ABM_SETPOS`), moves the window, and reads
   the window rectangle back with `GetWindowRect`;
4. applies taskbar visibility, top-most and blur, each reading its own result back;
5. renders one bitmap and hands it to `UpdateLayeredWindow`;
6. writes a line to the log with the rectangles, the button width, the icon size and any warning.

## Why an AppBar and not the Windows taskbar

Windows documents the AppBar protocol (`SHAppBarMessage`) for *your* window: the shell reserves the space
on the screen edge, and maximised windows stop above it. There is no documented way to move Windows' own
taskbar, and every program that tries gets undone at the next Explorer restart, resolution change or
lock screen. So Task Edit registers its own bar and, when the user asks for it, hides the real taskbar
and records that it did so. Hiding is one `ShowWindow` call on `Shell_TrayWnd` (and
`Shell_SecondaryTrayWnd` for other monitors), plus `ABM_SETSTATE` to switch the taskbar's own auto-hide
on so the reserved work area stays sane. Both are put back on exit, on crash (watchdog), and on
`--restore`.

## The preview cannot lie

`BarRenderer.Render` is the only drawing code. The bar calls it with the live layout; the settings window
calls it with the same layout and the same settings and shows the result scaled. There is no second
drawing routine, so the preview cannot show something the bar will not do.

## Ranges come from the machine

`CapabilityRanges` derives every slider range from `Capabilities`, which is measured at startup: screen
size, DPI, the real taskbar height, the number of monitors, and whether the blur call actually succeeded.
The settings window shows each range and the reason next to the slider, so a slider can never offer a
value the machine will refuse.

## Never leaving a mess

Everything the app changes outside its own folder goes through `SystemStateGuard`, which writes a
journal to `%APPDATA%\TaskEdit\session.json` before and after each change. It is put back by:

- a clean exit,
- `--restore`,
- the watchdog process, which waits for the bar process and restores if it died without cleaning up,
- the next start of the app, which restores before doing anything else,
- the uninstaller, which runs `--restore` before deleting a single file.

Restoring reads the real system state rather than trusting the journal, and is safe to run twice.

## What is deliberately not here

- **Moving other programs' tray icons into the bar.** Explorer owns the notification area; there is no
  supported API, and reparenting Explorer's windows breaks at the next restart.
- **Moving the Windows taskbar to another edge.** That means editing `StuckRects3` and restarting
  Explorer, which closes the user's folder windows. The bar does not do it.
- **Windows 11 only APIs.** Corners are drawn by the renderer instead of `DWMWA_WINDOW_CORNER_PREFERENCE`,
  so the same code runs on Windows 10.
