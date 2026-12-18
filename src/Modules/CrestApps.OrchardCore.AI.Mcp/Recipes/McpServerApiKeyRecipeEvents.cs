using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Recipes;

/// <summary>
/// A recipe's Settings step stores the MCP server settings as given, so a key it carries in plain text is replaced with
/// its hash right after the step.
/// </summary>
internal sealed class McpServerApiKeyRecipeEvents : IRecipeEventHandler
{
    private const string SettingsStepName = "Settings";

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

        await McpServerApiKeys.ProtectStoredKeyAsync(siteService);
    }

    public Task RecipeExecutedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    public Task ExecutionFailedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;
}
