namespace TaskEdit;

// What a restore has to do, decided only from observable state. Pure and unit-testable: no Windows calls,
// so the uninstall / crash / already-clean cases can be checked off-Windows.
public record RestoreState(bool TaskbarFound, bool TaskbarClipped, bool ClockHiddenByUs);
public record RestorePlan(bool ClearRegion, bool ClearClock, bool RestartExplorer);

public static class RestorePolicy
{
    // Only touch what is actually out of place: a clean instance already restored everything, and an
    // Explorer restart on a machine that is already normal would close the user's folder windows for nothing.
    // A restart is needed only when the clock has to come back (the tray re-flows on restart) or when there
    // is no taskbar at all (Explorer is not running).
    public static RestorePlan Decide(RestoreState s)
    {
        bool clearRegion = s.TaskbarFound && s.TaskbarClipped;
        bool clearClock = s.TaskbarFound && s.ClockHiddenByUs;
        bool restart = !s.TaskbarFound || clearClock;
        return new RestorePlan(clearRegion, clearClock, restart);
    }
}

public enum WatchdogAction { Nothing, ClearRegion }

public static class WatchdogPolicy
{
    // After a clean exit there is nothing left behind, so the watchdog must stay out of the way.
    // After a crash or a kill the only thing left behind is the taskbar region, which is cleared in place
    // without restarting Explorer.
    public static WatchdogAction Decide(bool cleanExit, bool taskbarFound, bool taskbarClipped)
        => cleanExit ? WatchdogAction.Nothing
         : (taskbarFound && taskbarClipped ? WatchdogAction.ClearRegion : WatchdogAction.Nothing);
}
