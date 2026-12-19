using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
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
    private const string SettingsStepName = "Settings";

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
        if (!string.Equals(context?.Name, SettingsStepName, StringComparison.OrdinalIgnoreCase) ||
            context.Step?[nameof(McpServerSettings)] is null ||
            ShellScope.Services?.GetService<ISiteService>() is not { } siteService)
        {
            return;
        }

        if (McpServerApiKeys.IsTooShort(context.Step[nameof(McpServerSettings)]?[nameof(McpServerSettings.ApiKey)]?.ToString()))
        {
            _logger.LogWarning("The recipe '{RecipeName}' sets an MCP server API key with fewer than {MinimumLength} characters. Replace it with a longer, random key on the MCP server settings page.", context.RecipeDescriptor?.Name, McpServerApiKeys.MinimumLength);
        }

        await McpServerApiKeys.ProtectStoredKeyAsync(siteService);
    }

    public Task RecipeExecutedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    public Task ExecutionFailedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;
}
