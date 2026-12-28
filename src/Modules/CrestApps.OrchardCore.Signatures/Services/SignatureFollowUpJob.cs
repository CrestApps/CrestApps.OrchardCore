using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Signatures.Services;

/// <summary>
/// Every five minutes: does what is left to do after signature requests were answered, such as a certificate that could not be
/// made or an observer that failed.
/// </summary>
internal sealed class SignatureFollowUpJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SignatureFollowUp";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SignatureFollowUpJob>("Signature follow-ups");
        job.Description = LocalizationSource.Create<SignatureFollowUpJob>("Makes the certificates of signed documents, and tells the modules concerned about an answer, when that failed at the time.");

        // The first try is made at once, elsewhere. This only repeats what failed, and each run is stored.
        // Not on the minute of the other five-minute jobs.
        job.Schedule = "4-59/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var (done, failed) = await serviceProvider.GetRequiredService<SignatureFollowUps>().RunDueAsync(cancellationToken);

        run.AddItems(done, "done");
        run.AddItems(failed, "failed");

        if (done + failed == 0)
        {
            run.Skip();
        }
    }
}
