namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// The client id and secret of the app registered with an OAuth provider.
/// </summary>
/// <param name="ClientId">The client id.</param>
/// <param name="ClientSecret">The client secret.</param>
public sealed record EmailOAuthAppCredentials(string ClientId, string ClientSecret);
