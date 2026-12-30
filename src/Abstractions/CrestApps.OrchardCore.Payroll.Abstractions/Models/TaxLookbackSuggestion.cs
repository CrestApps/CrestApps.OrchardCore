namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// The deposit schedule an employer's earlier taxes come to for a year, by its agency's lookback rule. Only a suggestion:
/// the employer's registration decides.
/// </summary>
/// <param name="Agency">The agency.</param>
/// <param name="Year">The year the schedule is for.</param>
/// <param name="From">The first day of the lookback period.</param>
/// <param name="To">Its last day.</param>
/// <param name="Taxes">The taxes of the pay in it, as first reported.</param>
/// <param name="FirstPayDate">The first pay date on the site up to the period's end, or <see langword="null"/> with none.</param>
/// <param name="Schedule">The schedule the taxes come to (<see cref="DepositSchedules"/>).</param>
/// <param name="Current">The schedule deposits follow now.</param>
public sealed record TaxLookbackSuggestion(
    TaxAgency Agency,
    int Year,
    DateOnly From,
    DateOnly To,
    decimal Taxes,
    DateOnly? FirstPayDate,
    string Schedule,
    string Current)
{
    /// <summary>
    /// Gets a value indicating whether the employer deposits on another schedule.
    /// </summary>
    public bool Differs
        => !string.Equals(Schedule, Current, StringComparison.Ordinal);

    /// <summary>
    /// Gets a value indicating whether pay from before the site's first pay date may be missing from the taxes.
    /// </summary>
    public bool MayBeIncomplete
        => FirstPayDate is null || FirstPayDate > From;
}
