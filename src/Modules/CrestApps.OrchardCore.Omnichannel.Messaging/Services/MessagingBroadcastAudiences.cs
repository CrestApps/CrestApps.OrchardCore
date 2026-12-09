using System.Security.Claims;
using CrestApps.OrchardCore.Outreach;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

/// <summary>
/// Finds the audience a broadcast goes to instead of the recipients picked, such as a mailing list: a provider the user
/// may send to, and one of its audiences that can still be sent to. The Broadcasts page and the
/// <c>sendMessagingBroadcast</c> AI tool resolve it here.
/// </summary>
internal static class MessagingBroadcastAudiences
{
    /// <summary>
    /// Resolves an audience.
    /// </summary>
    /// <param name="providers">The registered audience providers.</param>
    /// <param name="user">The user who sends the broadcast.</param>
    /// <param name="providerName">The provider's name, or <see langword="null"/> to take the one provider that has the audience.</param>
    /// <param name="id">The audience's id within its provider.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The provider and the audience, or <see langword="null"/>s when it can't be sent to.</returns>
    public static async Task<(IOutreachAudienceProvider Provider, OutreachAudienceOption Audience)> ResolveAsync(
        IEnumerable<IOutreachAudienceProvider> providers,
        ClaimsPrincipal user,
        string providerName,
        string id,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id))
        {
            return (null, null);
        }

        foreach (var provider in providers ?? [])
        {
            if (providerName is not null && !string.Equals(provider.Name, providerName, StringComparison.Ordinal))
            {
                continue;
            }

            // Some audiences, such as mailing lists, are only for the people allowed to send to them.
            if (!await provider.CanSendAsync(user, cancellationToken))
            {
                continue;
            }

            if (await provider.FindAsync(id, cancellationToken) is { IsAvailable: true } audience)
            {
                return (provider, audience);
            }
        }

        return (null, null);
    }
}
