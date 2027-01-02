using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// What the law lets a kind of garnishment order take from a pay, and its place among a person's orders, for the orders
/// that start in its days. An order takes them when it is added and may then have its own.
/// </summary>
public sealed class GarnishmentLimit : CatalogItem
{
    /// <summary>
    /// Gets or sets the kind of order.
    /// </summary>
    public GarnishmentType Type { get; set; }

    /// <summary>
    /// Gets or sets the first day of the limit, or <see langword="null"/> when it has none.
    /// </summary>
    public DateOnly? FirstDay { get; set; }

    /// <summary>
    /// Gets or sets the last day of the limit, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LastDay { get; set; }

    /// <summary>
    /// Gets or sets the place among a person's orders: the lowest number is withheld first.
    /// </summary>
    public int Priority { get; set; }

    /// <summary>
    /// Gets or sets the most the orders may take, as a percent of disposable earnings, or <see langword="null"/> for no
    /// percent limit.
    /// </summary>
    public decimal? LimitPercent { get; set; }

    /// <summary>
    /// Gets or sets the percent when the person supports another spouse or child, for support orders, or
    /// <see langword="null"/> when it is the same.
    /// </summary>
    public decimal? LimitPercentWithDependents { get; set; }

    /// <summary>
    /// Gets or sets the points added to the percent for support more than 12 weeks overdue, or <see langword="null"/>.
    /// </summary>
    public decimal? ArrearsPoints { get; set; }

    /// <summary>
    /// Gets or sets the pay a week the orders leave to the person, or <see langword="null"/>.
    /// </summary>
    public decimal? ProtectedWeeklyAmount { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the limit comes from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets where in the document it is.
    /// </summary>
    public string SourcePage { get; set; }

    /// <summary>
    /// Gets or sets when the record was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether the limit is in effect on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool AppliesOn(DateOnly day)
        => (FirstDay is null || FirstDay <= day) && (LastDay is null || LastDay >= day);

    /// <summary>
    /// Gets the percent of disposable earnings for what is known of the person.
    /// </summary>
    /// <param name="otherDependents">Whether the person supports another spouse or child.</param>
    /// <param name="arrearsOver12Weeks">Whether the order is for support more than 12 weeks overdue.</param>
    /// <returns>The percent, or <see langword="null"/> for no percent limit.</returns>
    public decimal? PercentFor(bool otherDependents, bool arrearsOver12Weeks)
        => (otherDependents ? LimitPercentWithDependents ?? LimitPercent : LimitPercent) + (arrearsOver12Weeks ? ArrearsPoints ?? 0 : 0);
}
