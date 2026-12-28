using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Jobs;
using CrestApps.OrchardCore.AI.Agent.Jobs.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list the jobs and start a run of one, when the Jobs feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Jobs)]
public sealed class JobsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public JobsToolsStartup(IStringLocalizer<JobsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListJobsTool>(ListJobsTool.TheName)
            .WithTitle(S["List jobs"])
            .WithDescription(S["Lists the site's jobs, which do most of its background work, with their schedules, next start and last run; pass a job name or a run ID to also get the result and log of that run. Use it to answer why a job did not run or failed."])
            .WithCategory(S["Jobs"])
            .AsRead()
            .RequirePermission(OrchardCorePermissions.ViewJobs)
            .Selectable();

        // A job can send mass messages, charge cards or purge data: running one outside its schedule asks first.
        services.AddCoreAITool<RunJobTool>(RunJobTool.TheName)
            .WithTitle(S["Run job"])
            .WithDescription(S["Queues a run of one of the site's jobs now, outside its schedule. It returns once the run is queued, with its run ID; use listJobs with that ID afterwards to see the result."])
            .WithCategory(S["Jobs"])
            .AsDestructive()
            .RequirePolicy<RunJobPolicy>()
            .Selectable();
    }
}
