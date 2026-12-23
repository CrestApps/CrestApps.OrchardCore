using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OpenAI.Azure.Handlers;

internal sealed class AzureOpenAIConnectionSettingsHandler : CatalogEntryHandlerBase<AIProviderConnection>
{
    private const string _legacyAzureConnectionMetadataPropertyName = "AzureOpenAIConnectionMetadata";

    private readonly StoredApiKeys<AIProviderConnection> _storedKeys = new();
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureOpenAIConnectionSettingsHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureOpenAIConnectionSettingsHandler(
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AzureOpenAIConnectionSettingsHandler> logger,
        IStringLocalizer<AzureOpenAIConnectionHandler> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    public override Task LoadedAsync(LoadedContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
    {
        // Whatever the connection's source is now, so switching the source away and back does not lose track of the key.
        var metadata = context.Model.TryGet<AzureConnectionMetadata>(out var stored) ? stored : null;

        _storedKeys.Remember(context.Model, metadata?.Endpoint?.ToString(), metadata?.ApiKey, context.Model.Source);

        return Task.CompletedTask;
    }

    public override Task InitializingAsync(InitializingContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data);

    public override async Task UpdatingAsync(UpdatingContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
    {
        await PopulateAsync(context.Model, context.Data);

        KeepKeyWithItsServer(context.Model, context.Data);
    }

    public override Task ValidatingAsync(ValidatingContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(context.Model.Source, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        if (!context.Model.TryGet<AzureConnectionMetadata>(out var metadata) || metadata.Endpoint is null)
        {
            context.Result.Fail(new ValidationResult(S["Endpoint is required for Azure OpenAI connections."], [nameof(AzureConnectionMetadata.Endpoint)]));
        }

        if (context.Model.TryGet<AzureConnectionMetadata>(out metadata) &&
            metadata.AuthenticationType == AzureAuthenticationType.ApiKey &&
            !context.Model.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey).IsSet)
        {
            context.Result.Fail(new ValidationResult(S["ApiKey is required when using ApiKey authentication."], [nameof(AzureConnectionMetadata.ApiKey)]));
        }

        return Task.CompletedTask;
    }

    private void KeepKeyWithItsServer(AIProviderConnection connection, JsonNode data)
    {
        var metadata = connection.TryGet<AzureConnectionMetadata>(out var current) ? current : null;

        _storedKeys.KeepSecretWithItsServer(connection, metadata?.Endpoint?.ToString(), data, _logger, AzureOpenAIConstants.ClientName);

        if (metadata is null)
        {
            return;
        }

        var apiKey = _storedKeys.GetKeyToSave(connection, metadata.Endpoint?.ToString(), metadata.ApiKey, _logger, data);

        if (string.Equals(apiKey, metadata.ApiKey, StringComparison.Ordinal))
        {
            return;
        }

        metadata.ApiKey = apiKey;

        connection.Put(metadata);
    }

    private Task PopulateAsync(AIProviderConnection connection, JsonNode data)
    {
        if (!string.Equals(connection.Source, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        var metadataNode = GetMetadataNode(data);

        if (metadataNode == null || metadataNode.Count == 0)
        {
            return Task.CompletedTask;
        }

        var metadata = connection.GetOrCreate<AzureConnectionMetadata>();

        var endpoint = metadataNode[nameof(metadata.Endpoint)]?.GetValue<string>();

        if (endpoint is not null && Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            metadata.Endpoint = uri;
        }

        metadata.AuthenticationType = metadataNode[nameof(metadata.AuthenticationType)]?.GetEnumValue<AzureAuthenticationType>()
        ?? AzureAuthenticationType.Default;

        var identityId = metadataNode[nameof(metadata.IdentityId)]?.GetValue<string>()?.Trim();
        metadata.IdentityId = string.IsNullOrEmpty(identityId) ? null : identityId;

        var apiKey = metadataNode[nameof(metadata.ApiKey)]?.GetValue<string>();

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            var protector = _dataProtectionProvider.CreateProtector(AIConstants.ConnectionProtectorName);

            metadata.ApiKey = protector.Protect(apiKey);

            // A key the recipe brings is the one to use, not the secret the connection referenced before.
            connection.SetSecretName(nameof(metadata.ApiKey), null);
        }

        connection.Put(metadata);

        return Task.CompletedTask;
    }

    private static JsonObject GetMetadataNode(JsonNode data)
    {
        JsonObject result = [];

        CopyNode(data, result, nameof(AzureConnectionMetadata.Endpoint));
        CopyNode(data, result, nameof(AzureConnectionMetadata.AuthenticationType));
        CopyNode(data, result, nameof(AzureConnectionMetadata.ApiKey));
        CopyNode(data, result, nameof(AzureConnectionMetadata.IdentityId));

        var nested =
            data[nameof(AIProviderConnection.Properties)]?[nameof(AzureConnectionMetadata)]?.AsObject() ??
            data[nameof(AIProviderConnection.Properties)]?[_legacyAzureConnectionMetadataPropertyName]?.AsObject();

        if (nested != null)
        {
            foreach (var property in nested)
            {
                result[property.Key] = property.Value?.DeepClone();
            }
        }

        return result.Count == 0 ? null : result;
    }

    private static void CopyNode(JsonNode source, JsonObject destination, string propertyName)
    {
        if (source[propertyName] is JsonNode node)
        {
            destination[propertyName] = node.DeepClone();
        }
    }
}
