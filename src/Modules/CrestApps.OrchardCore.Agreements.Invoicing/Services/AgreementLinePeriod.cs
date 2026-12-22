using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Days in a row a recurring line runs with the same terms.
/// </summary>
/// <param name="First">The first day.</param>
/// <param name="Last">The last day.</param>
/// <param name="Terms">The line as it was.</param>
internal sealed record AgreementLineDays(DateOnly First, DateOnly Last, AgreementAddition Terms);

/// <summary>
/// One billing period of a recurring line: the days it runs and the day it is billed.
/// </summary>
/// <param name="Key">What tells the period from every other, for good.</param>
/// <param name="PlanKey">The frequency and timing, whose recurring plan bills it.</param>
/// <param name="Start">The period's first day.</param>
/// <param name="End">The period's last day.</param>
/// <param name="Days">The days the line runs, in order; never none.</param>
internal sealed record AgreementLinePeriod(string Key, string PlanKey, DateOnly Start, DateOnly End, IReadOnlyList<AgreementLineDays> Days)
{
    /// <summary>
    /// Gets the line.
    /// </summary>
    public string AdditionId { get; init; }

    /// <summary>
    /// Gets a value indicating whether other days of the period were billed in another way, so even a line billed whole
    /// periods is billed here for its days only.
    /// </summary>
    public bool IsCut { get; init; }

    /// <summary>
    /// Gets a value indicating whether the agreement no longer knows the line as it was billed, such as after an import, so
    /// what the period comes to can only be told from what was billed.
    /// </summary>
    public bool IsForgotten { get; init; }

    /// <summary>
    /// Gets a value indicating whether the period runs into the agreement's renewal, which doesn't bill all of it, so the
    /// agreement bills its own days only, however the line is billed.
    /// </summary>
    public bool IsShared { get; init; }

    /// <summary>
    /// Gets the terms the period is described and, when it is billed whole, priced with: those of its first day in
    /// advance, of its last day in arrears.
    /// </summary>
    public AgreementAddition Terms
        => IsArrears ? Days[^1].Terms : Days[0].Terms;

    /// <summary>
    /// Gets a value indicating whether the period is billed when it is over.
    /// </summary>
    public bool IsArrears
        => Days[0].Terms.Timing == AdditionTiming.Arrears;

    /// <summary>
    /// Gets a value indicating whether the period is billed whole however few of its days the line runs.
    /// </summary>
    public bool IsWhole
        => !IsShared && Terms.ProRata != AdditionProRata.Daily;

    /// <summary>
    /// Gets the day it is billed: the first day the line runs in advance, the last in arrears.
    /// </summary>
    public DateOnly DueDate
        => IsArrears ? Days[^1].Last : Days[0].First;

    /// <summary>
    /// Gets how many days the line runs.
    /// </summary>
    public int DayCount
        => Days.Sum(days => days.Last.DayNumber - days.First.DayNumber + 1);

    /// <summary>
    /// Gets how many days the period has.
    /// </summary>
    public int Length
        => End.DayNumber - Start.DayNumber + 1;
}
