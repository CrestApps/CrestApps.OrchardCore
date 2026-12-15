namespace CrestApps.OrchardCore.MailingLists.Core.Sync;

/// <summary>
/// Where a list's members were last sent, kept in the list's properties, so a list that moves to another provider, or
/// to another place at its provider (such as another Mailchimp audience), sends its members there
/// (<see cref="MailingListProviderResyncStep"/>).
/// </summary>
public sealed class MailingListProviderMarker
{
    /// <summary>
    /// Gets or sets the provider's name.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the provider's name and where it keeps the members (<c>IMailingListProvider.GetDestination</c>), or
    /// <see langword="null"/> when the list is kept on the site or isn't set up at its provider yet.
    /// </summary>
    public string Destination { get; set; }
}
