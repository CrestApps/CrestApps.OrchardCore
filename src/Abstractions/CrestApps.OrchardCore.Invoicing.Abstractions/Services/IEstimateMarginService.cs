using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Works out the margin and the discount of an estimate (plan M10): what the lines in the offer bring in against what
/// they cost, and how much the discounts take off their list price, and whether either crosses the thresholds of
/// <see cref="EstimateApprovalSettings"/>, so the estimate needs approval before it is sent. The result holds costs:
/// show it only to people who may see costs.
/// </summary>
public interface IEstimateMarginService
{
    /// <summary>
    /// Works out the margin of an estimate whose amounts are calculated.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The margin, the discount and whether approval is needed.</returns>
    Task<EstimateMargin> ComputeAsync(Estimate estimate, CancellationToken cancellationToken = default);
}

/// <summary>
/// The margin and the discount of an estimate. Recurring lines count for one period.
/// </summary>
public sealed class EstimateMargin
{
    /// <summary>
    /// Gets or sets what the lines in the offer bring in, net of tax and of every discount.
    /// </summary>
    public decimal Revenue { get; set; }

    /// <summary>
    /// Gets or sets what the lines in the offer cost: each line's quantity times its unit cost.
    /// </summary>
    public decimal Cost { get; set; }

    /// <summary>
    /// Gets what is left once the cost is paid.
    /// </summary>
    public decimal Margin
        => Revenue - Cost;

    /// <summary>
    /// Gets the margin in percent of the revenue, or <see langword="null"/> when there is no revenue.
    /// </summary>
    public decimal? MarginPercent
        => Revenue == 0m ? null : Math.Round(Margin / Revenue * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Gets or sets the list price of the lines in the offer: each line's quantity times its unit price.
    /// </summary>
    public decimal ListPrice { get; set; }

    /// <summary>
    /// Gets or sets what the line discounts and the document's discounts take off the list price.
    /// </summary>
    public decimal Discount { get; set; }

    /// <summary>
    /// Gets the discount in percent of the list price.
    /// </summary>
    public decimal DiscountPercent
        => ListPrice == 0m ? 0m : Math.Round(Discount / ListPrice * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Gets or sets how many lines with an amount the customer may buy have no cost: lines in the offer and optional
    /// lines not chosen yet. Their cost is unknown, so the margin can't be checked while any is left.
    /// </summary>
    public int LinesWithoutCost { get; set; }

    /// <summary>
    /// Gets or sets the lowest margin, in percent, the customer can reach by choosing optional lines or sections not
    /// chosen yet; the same as <see cref="MarginPercent"/> when no choice lowers it, <see langword="null"/> when there
    /// is no revenue.
    /// </summary>
    public decimal? LowestMarginPercent { get; set; }

    /// <summary>
    /// Gets or sets why the estimate needs approval before it is sent; empty when it does not.
    /// </summary>
    public IList<string> Reasons { get; set; } = [];

    /// <summary>
    /// Gets whether the estimate needs approval before it is sent.
    /// </summary>
    public bool RequiresApproval
        => Reasons.Count > 0;
}
