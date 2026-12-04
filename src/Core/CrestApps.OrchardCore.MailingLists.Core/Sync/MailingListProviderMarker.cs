namespace CrestApps.OrchardCore.MailingLists.Core.Sync;

/// <summary>
/// The provider a list's members were last sent to, kept in the list's properties, so a list that moves to another
/// provider sends its members there (<see cref="MailingListProviderResyncStep"/>).
/// </summary>
public sealed class MailingListProviderMarker
{
    /// <summary>
    /// Gets or sets the provider's name.
    /// </summary>
    public string ProviderName { get; set; }
}
