using CrestApps.OrchardCore.Rates.Services;

namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// The rates of a piece of work, taken once and kept with it, such as when a time entry's period is approved: a later
/// change of a rate card never changes it (plan M05 G). Re-rating is an explicit, audited command.
/// </summary>
public sealed class RateSnapshot
{
    /// <summary>
    /// Gets or sets the bill rate of an hour.
    /// </summary>
    public decimal BillRate { get; set; }

    /// <summary>
    /// Gets or sets the cost of the person's hour, when it is known. Shown only to people with <c>ViewCostRates</c>.
    /// </summary>
    public decimal? CostRate { get; set; }

    /// <summary>
    /// Gets or sets the currency of the rates.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets what decided the rate: one of <see cref="RatesConstants.SourceKinds"/>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the rate card that decided it, or <see langword="null"/>.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the work role the work was priced as, or <see langword="null"/>.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Time Tracker stage the work was priced for, or <see langword="null"/>.
    /// </summary>
    public string TimeStageId { get; set; }

    /// <summary>
    /// Gets or sets when the rates were taken, in UTC.
    /// </summary>
    public DateTime ResolvedUtc { get; set; }

    /// <summary>
    /// Takes a snapshot of a resolution.
    /// </summary>
    /// <param name="resolution">The resolution; it must have succeeded.</param>
    /// <param name="request">The work it priced.</param>
    /// <param name="resolvedUtc">When, in UTC.</param>
    /// <returns>The snapshot.</returns>
    public static RateSnapshot From(RateResolution resolution, RateRequest request, DateTime resolvedUtc)
    {
        ArgumentNullException.ThrowIfNull(resolution);

        return new RateSnapshot
        {
            BillRate = resolution.BillRate?.Amount ?? 0m,
            CostRate = resolution.CostRate?.Amount,
            Currency = resolution.BillRate?.Currency,
            SourceKind = resolution.SourceKind,
            SourceId = resolution.SourceCardId,
            WorkRoleId = request?.WorkRoleId,
            TimeStageId = request?.TimeStageId,
            ResolvedUtc = resolvedUtc,
        };
    }
}
