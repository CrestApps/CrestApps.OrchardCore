using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Reviews.Services;

/// <summary>
/// Once an hour, emails the review requests that are due.
/// </summary>
public sealed class ReviewRequestJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ReviewRequest";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ReviewRequestJob>("Review requests");
        job.Description = LocalizationSource.Create<ReviewRequestJob>("Asks buyers who accept marketing to review what they bought, some days after paying.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var sent = await serviceProvider.GetRequiredService<ReviewRequestService>().SendDueAsync(cancellationToken);

        run.AddItems(sent, "sent");
    }
}
