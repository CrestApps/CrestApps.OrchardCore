namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// How much a piece of evidence about a place is worth. Every place counts whatever its strength; the strength is for
/// the person who reads the decision.
/// </summary>
public enum PlaceEvidenceStrength
{
    /// <summary>
    /// A hint, such as the area code of a mobile number, which moves with its owner.
    /// </summary>
    Weak,

    /// <summary>
    /// A record about the person, such as an address.
    /// </summary>
    Strong,
}
