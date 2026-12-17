using CrestApps.Core;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AzureAIInference.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AzureAIInference.Handlers;

/// <summary>
/// Handles events for azure AI inference connection.
/// </summary>
public sealed class AzureAIInferenceConnectionHandler : IAIProviderConnectionHandler
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureAIInferenceConnectionHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public AzureAIInferenceConnectionHandler(
        IServiceProvider serviceProvider,
        ILogger<AzureAIInferenceConnectionHandler> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Performs the exporting operation.
    /// </summary>
    /// <param name="context">The context.</param>
    public void Exporting(ExportingAIProviderConnectionContext context)
    {
        if (!string.Equals(context.Connection.ClientName, AzureAIInferenceConstants.ClientName, StringComparison.Ordinal))
        {
            return;
        }

        var metadataNode = context.ExportData["Properties"]?[nameof(AzureAIInferenceConnectionMetadata)]?.AsObject();

        if (metadataNode == null || metadataNode.Count == 0)
        {
            return;
        }

        // Always set the API key to an empty string during export to prevent accidental exposure.
        metadataNode[nameof(AzureAIInferenceConnectionMetadata.ApiKey)] = string.Empty;

        context.ExportData["Properties"][nameof(AzureAIInferenceConnectionMetadata)] = metadataNode;
    }

    /// <summary>
    /// Initializes the ializing.
    /// </summary>
    /// <param name="context">The context.</param>
    public void Initializing(InitializingAIProviderConnectionContext context)
    {
        if (!string.Equals(context.Connection.ClientName, AzureAIInferenceConstants.ClientName, StringComparison.Ordinal))
        {
            return;
        }

        if (!context.Connection.Has<AzureAIInferenceConnectionMetadata>())
        {
            return;
        }

        var metadata = context.Connection.GetOrCreate<AzureAIInferenceConnectionMetadata>();

        context.Values["Endpoint"] = metadata.Endpoint?.ToString();
        context.Values["AuthenticationType"] = metadata.AuthenticationType.ToString();
        context.Values["IdentityId"] = metadata.IdentityId;

        var apiKey = _serviceProvider.ReadSecret(AIConstants.ConnectionProtectorName, context.Connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey), _logger);

        if (!string.IsNullOrEmpty(apiKey))
        {
            context.Values["ApiKey"] = apiKey;
        }
    }
}
