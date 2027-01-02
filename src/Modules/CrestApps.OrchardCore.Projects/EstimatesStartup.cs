using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Projects.Templates;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Turns the labor section of an accepted estimate into a project, when Estimates is on.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class EstimatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEstimateConversionTarget<ProjectEstimateConversionTarget>();
    }
}
