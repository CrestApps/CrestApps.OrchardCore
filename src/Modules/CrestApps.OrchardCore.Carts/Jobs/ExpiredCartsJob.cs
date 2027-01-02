using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Carts.Jobs;

public sealed class ExpiredCartsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ExpiredCarts";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ExpiredCartsJob>("Expired carts cleanup");
        job.Description = LocalizationSource.Create<ExpiredCartsJob>("Deletes carts nobody has changed within their lifetime.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var deleted = await serviceProvider.GetRequiredService<ExpiredCartCleaner>().DeleteExpiredAsync(cancellationToken: cancellationToken);

        run.AddItems(deleted, "deleted");
    }
}
