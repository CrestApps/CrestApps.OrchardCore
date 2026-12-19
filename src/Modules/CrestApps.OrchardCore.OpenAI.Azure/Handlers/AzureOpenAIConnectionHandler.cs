using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OpenAI.Azure.Handlers;

/// <summary>
/// Handles events for azure open AI connection.
/// </summary>
public sealed class AzureOpenAIConnectionHandler : IAIProviderConnectionHandler
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureOpenAIConnectionHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public AzureOpenAIConnectionHandler(
        IServiceProvider serviceProvider,
        ILogger<AzureOpenAIConnectionHandler> logger)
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
        if (!string.Equals(context.Connection.ClientName, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return;
        }

        var metadataNode = context.ExportData["Properties"]?[nameof(AzureConnectionMetadata)]?.AsObject();

        if (metadataNode == null || metadataNode.Count == 0)
        {
            return;
        }

        // Always set the API key to an empty string during export to prevent accidental exposure.
        metadataNode[nameof(AzureConnectionMetadata.ApiKey)] = string.Empty;

        context.ExportData["Properties"][nameof(AzureConnectionMetadata)] = metadataNode;
    }

    /// <summary>
    /// Initializes the ializing.
    /// </summary>
    /// <param name="context">The context.</param>
    public void Initializing(InitializingAIProviderConnectionContext context)
    {
        if (!string.Equals(context.Connection.ClientName, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return;
        }

        if (!context.Connection.TryGet<AzureConnectionMetadata>(out var metadata))
        {
            return;
        }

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
