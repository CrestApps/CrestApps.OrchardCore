namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// Whether a consent still counts.
/// </summary>
public enum ConsentGrantState
{
    /// <summary>
    /// It counts.
    /// </summary>
    Active,

    /// <summary>
    /// Its time is over.
    /// </summary>
    Ended,

    /// <summary>
    /// The person withdrew it.
    /// </summary>
    Revoked,
}
