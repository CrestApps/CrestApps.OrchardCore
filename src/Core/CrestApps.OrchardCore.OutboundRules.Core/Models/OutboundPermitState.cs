namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// What is stored about a permit.
/// </summary>
public sealed class OutboundPermitState
{
    /// <summary>
    /// Gets or sets the permit's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets when it was issued.
    /// </summary>
    public DateTime IssuedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets the parts of the attempt it was used for.
    /// </summary>
    public HashSet<string> UsedRoles { get; set; } = new(StringComparer.Ordinal);
}
