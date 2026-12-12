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

/// <summary>
/// The Microsoft identity platform: IMAP and SMTP of Exchange Online with XOAUTH2, and Microsoft Graph, with delegated
/// permissions on the one mailbox that signs in (least privilege: no application access to every mailbox).
/// </summary>
public sealed class MicrosoftEmailOAuthProvider : IEmailOAuthProvider
{
    /// <summary>
    /// The tenant used when none is set: any work or school account.
    /// </summary>
    public const string DefaultTenant = "organizations";

    /// <summary>
    /// The scope of IMAP.
    /// </summary>
    public const string ImapScope = "https://outlook.office.com/IMAP.AccessAsUser.All";

    /// <summary>
    /// The scope of SMTP.
    /// </summary>
    public const string SmtpScope = "https://outlook.office.com/SMTP.Send";

    /// <summary>
    /// The scope of Microsoft Graph mail.
    /// </summary>
    public const string GraphScope = "https://graph.microsoft.com/Mail.ReadWrite";

    /// <inheritdoc/>
    public string Name => EmailOAuthProviders.Microsoft;

    /// <inheritdoc/>
    public string GetAuthorizationEndpoint(string tenantId)
        => $"https://login.microsoftonline.com/{Tenant(tenantId)}/oauth2/v2.0/authorize";

    /// <inheritdoc/>
    public string GetTokenEndpoint(string tenantId)
        => $"https://login.microsoftonline.com/{Tenant(tenantId)}/oauth2/v2.0/token";

    /// <inheritdoc/>
    public string GetConsentScopes()
        => $"offline_access openid email {ImapScope} {SmtpScope} {GraphScope}";

    /// <inheritdoc/>
    public string GetScopes(EmailOAuthResource resource)
        => resource switch
        {
            // An access token is for one resource, so IMAP and SMTP (Exchange) and Graph are asked for apart; the refresh
            // token redeems for each.
            EmailOAuthResource.Imap => $"offline_access {ImapScope}",
            EmailOAuthResource.Smtp => $"offline_access {SmtpScope}",
            _ => $"offline_access {GraphScope}",
        };

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> GetAuthorizationParameters()
        => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["response_mode"] = "query",
            ["prompt"] = "select_account",
        };

    private static string Tenant(string tenantId)
        => Uri.EscapeDataString(string.IsNullOrWhiteSpace(tenantId) ? DefaultTenant : tenantId.Trim());
}

/// <summary>
/// Google OAuth: IMAP and SMTP of Gmail with XOAUTH2 (which only the full mail scope allows), and the Gmail API.
/// </summary>
public sealed class GoogleEmailOAuthProvider : IEmailOAuthProvider
{
    /// <summary>
    /// The scope IMAP and SMTP need.
    /// </summary>
    public const string MailScope = "https://mail.google.com/";

    /// <summary>
    /// The scope of the Gmail API the push source needs (read and mark read).
    /// </summary>
    public const string ModifyScope = "https://www.googleapis.com/auth/gmail.modify";

    /// <inheritdoc/>
    public string Name => EmailOAuthProviders.Google;

    /// <inheritdoc/>
    public string GetAuthorizationEndpoint(string tenantId)
        => "https://accounts.google.com/o/oauth2/v2/auth";

    /// <inheritdoc/>
    public string GetTokenEndpoint(string tenantId)
        => "https://oauth2.googleapis.com/token";

    /// <inheritdoc/>
    public string GetConsentScopes()
        => $"openid email {MailScope} {ModifyScope}";

    /// <inheritdoc/>
    public string GetScopes(EmailOAuthResource resource)
        => resource == EmailOAuthResource.MailApi ? ModifyScope : MailScope;

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> GetAuthorizationParameters()
        => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Without both, Google returns no refresh token when the person consented before.
            ["access_type"] = "offline",
            ["prompt"] = "consent",
        };
}
