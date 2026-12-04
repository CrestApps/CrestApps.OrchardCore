using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;

namespace CrestApps.OrchardCore.MailingLists.Core.Sync;

/// <summary>
/// Says where a list's members are sent: its provider's name and the place the provider keeps them
/// (<see cref="IMailingListProvider.GetDestination"/>).
/// </summary>
internal static class MailingListDestinations
{
    /// <summary>
    /// Returns where the list's members are sent, or <see langword="null"/> when the list is kept on the site, or isn't set
    /// up at its provider yet. <paramref name="known"/> is <see langword="false"/> when the list's provider isn't
    /// available (its feature is off), so where it sends can't be told.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="providers">The providers.</param>
    /// <param name="known">Whether the destination could be told.</param>
    internal static string Of(MailingList list, IMailingListProviderResolver providers, out bool known)
    {
        known = true;

        if (list is null || list.IsLocal())
        {
            return null;
        }

        var name = list.GetProviderName();

        if (providers?.Find(name) is not { } provider)
        {
            known = false;

            return null;
        }

        // The provider's own name, not the list's spelling of it, so a recipe that writes it in another case moves nothing.
        return provider.GetDestination(list) is { } destination && !string.IsNullOrWhiteSpace(destination)
            ? provider.Name + "|" + destination.Trim()
            : null;
    }
}
