using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.AI.Mcp;

/// <summary>
/// Lets the scope of an MCP request notice what its tools commit themselves. Every other scope gets its session as it is.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
public sealed class McpServerSessionStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // A service scope that a tool opens inside the scope of the request has a session, and commits, of its own.
        ServiceDecorators.Decorate<ISession>(services, (serviceProvider, inner) => inner is not null && ShellScope.GetFeature<McpRequestChanges>() is { } changes && ReferenceEquals(serviceProvider, ShellScope.Services)
            ? new McpRequestSession(inner, changes, ShellScope.GetFeature<McpHeldAuditRecords>())
            : inner);
    }
}
