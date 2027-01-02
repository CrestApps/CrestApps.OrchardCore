using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// The projects of a customer's accounts in the client portal.
/// </summary>
[Feature(ProjectsConstants.Features.Portal)]
public sealed class PortalStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.TryAddScoped<CrestApps.OrchardCore.Projects.Core.Services.ProjectPortalService>();
}
