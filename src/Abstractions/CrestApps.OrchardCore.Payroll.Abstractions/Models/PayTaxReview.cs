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

/// <summary>
/// A tax rule that was added or changed for past pay dates.
/// </summary>
public sealed class PayTaxReviewCause
{
    /// <summary>
    /// Gets or sets the rule.
    /// </summary>
    public string RuleId { get; set; }

    /// <summary>
    /// Gets or sets the tax's code.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets the rule's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the rule's first pay date.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets whether the rule was added, rather than changed.
    /// </summary>
    public bool Added { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime Utc { get; set; }
}

/// <summary>
/// What was decided about the taxes of some pay statements.
/// </summary>
public sealed class PayTaxReviewDecision
{
    /// <summary>
    /// Gets or sets the statements.
    /// </summary>
    public IList<string> StatementIds { get; set; } = [];

    /// <summary>
    /// Gets or sets what was chosen.
    /// </summary>
    public PayTaxChoice Choice { get; set; }

    /// <summary>
    /// Gets or sets the pay run that records it.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets the number of that run.
    /// </summary>
    public string RunNumber { get; set; }

    /// <summary>
    /// Gets or sets why, in the employer's words.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets who decided.
    /// </summary>
    public string By { get; set; }

    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime Utc { get; set; }
}
