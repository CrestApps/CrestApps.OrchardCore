namespace CrestApps.OrchardCore.Psa.Models;

/// <summary>
/// The PSA settings, under Settings > PSA.
/// </summary>
public sealed class PsaSettings
{
    /// <summary>
    /// Gets or sets the Time Tracker stage that time logged on a ticket of each desk starts in, by desk id.
    /// </summary>
    public Dictionary<string, string> DefaultStageByDesk { get; set; } = [];

    /// <summary>
    /// Gets or sets the period people's time is approved for by default.
    /// </summary>
    public TimeApprovalPeriod TimeApprovalPeriod { get; set; } = TimeApprovalPeriod.Weekly;
}

/// <summary>
/// The period people's time is approved for.
/// </summary>
public enum TimeApprovalPeriod
{
    /// <summary>
    /// Each week.
    /// </summary>
    Weekly,

    /// <summary>
    /// Every two weeks.
    /// </summary>
    Biweekly,

    /// <summary>
    /// Twice a month: the 1st to the 15th, and the 16th to the end of the month.
    /// </summary>
    SemiMonthly,

    /// <summary>
    /// Each month.
    /// </summary>
    Monthly,
}
