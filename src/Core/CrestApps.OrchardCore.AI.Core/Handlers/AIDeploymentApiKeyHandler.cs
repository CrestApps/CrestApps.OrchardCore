using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Keeps the API key of a deployment that carries its own connection settings, such as an Azure Speech one, with the
/// server it was entered for when a recipe updates the deployment, and protects a key the recipe gives in clear text.
/// Register it after the handlers that merge the recipe's JSON into the deployment, so it sees the merged address and key.
/// </summary>
public sealed class AIDeploymentApiKeyHandler : CatalogEntryHandlerBase<AIDeployment>
{
    private const string EndpointProperty = "Endpoint";
    private const string ApiKeyProperty = "ApiKey";

    private readonly StoredApiKeys<AIDeployment> _storedKeys = new();
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly AIDeploymentAddressOptions _addressOptions;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIDeploymentApiKeyHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="addressOptions">The addresses the providers use when a deployment names none.</param>
    /// <param name="logger">The logger.</param>
    public AIDeploymentApiKeyHandler(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<AIDeploymentAddressOptions> addressOptions,
        ILogger<AIDeploymentApiKeyHandler> logger)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _addressOptions = addressOptions.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    public override Task LoadedAsync(LoadedContext<AIDeployment> context, CancellationToken cancellationToken = default)
    {
        _storedKeys.Remember(context.Model, GetAddress(context.Model), GetProperty(context.Model, ApiKeyProperty));

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<AIDeployment> context, CancellationToken cancellationToken = default)
    {
        SaveKey(context.Model, GetProperty(context.Model, ApiKeyProperty));

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<AIDeployment> context, CancellationToken cancellationToken = default)
    {
        var deployment = context.Model;
        var apiKey = _storedKeys.GetKeyToSave(deployment, GetAddress(deployment), GetProperty(deployment, ApiKeyProperty), _logger, context.Data);

        SaveKey(deployment, apiKey);
        _storedKeys.KeepSecretWithItsServer(deployment, GetAddress(deployment), context.Data, _logger);

        return Task.CompletedTask;
    }

    // The editors and the migrations give the key protected, so only a key in clear text is protected here.
    private void SaveKey(AIDeployment deployment, string apiKey)
    {
        if (ProtectedSettingExtensions.HasSecret(apiKey))
        {
            apiKey = _dataProtectionProvider.ProtectSettingOnce(AIConstants.ConnectionProtectorName, apiKey);
        }

        if (string.Equals(apiKey, GetProperty(deployment, ApiKeyProperty), StringComparison.Ordinal))
        {
            return;
        }

        foreach (var name in deployment.Properties.Keys.Where(name => IsProperty(name, ApiKeyProperty)).ToArray())
        {
            deployment.Properties.Remove(name);
        }

        if (apiKey is not null)
        {
            deployment.Properties[ApiKeyProperty] = apiKey;
        }
    }

    // Without an endpoint of its own, a deployment sends its key to its provider's default address, which the provider's
    // module gives. One that isn't given is compared by name, so leaving it for a given address counts as a move.
    private string GetAddress(AIDeployment deployment)
    {
        var endpoint = GetProperty(deployment, EndpointProperty);

        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            return endpoint;
        }

        return deployment.ClientName is { } clientName && _addressOptions.DefaultAddresses.TryGetValue(clientName, out var address)
            ? address
            : $"the default address of {deployment.ClientName}";
    }

    // Read as the provider reads it: ignoring case, and the last one wins when a recipe wrote the name in another case.
    private static string GetProperty(AIDeployment deployment, string name)
        => deployment.Properties?.LastOrDefault(property => IsProperty(property.Key, name)).Value?.ToString();

    private static bool IsProperty(string key, string name)
        => string.Equals(key, name, StringComparison.OrdinalIgnoreCase);
}
