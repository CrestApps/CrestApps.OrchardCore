namespace CrestApps.OrchardCore.OutboundRules.Data;

/// <summary>
/// Where a rule is written.
/// </summary>
public sealed class OutboundRuleSource
{
    /// <summary>
    /// Gets or sets the law, regulation or order.
    /// </summary>
    public string Instrument { get; set; }

    /// <summary>
    /// Gets or sets the section.
    /// </summary>
    public string Section { get; set; }

    /// <summary>
    /// Gets or sets the web address.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the day it was read.
    /// </summary>
    public DateOnly ReadOn { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only a summary of it was read, not its own text.
    /// </summary>
    public bool IsSecondary { get; set; }
}
