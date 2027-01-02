namespace CrestApps.OrchardCore.Consent.Core.Models;

/// <summary>
/// The proof of when a person asked for a change and when the site began to honor it.
/// </summary>
public sealed class ConsentChangeRecord
{
    /// <summary>
    /// Gets or sets the record's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ConsentChangeNotice Notice { get; set; } = new();
}
