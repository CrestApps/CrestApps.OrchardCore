namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// A place the person can be in, and why it is thought so.
/// </summary>
public sealed class PlaceEvidence
{
    /// <summary>
    /// Gets or sets the place: a country (<c>US</c>) or a country with its state or province (<c>US-FL</c>).
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets every time zone the place can be in, as IANA names. A state with two zones has both.
    /// </summary>
    public string[] TimeZoneIds { get; set; } = [];

    /// <summary>
    /// Gets or sets what says so, one of <see cref="PlaceEvidenceKinds"/>.
    /// </summary>
    public string Evidence { get; set; }

    /// <summary>
    /// Gets or sets how much it is worth.
    /// </summary>
    public PlaceEvidenceStrength Strength { get; set; }
}
