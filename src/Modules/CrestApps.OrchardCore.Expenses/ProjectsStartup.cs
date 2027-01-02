using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Integrations;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// With Projects on, the approved expenses charged to a project are a cost of it.
/// </summary>
[RequireFeatures(ProjectsConstants.Features.Projects)]
public sealed class ProjectsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddProjectCostSource<ProjectExpenseCostSource>();
    }
}
