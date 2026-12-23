using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Days of a recurring line that are billed already. They stay with the frequency and timing that billed them: when the
/// line gets another one, that starts after them.
/// </summary>
/// <param name="AdditionId">The line.</param>
/// <param name="PlanKey">The frequency and timing that billed them, or <see langword="null"/> when an earlier version of
/// the agreement, or whoever billed before, did.</param>
/// <param name="First">The first day.</param>
/// <param name="Last">The last day.</param>
/// <param name="Terms">What stands for the line in that form when the agreement no longer knows it.</param>
internal sealed record AgreementLineClaim(string AdditionId, string PlanKey, DateOnly First, DateOnly Last, AgreementAddition Terms = null)
{
    /// <summary>
    /// Tells whether a day is one of them.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>Whether it is.</returns>
    public bool Covers(DateOnly day)
        => First <= day && day <= Last;
}
