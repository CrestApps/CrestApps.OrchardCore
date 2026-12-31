using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp;

/// <summary>
/// Keeps the Audit Trail events of the tools MCP clients call when the work of a call is undone. The log needs no help: it is
/// not written with the work, so without the Audit Trail each call is logged at once.
/// </summary>
[Feature(McpPermissions.Feature.Server)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class McpServerAuditStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<IAIToolAuditSink>(services, (serviceProvider, inner) => new McpRequestAuditSink(
            inner,
            serviceProvider.GetRequiredService<IUserAccessor>(),
            serviceProvider.GetRequiredService<ILogger<McpRequestAuditSink>>()));
    }
}
