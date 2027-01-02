using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;

/// <summary>
/// The settings of time approval (<b>Settings &gt; Time Approval</b>).
/// </summary>
public sealed class TimeApprovalSettings
{
    /// <summary>
    /// Gets or sets the pay code approved time is paid under, or <see langword="null"/> to give payroll no pay inputs.
    /// </summary>
    public string PayCodeId { get; set; }
}
