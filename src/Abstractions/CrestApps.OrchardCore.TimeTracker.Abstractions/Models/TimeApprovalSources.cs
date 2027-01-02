namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// How a time approval was approved.
/// </summary>
public static class TimeApprovalSources
{
    /// <summary>Through an Approvals request.</summary>
    public const string Approvals = "Approvals";

    /// <summary>By the approval of the same period's Workforce timesheet.</summary>
    public const string Timesheet = "Timesheet";
}
