using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Commerce.Services;

/// <summary>
/// Every two minutes: grants the paid learning purchases and takes back the refunded ones whose work is still due,
/// such as a grant that met a busy enrollment or a request that ended before its work ran.
/// </summary>
internal sealed class LearningFulfillmentJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "LearningFulfillment";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<LearningFulfillmentJob>("Learning purchase fulfilment");
        job.Description = LocalizationSource.Create<LearningFulfillmentJob>("Grants paid learning purchases and takes back refunded ones that are still waiting.");
        job.Schedule = "*/2 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<LearningPurchaseFulfillment>().RunDueAsync(cancellationToken);
}
