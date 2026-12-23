using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OpenAI.Handlers;

internal sealed class OpenAIProviderConnectionSettingsHandler : CatalogEntryHandlerBase<AIProviderConnection>
{
    private readonly StoredApiKeys<AIProviderConnection> _storedKeys = new();
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAIProviderConnectionSettingsHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OpenAIProviderConnectionSettingsHandler(
        IDataProtectionProvider dataProtectionProvider,
        ILogger<OpenAIProviderConnectionSettingsHandler> logger,
        IStringLocalizer<OpenAIProviderConnectionHandler> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    public override Task LoadedAsync(LoadedContext<AIProviderConnection> context, CancellationToken cancellationToken = default)
    {
        // Whatever the connection's source is now, so switching the source away and back does not lose track of the key.
        var metadata = context.Model.TryGet<OpenAIConnectionMetadata>(out var stored) ? stored : null;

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
        if (!string.Equals(context.Model.Source, OpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        var metadata = context.Model.GetOrCreate<OpenAIConnectionMetadata>();

        if (metadata.Endpoint is null)
        {
            context.Result.Fail(new ValidationResult(S["No or invalid endpoint value given the OpenAI connection."], [nameof(OpenAIConnectionMetadata.Endpoint)]));
        }

        if (!context.Model.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey).IsSet)
        {
            context.Result.Fail(new ValidationResult(S["ApiKey is required for OpenAI connection."], [nameof(OpenAIConnectionMetadata.ApiKey)]));
        }

        return Task.CompletedTask;
    }

    private void KeepKeyWithItsServer(AIProviderConnection connection, JsonNode data)
    {
        var metadata = connection.TryGet<OpenAIConnectionMetadata>(out var current) ? current : null;

        _storedKeys.KeepSecretWithItsServer(connection, metadata?.Endpoint?.ToString(), data, _logger, OpenAIConstants.ClientName);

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
        if (!string.Equals(connection.Source, OpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        var metadataNode = GetMetadataNode(data);

        if (metadataNode == null || metadataNode.Count == 0)
        {
            return Task.CompletedTask;
        }

        var metadata = connection.GetOrCreate<OpenAIConnectionMetadata>();

        var endpoint = metadataNode[nameof(metadata.Endpoint)]?.GetValue<string>();

        if (!string.IsNullOrEmpty(endpoint) && Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            metadata.Endpoint = uri;
        }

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

        CopyNode(data, result, nameof(OpenAIConnectionMetadata.Endpoint));
        CopyNode(data, result, nameof(OpenAIConnectionMetadata.ApiKey));

        var nested = data[nameof(AIProviderConnection.Properties)]?[nameof(OpenAIConnectionMetadata)]?.AsObject();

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
