using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The schemas of the ticket template workflow activities.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TicketTemplateCreatedEventSchema>()
            .AddWorkflowActivitySchema<TicketTemplateUpdatedEventSchema>()
            .AddWorkflowActivitySchema<TicketTemplateDeletedEventSchema>()
            .AddWorkflowActivitySchema<CreateTicketFromTemplateTaskSchema>();
}
