using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OpenAI.Handlers;

/// <summary>
/// Handles events for open AI provider connection.
/// </summary>
public sealed class OpenAIProviderConnectionHandler : IAIProviderConnectionHandler
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAIProviderConnectionHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger.</param>
    public OpenAIProviderConnectionHandler(
        IServiceProvider serviceProvider,
        ILogger<OpenAIProviderConnectionHandler> logger)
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
        if (!string.Equals(context.Connection.ClientName, OpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return;
        }

        var metadataNode = context.ExportData["Properties"]?[nameof(OpenAIConnectionMetadata)]?.AsObject();

        if (metadataNode == null || metadataNode.Count == 0)
        {
            return;
        }

        // Always set the API key to an empty string during export to prevent accidental exposure.
        metadataNode[nameof(OpenAIConnectionMetadata.ApiKey)] = string.Empty;

        context.ExportData["Properties"][nameof(OpenAIConnectionMetadata)] = metadataNode;
    }

    /// <summary>
    /// Initializes the ializing.
    /// </summary>
    /// <param name="context">The context.</param>
    public void Initializing(InitializingAIProviderConnectionContext context)
    {
        if (!string.Equals(context.Connection.ClientName, OpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return;
        }

        if (!context.Connection.Has<OpenAIConnectionMetadata>())
        {
            return;
        }

        var metadata = context.Connection.GetOrCreate<OpenAIConnectionMetadata>();

        var apiKey = _serviceProvider.ReadSecret(AIConstants.ConnectionProtectorName, context.Connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey), _logger);

        if (!string.IsNullOrEmpty(apiKey))
        {
            context.Values["ApiKey"] = apiKey;
        }

        context.Values["Endpoint"] = metadata.Endpoint?.ToString();
    }
}
