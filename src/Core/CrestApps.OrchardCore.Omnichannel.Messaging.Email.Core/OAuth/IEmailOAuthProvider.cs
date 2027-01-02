namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// The endpoints and scopes of one OAuth provider a mailbox signs in with.
/// </summary>
public interface IEmailOAuthProvider
{
    /// <summary>
    /// Gets the provider's name, one of <see cref="EmailOAuthProviders"/>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the authorization endpoint the person signs in at.
    /// </summary>
    /// <param name="tenantId">The tenant, for providers that have them.</param>
    /// <returns>The endpoint.</returns>
    string GetAuthorizationEndpoint(string tenantId);

    /// <summary>
    /// Gets the token endpoint codes and refresh tokens are redeemed at.
    /// </summary>
    /// <param name="tenantId">The tenant, for providers that have them.</param>
    /// <returns>The endpoint.</returns>
    string GetTokenEndpoint(string tenantId);

    /// <summary>
    /// Gets the scopes the person consents to: every scope the address may need, with offline access.
    /// </summary>
    /// <returns>The scopes, separated by spaces.</returns>
    string GetConsentScopes();

    /// <summary>
    /// Gets the scopes an access token for one use asks for.
    /// </summary>
    /// <param name="resource">The use.</param>
    /// <returns>The scopes, separated by spaces.</returns>
    string GetScopes(EmailOAuthResource resource);

    /// <summary>
    /// Gets the extra query values of the authorization request, such as Google's request for a refresh token.
    /// </summary>
    /// <returns>The values.</returns>
    IReadOnlyDictionary<string, string> GetAuthorizationParameters();
}
