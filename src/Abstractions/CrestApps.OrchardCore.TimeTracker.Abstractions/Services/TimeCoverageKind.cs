namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// The kind of cover a record gives the time charged to it.
/// </summary>
public enum TimeCoverageKind
{
    /// <summary>
    /// No time is covered, such as a time-and-materials agreement: every billable minute is billed.
    /// </summary>
    None,

    /// <summary>
    /// An hours balance covers time in start order; minutes beyond it are billed.
    /// </summary>
    Hours,

    /// <summary>
    /// All time is covered, with no balance.
    /// </summary>
    Unlimited,
}
