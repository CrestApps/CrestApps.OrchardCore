using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// Pay of an employer to check again because a tax rule for a past pay date was added or changed, and what was decided.
/// It names the site's own pay statements and runs, so like them it isn't exported.
/// </summary>
public sealed class PayTaxReview : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the employer.
    /// </summary>
    public string EmployerId { get; set; }

    /// <summary>
    /// Gets or sets the first pay date to check.
    /// </summary>
    public DateOnly From { get; set; }

    /// <summary>
    /// Gets or sets the last pay date to check.
    /// </summary>
    public DateOnly To { get; set; }

    /// <summary>
    /// Gets or sets the rule changes that are the reason; empty when the employer looked by itself.
    /// </summary>
    public IList<PayTaxReviewCause> Causes { get; set; } = [];

    /// <summary>
    /// Gets or sets what was decided, in order.
    /// </summary>
    public IList<PayTaxReviewDecision> Decisions { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was closed, or <see langword="null"/> while something is left to decide.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was opened.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
