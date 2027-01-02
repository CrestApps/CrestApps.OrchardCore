using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Suggestions.AuditTrail;

/// <summary>
/// Records decisions on AI suggestions in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, AISuggestionsAuditTrailEvents>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAISuggestionObserver, AISuggestionAuditTrailObserver>());
    }
}
