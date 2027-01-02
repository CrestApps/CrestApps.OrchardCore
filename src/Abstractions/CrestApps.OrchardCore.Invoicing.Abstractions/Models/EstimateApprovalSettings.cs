namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// The thresholds from which an estimate needs approval before it is sent: a margin below a percent of what
/// it brings in, or a discount above a percent of its list price. Set under Settings &gt; Commerce &gt; Invoicing.
/// </summary>
public sealed class EstimateApprovalSettings
{
    /// <summary>
    /// Gets or sets the lowest margin, in percent, an estimate is sent with without approval; <see langword="null"/>
    /// for no margin rule.
    /// </summary>
    public decimal? MinimumMarginPercent { get; set; }

    /// <summary>
    /// Gets or sets the highest discount, in percent of the list price, an estimate is sent with without approval;
    /// <see langword="null"/> for no discount rule.
    /// </summary>
    public decimal? MaximumDiscountPercent { get; set; }
}
