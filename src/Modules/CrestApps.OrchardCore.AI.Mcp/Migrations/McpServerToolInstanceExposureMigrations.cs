using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Migrations;

/// <summary>
/// Turns on "Expose to MCP" for the tool instances the MCP server settings list by name, so the instances an
/// administrator exposed stay exposed now that each instance says so itself. "Expose all tools" does not count.
/// </summary>
internal sealed class McpServerToolInstanceExposureMigrations : DataMigration
{
    /// <summary>
    /// Opens the listed instances once, when the feature's migrations first run.
    /// </summary>
    /// <returns>The version.</returns>
    public static int Create()
    {
        ShellScope.AddDeferredTask(async scope =>
        {
            var site = await scope.ServiceProvider.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
            var settings = site.GetOrCreate<McpServerSettings>();

            await AIToolInstanceExposureMigration.ExposeListedInstancesAsync(scope.ServiceProvider, settings.Tools, access => access.ExposeToMcp = true);
        });

        return 1;
    }
}
