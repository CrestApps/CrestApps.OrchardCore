using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Sets how many jobs a server runs at once.
/// </summary>
public static class JobRunLimitServiceCollectionExtensions
{
    /// <summary>
    /// How many runs a server executes at once, for all its sites, unless the site configures another number.
    /// </summary>
    public const int MaxConcurrentRunsPerServer = 20;

    /// <summary>
    /// Limits the runs a server executes at once to <see cref="MaxConcurrentRunsPerServer"/>, where Orchard Core has no
    /// limit: jobs that are due in the same minute start together. A value the site configures
    /// (<c>OrchardCore:Jobs:MaxConcurrentRunsPerServer</c>) is kept, also <c>0</c> for no limit.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    /// <remarks>
    /// <see cref="BackgroundTaskReplacementServiceCollectionExtensions.ReplaceBackgroundTask"/> calls it. A feature whose jobs
    /// never were background tasks calls it itself.
    /// </remarks>
    public static IServiceCollection AddJobRunLimit(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Transient<IPostConfigureOptions<JobExecutionOptions>, JobRunLimitConfiguration>());

        return services;
    }
}
