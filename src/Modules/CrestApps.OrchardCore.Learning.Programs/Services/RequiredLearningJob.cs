using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// Every hour: sends the reminders and escalations that are due, and runs each enabled rule that has not run for a
/// day, which picks up people who joined or left its audience.
/// </summary>
internal sealed class RequiredLearningJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "RequiredLearning";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _runEvery = TimeSpan.FromHours(20);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<RequiredLearningJob>("Required learning upkeep");
        job.Description = LocalizationSource.Create<RequiredLearningJob>("Sends required learning reminders and escalations, and runs each rule once a day.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var service = serviceProvider.GetRequiredService<IRequiredLearningService>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<RequiredLearningJob>>();

        foreach (var requirement in await service.ListAsync(cancellationToken))
        {
            if (!requirement.Enabled || requirement.LastRunUtc is { } last && clock.UtcNow - last < _runEvery)
            {
                continue;
            }

            try
            {
                await service.RunAsync(requirement.ItemId, "system", cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "A required learning rule could not run; it runs again in an hour.");
                run.ReportError(exception);
            }
        }

        await service.SendRemindersAsync(cancellationToken);
    }
}
