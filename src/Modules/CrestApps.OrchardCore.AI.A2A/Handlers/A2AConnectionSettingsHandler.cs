using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.A2A.Handlers;

/// <summary>
/// Reads the address of an A2A connection and how it signs in from imported data. The two are read together, because a
/// stored credential is reused only for the server it was entered for.
/// </summary>
internal sealed class A2AConnectionSettingsHandler : CatalogEntryHandlerBase<A2AConnection>
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    // The connections whose stored credential was dropped because the data moved them to another server.
    private readonly HashSet<A2AConnection> _movedWithoutCredential = [];

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionSettingsHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="logger">The logger, to warn about a secret a recipe leaves behind.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public A2AConnectionSettingsHandler(
        IDataProtectionProvider dataProtectionProvider,
        ILogger<A2AConnectionSettingsHandler> logger,
        IStringLocalizer<A2AConnectionSettingsHandler> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    public override Task InitializingAsync(InitializingContext<A2AConnection> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data);

    public override Task UpdatingAsync(UpdatingContext<A2AConnection> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data);

    public override Task ValidatingAsync(ValidatingContext<A2AConnection> context, CancellationToken cancellationToken = default)
    {
        if (_movedWithoutCredential.Contains(context.Model))
        {
            context.Result.Fail(new ValidationResult(
                S["The address changed to another server, so enter this credential again. The saved one is not sent to a new server."],
                [nameof(A2AConnection.Endpoint)]));
        }

        return Task.CompletedTask;
    }

    private Task PopulateAsync(A2AConnection connection, JsonNode data)
    {
        _movedWithoutCredential.Remove(connection);

        var endpoint = data[nameof(A2AConnection.Endpoint)]?.ToString();

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            endpoint = connection.Endpoint;
        }

        var node = GetMetadataNode(data);
        var moved = !CredentialDestination.IsSameServer(connection.Endpoint, endpoint);

        if (node is null && !moved)
        {
            connection.Endpoint = endpoint;

            return Task.CompletedTask;
        }

        var stored = connection.GetOrCreate<A2AConnectionMetadata>();
        var metadata = ReadMetadata(node, stored);

        // The OAuth 2.0 credentials are sent to the token endpoint, so they stay with that server too.
        moved = ConnectionAuthServers.HasMoved(
            stored.AuthenticationType,
            connection.Endpoint,
            stored.OAuth2TokenEndpoint,
            metadata.AuthenticationType,
            endpoint,
            metadata.OAuth2TokenEndpoint);

        // A secret the data names takes the place of the stored value, so that credential is given again.
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(data[nameof(A2AConnection.Properties)] as JsonObject).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dropped = false;

        metadata.ApiKey = ProtectOrReuse(nameof(metadata.ApiKey), metadata.ApiKey, stored.ApiKey, ClientAuthenticationType.ApiKey);
        metadata.BasicPassword = ProtectOrReuse(nameof(metadata.BasicPassword), metadata.BasicPassword, stored.BasicPassword, ClientAuthenticationType.Basic);
        metadata.OAuth2ClientSecret = ProtectOrReuse(nameof(metadata.OAuth2ClientSecret), metadata.OAuth2ClientSecret, stored.OAuth2ClientSecret, ClientAuthenticationType.OAuth2ClientCredentials);
        metadata.OAuth2PrivateKey = ProtectOrReuse(nameof(metadata.OAuth2PrivateKey), metadata.OAuth2PrivateKey, stored.OAuth2PrivateKey, ClientAuthenticationType.OAuth2PrivateKeyJwt);
        metadata.OAuth2ClientCertificate = ProtectOrReuse(nameof(metadata.OAuth2ClientCertificate), metadata.OAuth2ClientCertificate, stored.OAuth2ClientCertificate, ClientAuthenticationType.OAuth2Mtls);

        // A certificate may have no password, so its absence alone is not a credential to enter again.
        metadata.OAuth2ClientCertificatePassword = ProtectOrReuse(nameof(metadata.OAuth2ClientCertificatePassword), metadata.OAuth2ClientCertificatePassword, stored.OAuth2ClientCertificatePassword, ClientAuthenticationType.OAuth2Mtls, isOptional: true);
        metadata.AdditionalHeaders = ReuseHeaders(metadata, stored);

        // A secret the connection names is a stored credential too. One of another way to sign in isn't kept, like its value.
        var credentials = ConnectionAuthServers.GetCredentials(metadata.AuthenticationType);
        var removed = connection.RemoveMovedSecretNames(data, credential => moved || !credentials.Contains(credential, StringComparer.OrdinalIgnoreCase));

        dropped |= credentials.Count > 0 && removed.Contains(credentials[0], StringComparer.OrdinalIgnoreCase);

        if (moved && removed.Count > 0)
        {
            _logger.LogWarning("A recipe moved the A2A connection '{ConnectionName}' to another server without giving its credential again. It no longer uses the secret it named, because a credential is only sent where it was entered for.", connection.DisplayText.SanitizeLogValue());
        }

        connection.Put(metadata);

        // Last, because an error above leaves the connection as it was: never the new address with the stored credential.
        connection.Endpoint = endpoint;

        if (dropped)
        {
            _movedWithoutCredential.Add(connection);
        }

        return Task.CompletedTask;

        string ProtectOrReuse(string credential, string newValue, string storedValue, ClientAuthenticationType authenticationType, bool isOptional = false)
        {
            if (named.Contains(credential))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(newValue))
            {
                return _dataProtectionProvider.ProtectSetting(A2AConstants.DataProtectionPurpose, newValue);
            }

            // Only the credential of the way the connection signs in is kept, as in the editor.
            if (string.IsNullOrWhiteSpace(storedValue) || metadata.AuthenticationType != authenticationType)
            {
                return null;
            }

            dropped |= moved && !isOptional;

            return moved ? null : storedValue;
        }

        // The values of headers may be tokens, so a header without a value keeps the stored one, as a blank credential
        // does.
        Dictionary<string, string> ReuseHeaders(A2AConnectionMetadata next, A2AConnectionMetadata current)
        {
            if (next.AuthenticationType != ClientAuthenticationType.CustomHeaders || current.AdditionalHeaders is not { Count: > 0 })
            {
                return next.AdditionalHeaders;
            }

            if (next.AdditionalHeaders is null)
            {
                dropped |= moved;

                return moved ? null : current.AdditionalHeaders;
            }

            var headers = new Dictionary<string, string>(next.AdditionalHeaders);

            foreach (var (name, value) in next.AdditionalHeaders)
            {
                if (string.IsNullOrWhiteSpace(value) && current.AdditionalHeaders.TryGetValue(name, out var storedValue))
                {
                    dropped |= moved;
                    headers[name] = moved ? null : storedValue;
                }
            }

            return headers;
        }
    }

    private static A2AConnectionMetadata ReadMetadata(JsonObject node, A2AConnectionMetadata stored)
    {
        // Data that only moves the connection leaves how it signs in as it is.
        var metadata = node is null
            ? JsonSerializer.SerializeToNode(stored, ExtensibleEntityExtensions.JsonSerializerOptions).Deserialize<A2AConnectionMetadata>(ExtensibleEntityExtensions.JsonSerializerOptions)
            : node.Deserialize<A2AConnectionMetadata>(ExtensibleEntityExtensions.JsonSerializerOptions);

        if (node is null)
        {
            // The stored credentials are protected already, and come back only when they may be reused.
            metadata.ApiKey = null;
            metadata.BasicPassword = null;
            metadata.OAuth2ClientSecret = null;
            metadata.OAuth2PrivateKey = null;
            metadata.OAuth2ClientCertificate = null;
            metadata.OAuth2ClientCertificatePassword = null;
            metadata.AdditionalHeaders = null;

            return metadata;
        }

        // Data without these keeps the stored ones: another way to sign in, or no token server, would drop the credential.
        if (!HasMember(node, nameof(A2AConnectionMetadata.AuthenticationType)))
        {
            metadata.AuthenticationType = stored.AuthenticationType;
        }

        if (string.IsNullOrWhiteSpace(metadata.OAuth2TokenEndpoint))
        {
            metadata.OAuth2TokenEndpoint = stored.OAuth2TokenEndpoint;
        }

        return metadata;
    }

    private static JsonObject GetMetadataNode(JsonNode data)
    {
        if (data[nameof(A2AConnection.Properties)] is not JsonObject properties)
        {
            return null;
        }

        var node = properties
            .FirstOrDefault(property => string.Equals(property.Key, nameof(A2AConnectionMetadata), StringComparison.OrdinalIgnoreCase))
            .Value as JsonObject;

        return node is { Count: > 0 } ? node : null;
    }

    private static bool HasMember(JsonObject node, string name)
        => node.Any(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase) && property.Value is not null);
}
