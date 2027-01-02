namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// The rules as they were when a decision was first made with them, so that the decision can be checked again later.
/// </summary>
public sealed class OutboundRuleSetSnapshot
{
    /// <summary>
    /// Gets or sets the identifier of the document.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the version of the rules, as the decisions name it.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or sets the rules as JSON.
    /// </summary>
    public string Content { get; set; }

    /// <summary>
    /// Gets or sets when the first decision was made with these rules.
    /// </summary>
    public DateTime FirstUsedUtc { get; set; }
}
