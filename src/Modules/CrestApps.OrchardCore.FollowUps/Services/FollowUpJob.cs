using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Every minute: sends the follow-up steps that are due and inside their send window.
/// </summary>
internal sealed class FollowUpJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "FollowUp";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<FollowUpJob>("Follow-ups");
        job.Description = LocalizationSource.Create<FollowUpJob>("Sends the follow-up steps that are due, once each, inside their send window.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var count = await serviceProvider.GetRequiredService<FollowUpProcessor>().RunDueAsync(cancellationToken);

        if (count == 0)
        {
            run.Skip();
        }

        run.AddItems(count);
    }
}
