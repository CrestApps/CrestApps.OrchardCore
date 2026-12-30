using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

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
