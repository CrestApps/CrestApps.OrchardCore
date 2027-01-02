namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// How far an attempt got.
/// </summary>
public enum OutboundAttemptState
{
    /// <summary>
    /// The carrier wasn't asked.
    /// </summary>
    None,

    /// <summary>
    /// The carrier was asked, and nothing is known about its answer. It counts as an attempt.
    /// </summary>
    Unknown,

    /// <summary>
    /// The carrier took the contact. It counts as an attempt.
    /// </summary>
    Accepted,

    /// <summary>
    /// The carrier refused the contact, so the person was never reached. It doesn't count.
    /// </summary>
    NotAccepted,
}
