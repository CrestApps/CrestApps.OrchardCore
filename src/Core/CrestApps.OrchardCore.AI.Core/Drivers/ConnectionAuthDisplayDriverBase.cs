using System.Text.Json;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Mvc.ModelBinding;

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
    where TModel : class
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

    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly string _protectionPurpose;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionAuthDisplayDriverBase{TModel}"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The provider the secrets are protected with.</param>
    /// <param name="protectionPurpose">The purpose the secrets of this connection type are protected for.</param>
    /// <param name="stringLocalizer">The localizer of the derived driver, which owns the validation messages.</param>
    protected ConnectionAuthDisplayDriverBase(
        IDataProtectionProvider dataProtectionProvider,
        string protectionPurpose,
        IStringLocalizer stringLocalizer)
    {
        ArgumentException.ThrowIfNullOrEmpty(protectionPurpose);

        _dataProtectionProvider = dataProtectionProvider;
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
    /// <param name="metadata">The stored authentication metadata.</param>
    /// <param name="model">The editor model to fill.</param>
    /// <param name="headersSerializerOptions">The options the additional headers are written with.</param>
    protected static void PopulateAuthFields(IConnectionAuthMetadata metadata, ConnectionAuthFieldsViewModel model, JsonSerializerOptions headersSerializerOptions)
    {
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
        model.HasApiKey = ProtectedSettingExtensions.HasSecret(metadata.ApiKey);

        model.BasicUsername = metadata.BasicUsername;
        model.HasBasicPassword = ProtectedSettingExtensions.HasSecret(metadata.BasicPassword);

        model.OAuth2TokenEndpoint = metadata.OAuth2TokenEndpoint;
        model.OAuth2ClientId = metadata.OAuth2ClientId;
        model.OAuth2Scopes = metadata.OAuth2Scopes;
        model.HasOAuth2ClientSecret = ProtectedSettingExtensions.HasSecret(metadata.OAuth2ClientSecret);

        model.OAuth2KeyId = metadata.OAuth2KeyId;
        model.HasOAuth2PrivateKey = ProtectedSettingExtensions.HasSecret(metadata.OAuth2PrivateKey);

        model.HasOAuth2ClientCertificate = ProtectedSettingExtensions.HasSecret(metadata.OAuth2ClientCertificate);
        model.HasOAuth2ClientCertificatePassword = ProtectedSettingExtensions.HasSecret(metadata.OAuth2ClientCertificatePassword);

        if (metadata.AdditionalHeaders is not null)
        {
            model.AdditionalHeaders = JsonSerializer.Serialize(metadata.AdditionalHeaders, headersSerializerOptions);
        }

        model.Schema = AdditionalHeadersSchema;
    }

    /// <summary>
    /// Applies the posted authentication fields onto the stored metadata: the fields of other authentication types are
    /// cleared, the fields of the chosen type are validated, and each secret is protected or, when left blank, kept. When
    /// the connection or its OAuth 2.0 token endpoint moves to another server, the secrets have to be entered again.
    /// </summary>
    /// <param name="context">The editor update context the validation errors are added to.</param>
    /// <param name="model">The posted editor model.</param>
    /// <param name="metadata">The stored authentication metadata to update.</param>
    /// <param name="currentAddress">The stored address of the connection, or <see langword="null"/> for a new one.</param>
    /// <param name="newAddress">The posted address of the connection.</param>
    protected void ApplyAuthFields(
        UpdateEditorContext context,
        ConnectionAuthFieldsViewModel model,
        IConnectionAuthMetadata metadata,
        string currentAddress,
        string newAddress)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(metadata);

        var usesTokenEndpoint = model.AuthenticationType
            is ClientAuthenticationType.OAuth2ClientCredentials
            or ClientAuthenticationType.OAuth2PrivateKeyJwt
            or ClientAuthenticationType.OAuth2Mtls;

        // The editor never shows a stored secret, so whoever moves the connection may not know it. Moving it must not
        // hand the secret to the new server.
        var moved = !CredentialDestination.IsSameServer(currentAddress, newAddress) ||
            (usesTokenEndpoint && !CredentialDestination.IsSameServer(metadata.OAuth2TokenEndpoint, model.OAuth2TokenEndpoint));

        // Only the fields of the chosen authentication type are kept; every other field is cleared.
        var values = new ConnectionAuthValues
        {
            AuthenticationType = model.AuthenticationType,
        };

        switch (model.AuthenticationType)
        {
            case ClientAuthenticationType.ApiKey:
                values.ApiKeyHeaderName = model.ApiKeyHeaderName;
                values.ApiKeyPrefix = model.ApiKeyPrefix;
                values.ApiKey = ApplyRequiredSecret(context, moved, metadata.ApiKey, model.ApiKey, nameof(model.ApiKey), S["API key is required."]);
                break;

            case ClientAuthenticationType.Basic:
                if (string.IsNullOrWhiteSpace(model.BasicUsername))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.BasicUsername), S["Username is required."]);
                }

                values.BasicUsername = model.BasicUsername;
                values.BasicPassword = ApplyRequiredSecret(context, moved, metadata.BasicPassword, model.BasicPassword, nameof(model.BasicPassword), S["Password is required."]);
                break;

            case ClientAuthenticationType.OAuth2ClientCredentials:
                ApplyOAuth2CommonFields(context, model, values);
                values.OAuth2ClientSecret = ApplyRequiredSecret(context, moved, metadata.OAuth2ClientSecret, model.OAuth2ClientSecret, nameof(model.OAuth2ClientSecret), S["Client secret is required."]);
                break;

            case ClientAuthenticationType.OAuth2PrivateKeyJwt:
                ApplyOAuth2CommonFields(context, model, values);
                values.OAuth2KeyId = model.OAuth2KeyId;
                values.OAuth2PrivateKey = ApplyRequiredSecret(context, moved, metadata.OAuth2PrivateKey, model.OAuth2PrivateKey, nameof(model.OAuth2PrivateKey), S["Private key is required."]);
                break;

            case ClientAuthenticationType.OAuth2Mtls:
                ApplyOAuth2CommonFields(context, model, values);
                values.OAuth2ClientCertificate = ApplyRequiredSecret(context, moved, metadata.OAuth2ClientCertificate, model.OAuth2ClientCertificate, nameof(model.OAuth2ClientCertificate), S["Client certificate is required."]);
                values.OAuth2ClientCertificatePassword = _dataProtectionProvider.ApplySecret(_protectionPurpose, moved ? null : metadata.OAuth2ClientCertificatePassword, model.OAuth2ClientCertificatePassword);
                break;

            case ClientAuthenticationType.CustomHeaders:
                ApplyCustomHeaders(context, model, values);
                break;
        }

        values.CopyTo(metadata);
    }

    private string ApplyRequiredSecret(UpdateEditorContext context, bool moved, string existing, string posted, string fieldName, LocalizedString requiredMessage)
    {
        var value = _dataProtectionProvider.ApplySecret(_protectionPurpose, moved ? null : existing, posted);

        if (!ProtectedSettingExtensions.HasSecret(value))
        {
            context.Updater.ModelState.AddModelError(Prefix, fieldName, moved && ProtectedSettingExtensions.HasSecret(existing)
                ? S["The address changed to another server, so enter this credential again. The saved one is not sent to a new server."]
                : requiredMessage);
        }

        return value;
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
