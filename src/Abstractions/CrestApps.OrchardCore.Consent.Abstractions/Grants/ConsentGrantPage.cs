namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// A page of consents, the latest first.
/// </summary>
public sealed class ConsentGrantPage
{
    /// <summary>
    /// Gets the consents.
    /// </summary>
    public IReadOnlyList<ConsentGrant> Grants { get; init; } = [];

    /// <summary>
    /// Gets how many there are on every page.
    /// </summary>
    public int Count { get; init; }
}
