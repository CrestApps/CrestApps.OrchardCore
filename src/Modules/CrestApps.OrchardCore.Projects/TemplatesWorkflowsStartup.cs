using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Templates;
using CrestApps.OrchardCore.Projects.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Starts workflows when project templates change, and makes projects from them in tasks.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ProjectTemplateChangedEvent, ProjectsEventDisplayDriver<ProjectTemplateChangedEvent>>();
        services.AddActivity<CreateProjectFromTemplateTask, ProjectsTaskDisplayDriver<CreateProjectFromTemplateTask>>();
        services.AddActivity<SetProjectTemplateActiveTask, ProjectsTaskDisplayDriver<SetProjectTemplateActiveTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectTemplate>, ProjectTemplateWorkflowHandler>());
    }
}
