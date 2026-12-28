using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Jobs;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Sets how soon a job goes on after the server of its run stopped.
/// </summary>
public static class JobRecoveryServiceCollectionExtensions
{
    /// <summary>
    /// How long the run of a stopped server holds back the next ones, for the sites that have a job live calls depend on.
    /// </summary>
    public const int AbandonedAfterMinutes = 2;

    /// <summary>
    /// Makes Orchard Core give up the run of a server that stopped after <see cref="AbandonedAfterMinutes"/> minutes, not
    /// five. Until it does, the job doesn't run on its schedule, and a feature that handles live calls can't wait that
    /// long. A value the site configures (<c>OrchardCore:Jobs:AbandonedAfterMinutes</c>) is kept.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddFastJobRecovery(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<JobExecutionOptions>()
            .PostConfigure<IShellConfiguration>((options, configuration) =>
            {
                if (string.IsNullOrEmpty(configuration.GetSection("Jobs")[nameof(JobExecutionOptions.AbandonedAfterMinutes)]))
                {
                    options.AbandonedAfterMinutes = AbandonedAfterMinutes;
                }
            });

        return services;
    }
}
