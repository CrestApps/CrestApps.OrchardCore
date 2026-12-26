using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AgenticCommerce.Jobs;

/// <summary>
/// Expires the agent checkouts whose time ran out, every five minutes, which releases the stock they held.
/// </summary>
public sealed class AgentCheckoutExpiryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AgentCheckoutExpiry";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AgentCheckoutExpiryJob>("Agent checkout expiry");
        job.Description = LocalizationSource.Create<AgentCheckoutExpiryJob>("Expires the AI agent checkouts that weren't completed in time and releases the stock they held.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var expired = await serviceProvider.GetRequiredService<IAgentCheckoutService>().ExpireAsync(cancellationToken);

        if (expired > 0)
        {
            var logger = serviceProvider.GetRequiredService<ILogger<AgentCheckoutExpiryJob>>();

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{Count} AI agent checkouts expired.", expired);
            }
        }
    }
}
