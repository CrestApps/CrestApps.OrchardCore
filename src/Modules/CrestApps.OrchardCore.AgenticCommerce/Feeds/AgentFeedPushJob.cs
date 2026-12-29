using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AgenticCommerce.Feeds;

/// <summary>
/// Pushes the full product catalog to AI agent platforms once a day: the OpenAI feed snapshot over SFTP when it is set
/// up, and every product to each enabled ACP feed API.
/// </summary>
public sealed class AgentFeedPushJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AgentFeedPush";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AgentFeedPushJob>("Agent product feeds push");
        job.Description = LocalizationSource.Create<AgentFeedPushJob>("Pushes the daily product snapshot to AI agent platforms over SFTP and through ACP feed APIs.");
        job.Schedule = "30 2 * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var siteService = serviceProvider.GetRequiredService<ISiteService>();
        var logger = serviceProvider.GetRequiredService<ILogger<AgentFeedPushJob>>();
        var settings = await siteService.GetSettingsAsync<AgentFeedSettings>();

        try
        {
            if (settings.Sftp?.Enabled == true)
            {
                await serviceProvider.GetRequiredService<AgentFeedSftpPusher>().PushAsync(cancellationToken);
            }

            var acp = serviceProvider.GetRequiredService<AcpFeedPusher>();

            if (await acp.HasTargetsAsync())
            {
                await acp.PushAllAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The daily push of the agent product feeds failed.");
            run.ReportError(exception);
        }
    }
}
