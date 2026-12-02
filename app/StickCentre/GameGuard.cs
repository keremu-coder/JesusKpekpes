namespace JesusKpekpes;

// Stops automatic calibration from sending a USB feature report while Call of Duty is running.
// Manual calibration does not come through here. The check is CodProfile.GameRunning, so the process list stays in one place.
internal static class GameGuard
{
    internal static Func<bool> IsCallOfDutyRunning = CodProfile.GameRunning;

    internal const string AlreadyRunning =
        "Call of Duty is running, so automatic calibration did not start. No feature report was sent.";

    internal const string StartedDuringCheck =
        "Call of Duty started during the check, so automatic calibration stopped. No feature report was sent.";

    internal static string? BeforeOpen() => IsCallOfDutyRunning() ? AlreadyRunning : null;

    // Called only after BeforeOpen allowed the open. Listens, then checks the game again before the first feature report.
    internal static string? AfterQuiet(IControllerLink link)
    {
        var quiet = PadQuiet.Check(link);
        if (!quiet.Quiet) return quiet.Message;
        return IsCallOfDutyRunning() ? StartedDuringCheck : null;
    }
}
