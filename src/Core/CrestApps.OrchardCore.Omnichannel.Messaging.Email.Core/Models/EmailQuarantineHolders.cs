namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// The holders of quarantined email the email channel knows.
/// </summary>
public static class EmailQuarantineHolders
{
    /// <summary>
    /// The inbound receiver, which held the email before it was received.
    /// </summary>
    public const string Receiver = "Receiver";
}
