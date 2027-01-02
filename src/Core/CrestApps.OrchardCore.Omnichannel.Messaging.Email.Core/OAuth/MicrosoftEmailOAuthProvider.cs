namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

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
