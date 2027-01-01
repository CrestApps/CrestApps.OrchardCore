using System.Text.Json.Nodes;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Options;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Recipes;

/// <summary>
/// A recipe's Settings step stores the MCP server settings as given. This handler of the same step runs after it: it
/// replaces a key in plain text with its hash and has the server use the new settings at once. The editor refuses a key
/// shorter than <see cref="McpServerApiKeys.MinimumLength"/>; a recipe's key is still imported, with a warning in the log.
/// </summary>
/// <remarks>
/// A handler of the step and not of the recipe's events: Orchard Core finds the handlers of a step when the step runs, so
/// this one also works in the recipe that turns the MCP server on.
/// </remarks>
internal sealed class McpServerSettingsStep : NamedRecipeStepHandler
{
    private readonly ISiteService _siteService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerSettingsStep"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="dataProtectionProvider">The provider an earlier version encrypted the key with.</param>
    /// <param name="optionsUpdateNotifier">Tells the server that its options changed.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="logger">The logger, to warn about a short key.</param>
    public McpServerSettingsStep(
        ISiteService siteService,
        IDataProtectionProvider dataProtectionProvider,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IServiceProvider serviceProvider,
        ILogger<McpServerSettingsStep> logger)
        : base("Settings")
    {
        _siteService = siteService;
        _dataProtectionProvider = dataProtectionProvider;
        _optionsUpdateNotifier = optionsUpdateNotifier;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        if (context.GetSettings(nameof(McpServerSettings)) is not { } settings)
        {
            return;
        }

        if (McpServerApiKeys.IsTooShort((settings as JsonObject)?.FirstOrDefault(member => string.Equals(member.Key, nameof(McpServerSettings.ApiKey), StringComparison.OrdinalIgnoreCase)).Value?.ToString()))
        {
            _logger.LogWarning("The recipe '{RecipeName}' sets an MCP server API key with fewer than {MinimumLength} characters. Replace it with a longer, random key on the MCP server settings page.", context.RecipeDescriptor?.Name, McpServerApiKeys.MinimumLength);
        }

        await McpServerApiKeys.ProtectStoredKeyAsync(_siteService, _dataProtectionProvider, _logger);

        var secret = new StoredSecret(null, (await _siteService.GetSettingsAsync<McpServerSettings>()).ApiKeySecretName);

        if (secret.IsSet && McpServerApiKeys.IsTooShort(await _serviceProvider.ReadSecretAsync(McpServerSettings.ProtectionPurpose, secret, _logger)))
        {
            _logger.LogWarning("The recipe '{RecipeName}' keeps the MCP server API key in a secret with fewer than {MinimumLength} characters. Replace the secret with a longer, random key.", context.RecipeDescriptor?.Name, McpServerApiKeys.MinimumLength);
        }

        _optionsUpdateNotifier.RequestUpdate<McpServerOptions>();
    }
}
