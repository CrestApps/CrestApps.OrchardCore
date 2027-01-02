using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects.Templates;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Describes the project template workflow activities to CrestApps Recipes.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<ProjectTemplateChangedEventSchema>()
            .AddWorkflowActivitySchema<CreateProjectFromTemplateTaskSchema>()
            .AddWorkflowActivitySchema<SetProjectTemplateActiveTaskSchema>();
    }
}
