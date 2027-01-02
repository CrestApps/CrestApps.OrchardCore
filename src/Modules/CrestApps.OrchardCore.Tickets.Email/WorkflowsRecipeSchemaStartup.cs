using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Email.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Describes the workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TicketEmailAddressChangedEventSchema>()
            .AddWorkflowActivitySchema<TicketEmailReceivedEventSchema>()
            .AddWorkflowActivitySchema<SetTicketEmailAddressEnabledTaskSchema>();
}
