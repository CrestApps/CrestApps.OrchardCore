using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The schemas of the recurring ticket workflow activities.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class RecurringWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<RecurringTicketScheduleCreatedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketScheduleUpdatedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketScheduleDeletedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketCreatedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketSkippedEventSchema>()
            .AddWorkflowActivitySchema<RunRecurringTicketScheduleTaskSchema>()
            .AddWorkflowActivitySchema<SetRecurringTicketScheduleTaskSchema>();
}
