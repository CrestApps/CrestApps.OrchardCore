using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Recipes;

/// <summary>
/// A recipe's Settings step stores the MCP server settings as given, so a key it carries in plain text is replaced with
/// its hash right after the step. The editor refuses a key shorter than <see cref="McpServerApiKeys.MinimumLength"/>; a
/// recipe's key is still imported, with a warning in the log.
/// </summary>
internal sealed class McpServerApiKeyRecipeEvents : IRecipeEventHandler
{
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpServerApiKeyRecipeEvents"/> class.
    /// </summary>
    /// <param name="logger">The logger, to warn about a short key.</param>
    public McpServerApiKeyRecipeEvents(ILogger<McpServerApiKeyRecipeEvents> logger)
    {
        _logger = logger;
    }

    public Task RecipeExecutingAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    public Task RecipeStepExecutingAsync(RecipeExecutionContext context)
        => Task.CompletedTask;

    public async Task RecipeStepExecutedAsync(RecipeExecutionContext context)
    {
        if (context.GetSettings(nameof(McpServerSettings)) is not { } settings ||
            ShellScope.Services?.GetService<ISiteService>() is not { } siteService)
        {
            return;
        }

        if (McpServerApiKeys.IsTooShort((settings as JsonObject)?.FirstOrDefault(member => string.Equals(member.Key, nameof(McpServerSettings.ApiKey), StringComparison.OrdinalIgnoreCase)).Value?.ToString()))
        {
            _logger.LogWarning("The recipe '{RecipeName}' sets an MCP server API key with fewer than {MinimumLength} characters. Replace it with a longer, random key on the MCP server settings page.", context.RecipeDescriptor?.Name, McpServerApiKeys.MinimumLength);
        }

        var secret = new StoredSecret(null, (await siteService.GetSettingsAsync<McpServerSettings>()).ApiKeySecretName);

        if (secret.IsSet && McpServerApiKeys.IsTooShort(await ShellScope.Services.ReadSecretAsync(McpServerSettings.ProtectionPurpose, secret, _logger)))
        {
            _logger.LogWarning("The recipe '{RecipeName}' keeps the MCP server API key in a secret with fewer than {MinimumLength} characters. Replace the secret with a longer, random key.", context.RecipeDescriptor?.Name, McpServerApiKeys.MinimumLength);
        }

        await McpServerApiKeys.ProtectStoredKeyAsync(siteService, ShellScope.Services.GetRequiredService<IDataProtectionProvider>(), _logger);
    }

    public Task RecipeExecutedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    public Task ExecutionFailedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;
}
