# What is tested, and what is not

Two kinds of test, because they answer different questions.

## 1. Unit tests, run on any machine (`tests/TaskEdit.Core.Tests`)

`dotnet run --project tests/TaskEdit.Core.Tests` prints one line per test and exits non-zero on failure.
They cover the parts that do not need Windows:

- every slider range is derived from a measured screen, and changes when the screen changes;
- out-of-range values are clamped and each clamp carries a reason;
- blur is refused, with the reason, when the probe failed;
- applying the same settings twice reports no changes the second time;
- layout invariants over a matrix of screen sizes, DPIs, bar heights and widths: nothing is drawn outside
  its capsule, the capsules stay inside the bar, the two capsules never overlap, buttons stay square, the
  icon always fits its button, and no two buttons share a pixel;
- a narrow bar degrades in a stated order (spacing, then open apps, then pinned apps, then search, then
  start) and reports what it dropped;
- element order, show/hide and alignment;
- hit testing returns the item under the pointer, and nothing outside a button;
- colour parsing, opacity, and glyph contrast on light and dark bars;
- every setting in the model has a registered API and proof (this is the test that catches a dead slider);
- settings round-trip, survive a corrupt file through the `.bak`, survive a half-written temp file, and
  import an older `config.json`;
- profiles stay independent.

## 2. The self-test, run on the PC (`TaskEdit.exe --self-test`)

Unit tests cannot tell you whether a window really moved. The self-test measures the running app and
writes `%APPDATA%\TaskEdit\self-test.txt`:

- the window rectangle against the requested height and width, and that the bar does not hang below the
  screen;
- every numeric setting inside the range measured on this screen;
- the bar's pixels on screen before and after changing transparency (brightness must move);
- the corner pixels with radius 0 and radius max (they must differ);
- hiding and showing the Windows taskbar, with `IsWindowVisible` read back, and both put back;
- the tray icon after broadcasting `TaskbarCreated` (an Explorer restart);
- the open-window list, and raising one window for real;
- pinned shortcuts exist;
- a settings write, read, and recovery from a corrupt file;
- autostart switched on, read back from Task Scheduler, then switched off;
- a second copy of the exe exiting instead of starting a second bar;
- blur applied for real, or reported as unavailable with the reason;
- the live network and volume readings, or "unavailable" with the source.

## What neither test can tell you

- whether the bar looks right to your eye;
- whether Windows moves the bar after a lock screen, a resolution change, or a monitor being plugged in;
- whether the Start menu and the search box land where you expect while the taskbar is hidden;
- behaviour on a second monitor that is not connected while the test runs;
- whether a specific tray icon shows in the overflow the way you want.

The self-test report repeats this list every time it runs.
