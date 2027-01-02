using YesSql.Indexes;

namespace CrestApps.OrchardCore.Consent.Core.Indexes;

/// <summary>
/// Finds the changes of an address.
/// </summary>
public sealed class ConsentChangeRecordIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets when the site began to honor the change.
    /// </summary>
    public DateTime HonoredUtc { get; set; }
}
