using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Core.Emails;

/// <summary>
/// Tries again the emails of the templated email outbox that the email service didn't take, a batch at a time through
/// the background work pacer, and gives each up after its last attempt.
/// </summary>
public sealed class TemplatedEmailOutboxJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TemplatedEmailOutbox";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// How many emails one batch tries.
    /// </summary>
    public const int BatchSize = 50;

    /// <summary>
    /// The most batches one run tries.
    /// </summary>
    public const int MaxBatchesPerRun = 10;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TemplatedEmailOutboxJob>("Send templated e-mails");
        job.Description = LocalizationSource.Create<TemplatedEmailOutboxJob>("Tries again the e-mails the e-mail service didn't take, and gives up after six tries.");

        // The first try is made at once, elsewhere. This only repeats what failed, and each run is stored.
        // Not on the minute of the other five-minute jobs.
        job.Schedule = "1-59/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var outbox = serviceProvider.GetRequiredService<TemplatedEmailOutbox>();
        var pacing = serviceProvider.GetService<IOptions<BackgroundWorkPacingOptions>>()?.Value;
        var claimed = 0;

        for (var batch = 0; batch < MaxBatchesPerRun; batch++)
        {
            var result = await BackgroundWorkPacer.RunBatchAsync(token => outbox.SendDueAsync(BatchSize, token), pacing, cancellationToken);

            claimed += result.Claimed;
            run.AddItems(result.Sent, "sent");
            run.AddItems(result.Retried, "retried");
            run.AddItems(result.Abandoned, "abandoned");

            if (result.Claimed < BatchSize)
            {
                break;
            }
        }

        if (claimed == 0)
        {
            run.Skip();
        }
    }
}
