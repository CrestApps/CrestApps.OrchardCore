using CrestApps.Core.AI.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.Core.ViewModels;

/// <summary>
/// The authentication fields of a remote connection editor (A2A agents, SSE MCP servers): the authentication type and
/// the credentials each type needs. A stored secret is never shown; the <c>Has…</c> flags say whether one is saved.
/// </summary>
public class ConnectionAuthFieldsViewModel
{
    /// <summary>
    /// Gets or sets the authentication type.
    /// </summary>
    public ClientAuthenticationType AuthenticationType { get; set; }

    // API Key fields.

    /// <summary>
    /// Gets or sets the api key header name.
    /// </summary>
    public string ApiKeyHeaderName { get; set; }

    /// <summary>
    /// Gets or sets the api key prefix.
    /// </summary>
    public string ApiKeyPrefix { get; set; }

    /// <summary>
    /// Gets or sets the api key.
    /// </summary>
    public SecretInputViewModel ApiKey { get; set; }

    // Basic auth fields.

    /// <summary>
    /// Gets or sets the basic username.
    /// </summary>
    public string BasicUsername { get; set; }

    /// <summary>
    /// Gets or sets the basic password.
    /// </summary>
    public SecretInputViewModel BasicPassword { get; set; }

    // OAuth 2.0 shared fields.

    /// <summary>
    /// Gets or sets the o auth2 token endpoint.
    /// </summary>
    public string OAuth2TokenEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the o auth2 client id.
    /// </summary>
    public string OAuth2ClientId { get; set; }

    /// <summary>
    /// Gets or sets the o auth2 scopes.
    /// </summary>
    public string OAuth2Scopes { get; set; }

    // OAuth 2.0 Client Credentials fields.

    /// <summary>
    /// Gets or sets the o auth2 client secret.
    /// </summary>
    public SecretInputViewModel OAuth2ClientSecret { get; set; }

    // OAuth 2.0 Private Key JWT fields.

    /// <summary>
    /// Gets or sets the o auth2 private key.
    /// </summary>
    public string OAuth2PrivateKey { get; set; }

    /// <summary>
    /// Gets or sets the o auth2 key id.
    /// </summary>
    public string OAuth2KeyId { get; set; }

    // OAuth 2.0 mTLS fields.

    /// <summary>
    /// Gets or sets the o auth2 client certificate.
    /// </summary>
    public SecretInputViewModel OAuth2ClientCertificate { get; set; }

    /// <summary>
    /// Gets or sets the o auth2 client certificate password.
    /// </summary>
    public SecretInputViewModel OAuth2ClientCertificatePassword { get; set; }

    // Custom headers (advanced).

    /// <summary>
    /// Gets or sets the additional headers.
    /// </summary>
    public string AdditionalHeaders { get; set; }

    /// <summary>
    /// Gets or sets the schema.
    /// </summary>
    [BindNever]
    public string Schema { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has api key.
    /// </summary>
    [BindNever]
    public bool HasApiKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has basic password.
    /// </summary>
    [BindNever]
    public bool HasBasicPassword { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has o auth2 client secret.
    /// </summary>
    [BindNever]
    public bool HasOAuth2ClientSecret { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has o auth2 private key.
    /// </summary>
    [BindNever]
    public bool HasOAuth2PrivateKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has o auth2 client certificate.
    /// </summary>
    [BindNever]
    public bool HasOAuth2ClientCertificate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether has o auth2 client certificate password.
    /// </summary>
    [BindNever]
    public bool HasOAuth2ClientCertificatePassword { get; set; }

    /// <summary>
    /// Gets a value indicating whether a credential is stored that is sent to the token endpoint.
    /// </summary>
    public bool HasOAuth2Credential => HasOAuth2ClientSecret || HasOAuth2PrivateKey || HasOAuth2ClientCertificate || HasOAuth2ClientCertificatePassword;

    /// <summary>
    /// Gets a value indicating whether a credential is stored, which must be entered again when the server changes.
    /// </summary>
    public bool HasCredential => HasApiKey || HasBasicPassword || HasOAuth2Credential;

    /// <summary>
    /// Gets or sets whether to remove the stored password of the client certificate, or the reference to the secret that holds it.
    /// </summary>
    public bool RemoveOAuth2ClientCertificatePassword { get; set; }
}
