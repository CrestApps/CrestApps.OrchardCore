namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Why a consent is implied. How long each lasts is a matter of the law of the person's place.
/// </summary>
public static class ConsentBases
{
    /// <summary>
    /// The person bought something.
    /// </summary>
    public const string Purchase = "purchase";

    /// <summary>
    /// The person asked about something.
    /// </summary>
    public const string Inquiry = "inquiry";

    /// <summary>
    /// The person has a contract, an account or a membership.
    /// </summary>
    public const string Relationship = "relationship";

    /// <summary>
    /// Gets every basis.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [Purchase, Inquiry, Relationship];
}
