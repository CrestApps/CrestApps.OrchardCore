using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.AI.Mcp;

/// <summary>
/// Registers what completes a recipe's Settings step for the MCP server, after every other handler of that step: it reads
/// the settings Orchard Core's own handler stored.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class ServerSettingsRecipeStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MaxValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<McpServerSettingsStep>();
    }
}
