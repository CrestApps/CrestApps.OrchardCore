namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// What the employer chose to do about the missing taxes of one or more pay statements.
/// </summary>
public sealed class PayTaxCorrection
{
    /// <summary>
    /// Gets or sets the statements it is about.
    /// </summary>
    public IReadOnlyCollection<string> StatementIds { get; set; } = [];

    /// <summary>
    /// Gets or sets what to do.
    /// </summary>
    public PayTaxChoice Choice { get; set; }

    /// <summary>
    /// Gets or sets over how many pays the person's share is taken; this correction plans the first of them.
    /// </summary>
    public int Pays { get; set; } = 1;

    /// <summary>
    /// Gets or sets the open pay run that records it, when it isn't a correction run of its own.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets why, in the employer's words.
    /// </summary>
    public string Note { get; set; }
}
