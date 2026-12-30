using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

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
