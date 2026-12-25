using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.Core.Drivers;

/// <summary>
/// The base of an editor for a remote connection that authenticates with <see cref="IConnectionAuthMetadata"/>, such as
/// an A2A agent or an SSE MCP server. It fills the authentication fields from the stored metadata and applies what the
/// form posted: only the fields of the chosen authentication type are kept, each secret is protected and a blank secret
/// keeps the stored one, unless the connection moves to another server: a stored secret is never sent to a server it was
/// not entered for.
/// </summary>
/// <typeparam name="TModel">The connection type the driver edits.</typeparam>
public abstract class ConnectionAuthDisplayDriverBase<TModel> : DisplayDriver<TModel>
    where TModel : ExtensibleEntity
{
    /// <summary>
    /// The JSON schema of the additional headers editor: an object of string values.
    /// </summary>
    public const string AdditionalHeadersSchema =
    """
{
  "$schema": "https://json-schema.org/draft-04/schema#",
  "type": "object",
  "additionalProperties": {
    "type": "string"
  }
}
""";

    private readonly IServiceProvider _serviceProvider;
    private readonly string _protectionPurpose;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionAuthDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="protectionPurpose">The purpose the secrets of this connection type are protected for.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    protected ConnectionAuthDisplayDriverBase(
        IServiceProvider serviceProvider,
        string protectionPurpose,
        IStringLocalizer stringLocalizer)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectionPurpose);

        _serviceProvider = serviceProvider;
        _protectionPurpose = protectionPurpose;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the localizer of the derived driver.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <summary>
    /// Fills the authentication fields of the editor from the stored metadata. Secrets are never shown; their
    /// <c>Has…</c> flags say whether one is saved. A connection that stores headers without an authentication type is
    /// shown with custom headers.
    /// </summary>
    /// <param name="connection">The connection, which holds the names of the secrets it uses.</param>
    /// <param name="metadata">The stored authentication metadata.</param>
    /// <param name="model">The editor model to fill.</param>
    /// <param name="headersSerializerOptions">The options the additional headers are written with.</param>
    protected static void PopulateAuthFields(TModel connection, IConnectionAuthMetadata metadata, ConnectionAuthFieldsViewModel model, JsonSerializerOptions headersSerializerOptions)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(model);

        model.AuthenticationType = metadata.AuthenticationType;

        if (metadata.AuthenticationType == ClientAuthenticationType.Anonymous &&
            metadata.AdditionalHeaders is { Count: > 0 })
        {
            model.AuthenticationType = ClientAuthenticationType.CustomHeaders;
        }

        model.ApiKeyHeaderName = metadata.ApiKeyHeaderName;
        model.ApiKeyPrefix = metadata.ApiKeyPrefix;

        var apiKey = connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);
        model.ApiKey = apiKey.ToInput();
        model.HasApiKey = apiKey.IsSet;

        model.BasicUsername = metadata.BasicUsername;

        var basicPassword = connection.GetStoredSecret(nameof(metadata.BasicPassword), metadata.BasicPassword);
        model.BasicPassword = basicPassword.ToInput();
        model.HasBasicPassword = basicPassword.IsSet;

        model.OAuth2TokenEndpoint = metadata.OAuth2TokenEndpoint;
        model.OAuth2ClientId = metadata.OAuth2ClientId;
        model.OAuth2Scopes = metadata.OAuth2Scopes;

        var clientSecret = connection.GetStoredSecret(nameof(metadata.OAuth2ClientSecret), metadata.OAuth2ClientSecret);
        model.OAuth2ClientSecret = clientSecret.ToInput();
        model.HasOAuth2ClientSecret = clientSecret.IsSet;

        model.OAuth2KeyId = metadata.OAuth2KeyId;
        model.HasOAuth2PrivateKey = ProtectedSettingExtensions.HasSecret(metadata.OAuth2PrivateKey);

        var certificate = connection.GetStoredSecret(nameof(metadata.OAuth2ClientCertificate), metadata.OAuth2ClientCertificate);
        model.OAuth2ClientCertificate = certificate.ToInput();
        model.HasOAuth2ClientCertificate = certificate.IsSet;

        var certificatePassword = connection.GetStoredSecret(nameof(metadata.OAuth2ClientCertificatePassword), metadata.OAuth2ClientCertificatePassword);
        model.OAuth2ClientCertificatePassword = certificatePassword.ToInput();
        model.HasOAuth2ClientCertificatePassword = certificatePassword.IsSet;

        if (metadata.AdditionalHeaders is not null)
        {
            model.AdditionalHeaders = JsonSerializer.Serialize(metadata.AdditionalHeaders, headersSerializerOptions);
        }

        model.Schema = AdditionalHeadersSchema;
    }

    /// <summary>
    /// Whether an address the connection sends to may be saved. The server calls the address with the connection's
    /// credentials, so it is kept off the site's own network, unless the host allows a private network.
    /// </summary>
    /// <param name="address">The posted address.</param>
    /// <returns><see langword="true"/> when the address may be saved; otherwise <see langword="false"/>.</returns>
    protected bool IsAllowedEndpoint(string address)
        => _serviceProvider.GetService<IAIEndpointPolicy>()?.IsAllowed(address) ??
            AIEgress.IsAllowedEndpoint(address, isDevelopment: false, options: null);

    /// <summary>
    /// Applies the posted authentication fields onto the stored metadata: the fields of other authentication types are
    /// cleared, the fields of the chosen type are validated, and each secret is protected, replaced by the name of an
    /// Orchard Core secret or, when left blank, kept. A stored secret was entered for the stored server, so it is not kept
    /// for another one: without a new value, nothing is applied.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="connection">The connection, which holds the names of the secrets it uses.</param>
    /// <param name="metadata">The stored authentication metadata to update.</param>
    /// <param name="storedEndpoint">The stored address of the remote server.</param>
    /// <param name="endpoint">The posted address of the remote server, or <see langword="null"/> when it is not valid.</param>
    /// <returns>
    /// <see langword="false"/> when a stored secret must be entered again for another server. The connection and its metadata
    /// are unchanged then and the address must not be applied either, so the editor still says that a secret is stored.
    /// </returns>
    protected async Task<bool> ApplyAuthFieldsAsync(
        UpdateEditorContext context,
        ConnectionAuthFieldsViewModel model,
        TModel connection,
        IConnectionAuthMetadata metadata,
        string storedEndpoint,
        string endpoint)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(metadata);

        // Only the fields of the chosen authentication type are kept; every other field is cleared.
        var values = new ConnectionAuthValues
        {
            AuthenticationType = model.AuthenticationType,
        };
        var apiKey = default(StoredSecret);
        var basicPassword = default(StoredSecret);
        var clientSecret = default(StoredSecret);
        var certificate = default(StoredSecret);
        var certificatePassword = default(StoredSecret);

        // The editor never shows a stored secret, so whoever moves the connection may not know it. Moving it must not
        // hand the secret to the new server.
        var moved = ConnectionAuthCredentials.GetMoved(metadata.AuthenticationType, storedEndpoint, endpoint, metadata.OAuth2TokenEndpoint, model.OAuth2TokenEndpoint);
        var mustEnterAgain = false;

        switch (model.AuthenticationType)
        {
            case ClientAuthenticationType.ApiKey:
                values.ApiKeyHeaderName = model.ApiKeyHeaderName;
                values.ApiKeyPrefix = model.ApiKeyPrefix;
                apiKey = await ApplyAsync(nameof(metadata.ApiKey), metadata.ApiKey, model.ApiKey, S["API key"], S["API key is required."]);
                break;

            case ClientAuthenticationType.Basic:
                if (string.IsNullOrWhiteSpace(model.BasicUsername))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.BasicUsername), S["Username is required."]);
                }

                values.BasicUsername = model.BasicUsername;
                basicPassword = await ApplyAsync(nameof(metadata.BasicPassword), metadata.BasicPassword, model.BasicPassword, S["Password"], S["Password is required."]);
                break;

            case ClientAuthenticationType.OAuth2ClientCredentials:
                ApplyOAuth2CommonFields(context, model, values);
                clientSecret = await ApplyAsync(nameof(metadata.OAuth2ClientSecret), metadata.OAuth2ClientSecret, model.OAuth2ClientSecret, S["Client secret"], S["Client secret is required."]);
                break;

            case ClientAuthenticationType.OAuth2PrivateKeyJwt:
                ApplyOAuth2CommonFields(context, model, values);
                values.OAuth2KeyId = model.OAuth2KeyId;

                // A key in PEM format keeps its line breaks, which the single-line editor of a secret would drop.
                var keepsPrivateKey = !moved.Contains(nameof(metadata.OAuth2PrivateKey));
                values.OAuth2PrivateKey = _serviceProvider.GetRequiredService<IDataProtectionProvider>().ApplySecret(_protectionPurpose, keepsPrivateKey ? metadata.OAuth2PrivateKey : null, model.OAuth2PrivateKey);

                if (!keepsPrivateKey && ProtectedSettingExtensions.HasSecret(metadata.OAuth2PrivateKey) && !ProtectedSettingExtensions.HasSecret(values.OAuth2PrivateKey))
                {
                    RequireAgain(nameof(model.OAuth2PrivateKey), S["Private key (PEM)"], canRemove: false);
                }
                else if (!ProtectedSettingExtensions.HasSecret(values.OAuth2PrivateKey))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.OAuth2PrivateKey), S["Private key is required."]);
                }

                break;

            case ClientAuthenticationType.OAuth2Mtls:
                ApplyOAuth2CommonFields(context, model, values);
                certificate = await ApplyAsync(nameof(metadata.OAuth2ClientCertificate), metadata.OAuth2ClientCertificate, model.OAuth2ClientCertificate, S["Client certificate (Base64 PFX)"], S["Client certificate is required."]);
                certificatePassword = await ApplyAsync(nameof(metadata.OAuth2ClientCertificatePassword), metadata.OAuth2ClientCertificatePassword, model.OAuth2ClientCertificatePassword, S["Certificate password"], requiredMessage: null, model.RemoveOAuth2ClientCertificatePassword);
                break;

            case ClientAuthenticationType.CustomHeaders:
                ApplyCustomHeaders(context, model, values);
                break;
        }

        if (mustEnterAgain)
        {
            return false;
        }

        values.ApiKey = apiKey.ProtectedValue;
        values.BasicPassword = basicPassword.ProtectedValue;
        values.OAuth2ClientSecret = clientSecret.ProtectedValue;
        values.OAuth2ClientCertificate = certificate.ProtectedValue;
        values.OAuth2ClientCertificatePassword = certificatePassword.ProtectedValue;
        values.CopyTo(metadata);

        connection.SetSecretName(nameof(metadata.ApiKey), apiKey.SecretName);
        connection.SetSecretName(nameof(metadata.BasicPassword), basicPassword.SecretName);
        connection.SetSecretName(nameof(metadata.OAuth2ClientSecret), clientSecret.SecretName);
        connection.SetSecretName(nameof(metadata.OAuth2ClientCertificate), certificate.SecretName);
        connection.SetSecretName(nameof(metadata.OAuth2ClientCertificatePassword), certificatePassword.SecretName);

        return true;

        // The field of a credential has the name the credential has in the metadata.
        async Task<StoredSecret> ApplyAsync(string name, string protectedValue, SecretInputViewModel posted, LocalizedString label, LocalizedString requiredMessage, bool remove = false)
        {
            var stored = connection.GetStoredSecret(name, protectedValue);
            var isMoved = moved.Contains(name);
            var value = await _serviceProvider.ApplySecretAsync(_protectionPurpose, isMoved ? default : stored, posted, context.Updater.ModelState, $"{Prefix}.{name}", remove);

            if (value.IsSet)
            {
                return value;
            }

            if (isMoved && stored.IsSet && !remove)
            {
                RequireAgain(name, label, canRemove: requiredMessage is null);
            }
            else if (requiredMessage is not null)
            {
                context.Updater.ModelState.AddModelError(Prefix, name, requiredMessage);
            }

            return value;
        }

        void RequireAgain(string name, LocalizedString label, bool canRemove)
        {
            mustEnterAgain = true;

            var endpointMoved = CredentialDestination.IsAnotherServer(storedEndpoint, endpoint);

            // An address that is not valid has its own error, and so has a secret the person may not choose.
            if (!Uri.TryCreate(endpointMoved ? endpoint : model.OAuth2TokenEndpoint, UriKind.Absolute, out _) ||
                (context.Updater.ModelState.TryGetValue($"{Prefix}.{name}", out var entry) && entry.Errors.Count > 0))
            {
                return;
            }

            context.Updater.ModelState.AddModelError(Prefix, name, (endpointMoved, canRemove) switch
            {
                (true, false) => S["The endpoint is on another server now. Enter '{0}' for that server.", label.Value],
                (true, true) => S["The endpoint is on another server now. Enter '{0}' for that server, or remove the saved one.", label.Value],
                (false, false) => S["The token endpoint is on another server now. Enter '{0}' for that server.", label.Value],
                (false, true) => S["The token endpoint is on another server now. Enter '{0}' for that server, or remove the saved one.", label.Value],
            });
        }
    }

    private void ApplyOAuth2CommonFields(UpdateEditorContext context, ConnectionAuthFieldsViewModel model, ConnectionAuthValues metadata)
    {
        if (string.IsNullOrEmpty(model.OAuth2TokenEndpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.OAuth2TokenEndpoint), S["Token endpoint is required."]);
        }
        else if (!Uri.TryCreate(model.OAuth2TokenEndpoint, UriKind.Absolute, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.OAuth2TokenEndpoint), S["Invalid token endpoint URL."]);
        }
        else if (!IsAllowedEndpoint(model.OAuth2TokenEndpoint))
        {
            // The server posts the client's credentials here and sends the token it answers with to the connection, so
            // it is held to the same rule as the connection's own endpoint.
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.OAuth2TokenEndpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        if (string.IsNullOrWhiteSpace(model.OAuth2ClientId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.OAuth2ClientId), S["Client ID is required."]);
        }

        metadata.OAuth2TokenEndpoint = model.OAuth2TokenEndpoint;
        metadata.OAuth2ClientId = model.OAuth2ClientId;
        metadata.OAuth2Scopes = model.OAuth2Scopes;
    }

    private void ApplyCustomHeaders(UpdateEditorContext context, ConnectionAuthFieldsViewModel model, ConnectionAuthValues metadata)
    {
        if (string.IsNullOrWhiteSpace(model.AdditionalHeaders))
        {
            return;
        }

        try
        {
            metadata.AdditionalHeaders = JsonSerializer.Deserialize<Dictionary<string, string>>(model.AdditionalHeaders);
        }
        catch (JsonException)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AdditionalHeaders), S["Invalid additional headers format."]);
        }
    }
}
