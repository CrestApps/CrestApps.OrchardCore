using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Drivers;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Templates;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Registers project templates: their pages, editor and menu item.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
public sealed class TemplatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<ProjectTemplate, ProjectTemplateDisplayDriver>();
        services.AddNavigationProvider<ProjectTemplatesAdminMenu>();
    }
}
