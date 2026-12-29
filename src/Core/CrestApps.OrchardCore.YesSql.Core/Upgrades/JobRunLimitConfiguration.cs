using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.YesSql.Core.Upgrades;

/// <summary>
/// Limits how many runs a server executes at once, unless the site configured it.
/// </summary>
internal sealed class JobRunLimitConfiguration : IPostConfigureOptions<JobExecutionOptions>
{
    private readonly IShellConfiguration _configuration;

    public JobRunLimitConfiguration(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    public void PostConfigure(string name, JobExecutionOptions options)
    {
        // Zero means no limit, so only the configuration tells whether a site asked for it.
        if (options.MaxConcurrentRunsPerServer == 0 &&
            string.IsNullOrEmpty(_configuration.GetSection("Jobs")[nameof(JobExecutionOptions.MaxConcurrentRunsPerServer)]))
        {
            options.MaxConcurrentRunsPerServer = JobRunLimitServiceCollectionExtensions.MaxConcurrentRunsPerServer;
        }
    }
}
