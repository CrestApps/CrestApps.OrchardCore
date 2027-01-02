using CrestApps.Core.Services;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The schemas of the escalation chain workflow activities.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class EscalationsWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TicketEscalationChainCreatedEventSchema>()
            .AddWorkflowActivitySchema<TicketEscalationChainUpdatedEventSchema>()
            .AddWorkflowActivitySchema<TicketEscalationChainDeletedEventSchema>()
            .AddWorkflowActivitySchema<TicketEscalationStepRunEventSchema>()
            .AddWorkflowActivitySchema<SetTicketEscalationChainTaskSchema>()
            .AddWorkflowActivitySchema<RunTicketEscalationTaskSchema>();
}
