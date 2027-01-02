using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;

/// <summary>
/// Who took the pay inputs of a time approval, kept on it.
/// </summary>
public sealed class TimeApprovalPayInputState
{
    /// <summary>
    /// Gets or sets the pay run or export that took them, or <see langword="null"/>.
    /// </summary>
    public string ConsumerId { get; set; }
}
