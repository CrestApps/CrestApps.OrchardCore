namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// What came of recording a consent.
/// </summary>
public sealed class ConsentGrantResult
{
    /// <summary>
    /// Gets the consent on record, or <see langword="null"/> when it wasn't recorded.
    /// </summary>
    public ConsentGrant Grant { get; init; }

    /// <summary>
    /// Gets a value indicating whether it is new; <see langword="false"/> when the same consent was on record already.
    /// </summary>
    public bool IsNew { get; init; }

    /// <summary>
    /// Gets what is missing or wrong.
    /// </summary>
    public IReadOnlyList<ConsentGrantProblem> Problems { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the consent is on record.
    /// </summary>
    public bool Succeeded => Grant is not null;
}
