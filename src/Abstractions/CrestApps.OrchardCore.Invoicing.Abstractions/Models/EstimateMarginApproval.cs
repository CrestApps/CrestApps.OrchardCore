namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// The approval of an estimate whose margin or discount crosses a threshold: who asked, who decided, and the offer they
/// decided on.
/// </summary>
public sealed class EstimateMarginApproval
{
    /// <summary>
    /// Gets or sets where the approval stands.
    /// </summary>
    public EstimateApprovalStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the fingerprint of the offer asked about (<c>EstimateOfferHash.Compute</c>): a change to the
    /// lines, prices, costs or charges after approval needs a new approval.
    /// </summary>
    public string OfferHash { get; set; }

    /// <summary>
    /// Gets or sets the margin in percent when approval was asked.
    /// </summary>
    public decimal? MarginPercent { get; set; }

    /// <summary>
    /// Gets or sets the discount in percent when approval was asked.
    /// </summary>
    public decimal? DiscountPercent { get; set; }

    /// <summary>
    /// Gets or sets why approval was needed.
    /// </summary>
    public IList<string> Reasons { get; set; } = [];

    /// <summary>
    /// Gets or sets who asked for approval.
    /// </summary>
    public string SubmittedBy { get; set; }

    /// <summary>
    /// Gets or sets when approval was asked, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets who approved or rejected it.
    /// </summary>
    public string DecidedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was approved or rejected, in UTC.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets the note of the decision.
    /// </summary>
    public string Note { get; set; }
}
