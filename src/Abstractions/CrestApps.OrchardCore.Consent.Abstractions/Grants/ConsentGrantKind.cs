namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// How a person agreed to be contacted. The order is the strength: a stronger kind also serves where a weaker one is
/// needed.
/// </summary>
public enum ConsentGrantKind
{
    /// <summary>
    /// The person didn't say so, and the law infers it from something they did, such as a purchase. It always has a
    /// basis and an end.
    /// </summary>
    Implied,

    /// <summary>
    /// The person said so.
    /// </summary>
    Express,

    /// <summary>
    /// The person said so in writing, on paper or on a screen, next to the exact wording.
    /// </summary>
    ExpressWritten,
}
