namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// How the sender of a text is registered with the carriers.
/// </summary>
public enum SenderRegistrationState
{
    /// <summary>
    /// The number is registered.
    /// </summary>
    Registered,

    /// <summary>
    /// The number needs a registration and has none.
    /// </summary>
    NotRegistered,

    /// <summary>
    /// The registration was asked for and isn't approved.
    /// </summary>
    Pending,

    /// <summary>
    /// The registration was refused or suspended.
    /// </summary>
    Rejected,

    /// <summary>
    /// This kind of number needs none.
    /// </summary>
    NotNeeded,
}
