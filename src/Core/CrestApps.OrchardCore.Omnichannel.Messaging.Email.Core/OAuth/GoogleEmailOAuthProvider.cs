namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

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
