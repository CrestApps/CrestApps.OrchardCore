using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// One consent on record, as far as the rules need it.
/// </summary>
public sealed class ConsentGrantFact
{
    /// <summary>
    /// Gets or sets the grant's id.
    /// </summary>
    public string GrantId { get; set; }

    /// <summary>
    /// Gets or sets how the person agreed.
    /// </summary>
    public ConsentGrantKind Kind { get; set; }

    /// <summary>
    /// Gets or sets why consent is implied, such as <c>purchase</c>; empty for a consent that was given.
    /// </summary>
    public string Basis { get; set; }

    /// <summary>
    /// Gets or sets the channel it is for.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the purposes it is for.
    /// </summary>
    public string[] Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the technologies its wording names.
    /// </summary>
    public string[] Technologies { get; set; } = [];

    /// <summary>
    /// Gets or sets the seller it was given to; empty for the site itself.
    /// </summary>
    public string Seller { get; set; }

    /// <summary>
    /// Gets or sets when it was given.
    /// </summary>
    public DateTime GivenUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends.
    /// </summary>
    public DateTime? EndsUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was withdrawn.
    /// </summary>
    public DateTime? RevokedUtc { get; set; }
}
