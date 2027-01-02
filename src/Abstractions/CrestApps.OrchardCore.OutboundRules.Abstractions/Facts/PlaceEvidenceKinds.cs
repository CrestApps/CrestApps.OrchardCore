namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What can say where a person is.
/// </summary>
public static class PlaceEvidenceKinds
{
    /// <summary>
    /// An address on the person's record.
    /// </summary>
    public const string ContactAddress = "contact-address";

    /// <summary>
    /// The time zone on the person's record.
    /// </summary>
    public const string ContactTimeZone = "contact-time-zone";

    /// <summary>
    /// The telephone number's own area.
    /// </summary>
    public const string Number = "number";

    /// <summary>
    /// What the person said.
    /// </summary>
    public const string PersonSaid = "person-said";
}
