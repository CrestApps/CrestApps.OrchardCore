namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Every place the person can be in. A contact has to be lawful in all of them.
/// </summary>
public sealed class LocationFact
{
    /// <summary>
    /// Gets or sets the country the number belongs to, such as <c>US</c>.
    /// </summary>
    public string NumberCountry { get; set; }

    /// <summary>
    /// Gets or sets the places.
    /// </summary>
    public PlaceEvidence[] Places { get; set; } = [];
}
