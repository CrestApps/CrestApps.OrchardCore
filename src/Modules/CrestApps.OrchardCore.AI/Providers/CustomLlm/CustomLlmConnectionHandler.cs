using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Providers.CustomLlm;

/// <summary>
/// Reads the protected API key of a custom LLM connection when the connection is used.
/// </summary>
internal sealed class CustomLlmConnectionHandler : AIProviderConnectionHandlerBase
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomLlmConnectionHandler"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="logger">The logger.</param>
    public CustomLlmConnectionHandler(
        IDataProtectionProvider dataProtectionProvider,
        ILogger<CustomLlmConnectionHandler> logger)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override void Initializing(InitializingAIProviderConnectionContext context)
    {
        // A key in clear text, as the site's configuration gives it, is used as it is.
        if (!CustomLlmConnection.IsCustomLlm(context.Connection.Source) ||
            AIProviderConnectionsStep.IsConfigured(context.Connection) ||
            CustomLlmConnection.GetSetting(context.Connection, CustomLlmConnection.ApiKeyName) is not { } apiKey ||
            !ProtectedSettingExtensions.IsProtectedSetting(apiKey))
        {
            return;
        }

        // Blank when it can't be read, so the stored text is never sent in its place.
        context.Values[CustomLlmConnection.ApiKeyName] = _dataProtectionProvider.UnprotectSettingOrDefault(AIConstants.ConnectionProtectorName, apiKey, _logger, "custom LLM API key") ?? string.Empty;
    }
}
