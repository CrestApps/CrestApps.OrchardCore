namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What one do-not-call list says.
/// </summary>
public sealed class DoNotCallListAnswer
{
    /// <summary>
    /// Gets or sets the list's technical name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the country whose national registry it is; empty for a list the site keeps itself.
    /// </summary>
    public string Country { get; set; }

    /// <summary>
    /// Gets or sets what the list says.
    /// </summary>
    public DoNotCallListState State { get; set; }

    /// <summary>
    /// Gets or sets when the answer was true: when the copy was downloaded, or when a live list was asked.
    /// </summary>
    public DateTime? AsOfUtc { get; set; }

    /// <summary>
    /// Gets whether it is a national registry.
    /// </summary>
    public bool IsNational => !string.IsNullOrEmpty(Country);
}
