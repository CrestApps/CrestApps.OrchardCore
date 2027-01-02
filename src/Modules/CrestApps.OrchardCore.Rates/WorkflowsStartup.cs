using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Starts workflows when work roles and rate cards change, and changes them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<WorkRoleChangedEvent, RatesEventDisplayDriver<WorkRoleChangedEvent>>();
        services.AddActivity<SetWorkRoleActiveTask, RatesTaskDisplayDriver<SetWorkRoleActiveTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleWorkflowHandler>());
        services.AddActivity<RateCardChangedEvent, RatesEventDisplayDriver<RateCardChangedEvent>>();
        services.AddActivity<SetRateCardStatusTask, RatesTaskDisplayDriver<SetRateCardStatusTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RateCard>, RateCardWorkflowHandler>());
    }
}
