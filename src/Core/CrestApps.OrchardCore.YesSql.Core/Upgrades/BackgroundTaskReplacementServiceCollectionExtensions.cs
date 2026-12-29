using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the background tasks that became jobs.
/// </summary>
public static class BackgroundTaskReplacementServiceCollectionExtensions
{
    /// <summary>
    /// Tells which background task a job replaced, so the job starts with the schedule the task had, or turned off as the
    /// task was. A job that never was a background task
    /// calls <see cref="JobRunLimitServiceCollectionExtensions.AddJobRunLimit"/> instead.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="taskName">The full type name of the background task, which its settings were saved under.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection ReplaceBackgroundTask(this IServiceCollection services, string jobName, string taskName)
    {
        ArgumentException.ThrowIfNullOrEmpty(jobName);
        ArgumentException.ThrowIfNullOrEmpty(taskName);

        services.Configure<BackgroundTaskReplacementOptions>(options => options.Tasks[jobName] = taskName);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IModularTenantEvents, BackgroundTaskReplacementTenantEvents>());

        // Background tasks of a site ran one after the other; as jobs, those due in the same minute start together.
        services.AddJobRunLimit();

        return services;
    }
}
