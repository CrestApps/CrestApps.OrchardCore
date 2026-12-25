using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// Maps the projects JSON API, <c>api/projects/v1</c>.
/// </summary>
[Feature(ProjectsConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapProjectsApi();
}
