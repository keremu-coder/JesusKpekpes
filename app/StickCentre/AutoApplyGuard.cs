namespace JesusKpekpes;

// Automatic centre only. Manual Apply, Restore, Test and Save do not come through here.
// The default reads CodProfile.GameRunning(). Tests replace IsGameRunning; production does not.
internal static class AutoApplyGuard
{
    internal static Func<bool> IsGameRunning { get; set; } = CodProfile.GameRunning;

    internal const string AlreadyRunning =
        "Call of Duty is running, so automatic centre was not started. No USB feature report was sent.";

    internal const string StartedDuringCheck =
        "Call of Duty started while the sticks were being checked, so automatic centre stopped before any USB feature report.";

    internal readonly record struct Decision(bool Proceed, string Message);

    /// <summary>
    /// Call after the pad is open and before any feature report. The quiet check only reads input reports.
    /// A game that is already running skips that read. A game that appears during the read aborts before a feature report.
    /// </summary>
    internal static Decision BeforeFeatureReports(Func<PadQuiet.Result> quietCheck)
    {
        if (IsGameRunning()) return new Decision(false, AlreadyRunning);
        var heard = quietCheck();
        if (IsGameRunning()) return new Decision(false, StartedDuringCheck);
        if (!heard.Quiet) return new Decision(false, heard.Message);
        return new Decision(true, "");
    }
}
