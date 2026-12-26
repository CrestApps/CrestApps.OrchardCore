using CrestApps.OrchardCore.Classifieds.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Classifieds.Jobs;

/// <summary>
/// Every five minutes: takes down listings whose term ran out, and tells their posters.
/// </summary>
public sealed class ClassifiedsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Classifieds";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ClassifiedsJob>("Listing terms");
        job.Description = LocalizationSource.Create<ClassifiedsJob>("Takes down posted listings whose term ran out, and emails their posters to renew them.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var expired = await serviceProvider.GetRequiredService<ClassifiedService>().ExpireDueAsync(200, cancellationToken);

        run.AddItems(expired, "expired");
    }
}
