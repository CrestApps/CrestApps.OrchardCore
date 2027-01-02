using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Consent.Core.Indexes;

/// <summary>
/// Finds consents by address and lists them.
/// </summary>
public sealed class ConsentGrantIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the document's id.
    /// </summary>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the key that makes the same consent recorded twice one record.
    /// </summary>
    public string GrantKey { get; set; }

    /// <summary>
    /// Gets or sets the channel.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets when it was given (UTC).
    /// </summary>
    public DateTime GivenUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends (UTC), or the last day there is when it doesn't.
    /// </summary>
    public DateTime EndsUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it was withdrawn.
    /// </summary>
    public bool IsRevoked { get; set; }
}
