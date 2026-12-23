using System.Diagnostics.CodeAnalysis;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Mcp.Migrations;

/// <summary>
/// Replaces an MCP server API key that an older version stored in plain text with its hash. Clients keep sending the
/// same key.
/// </summary>
internal sealed class McpServerApiKeyMigrations : DataMigration
{
    /// <summary>
    /// Replaces the stored plain key with its hash.
    /// </summary>
    /// <returns>The version of the migration.</returns>
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Orchard Core looks the create step up as a public instance method.")]
    public int Create()
    {
        ShellScope.AddDeferredTask(scope => McpServerApiKeys.ProtectStoredKeyAsync(
            scope.ServiceProvider.GetRequiredService<ISiteService>(),
            scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>(),
            scope.ServiceProvider.GetRequiredService<ILogger<McpServerApiKeyMigrations>>()));

        return 1;
    }
}
