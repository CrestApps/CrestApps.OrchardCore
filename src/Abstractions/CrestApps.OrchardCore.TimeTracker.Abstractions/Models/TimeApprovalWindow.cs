namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// The days of a person's approval period.
/// </summary>
/// <param name="Start">The first day.</param>
/// <param name="End">The last day.</param>
public sealed record TimeApprovalWindow(DateOnly Start, DateOnly End);
