using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.AuditTrail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Records AI tool calls, refusals and the tools not offered in the Audit Trail, under the "AI tools" category, while
/// the Audit Trail feature is on. The log keeps getting them too.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AIToolsAuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, AIToolsAuditTrailEvents>();

        // The Audit Trail manager is scoped, so the sink is too; CrestApps.Core resolves the sink from the scope of the
        // call. The logging sink it wraps stays a singleton.
        services.TryAddSingleton<LoggingAIToolAuditSink>();
        services.Replace(ServiceDescriptor.Scoped<IAIToolAuditSink, AuditTrailAIToolAuditSink>());
    }
}
