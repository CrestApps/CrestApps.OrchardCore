using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

/// <summary>
/// The Projects section, with the Project Portal on.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Projects.ProjectsConstants.Features.Portal)]
public sealed class ProjectsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProfessionalServicesPortalPage(ProfessionalServicesPortalConstants.Sections.Projects, LocalizationSource.Create<ProjectsStartup>("Projects"), LocalizationSource.Create<ProjectsStartup>("Your organization's projects: their milestones, and change orders to approve."), "fa-solid fa-diagram-project", "~/account/projects", position: 80, accountMenuPosition: "43");
}
