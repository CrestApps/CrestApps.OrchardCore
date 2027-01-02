namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// What became of a quarantined email.
/// </summary>
public enum EmailQuarantineStatus
{
    /// <summary>
    /// Held, waiting for a person.
    /// </summary>
    Held = 0,

    /// <summary>
    /// Released: received as if it had just arrived.
    /// </summary>
    Released = 1,

    /// <summary>
    /// Dismissed: never received.
    /// </summary>
    Dismissed = 2,
}
