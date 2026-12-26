using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Fulfillment.Core.Services;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Fulfillment.Jobs;

/// <summary>
/// Sends the paid orders waiting for fulfillment partners, and asks a person about any send that was interrupted.
/// </summary>
public sealed class FulfillmentJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Fulfillment";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    private const int BatchSize = 10;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<FulfillmentJob>("Send orders to fulfillment partners");
        job.Description = LocalizationSource.Create<FulfillmentJob>("Sends the paid orders waiting for fulfillment partners, and flags any send that was interrupted.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var sender = serviceProvider.GetRequiredService<FulfillmentSender>();

        await sender.FlagStuckAsync(cancellationToken);

        var processed = await sender.ProcessDueAsync(BatchSize, cancellationToken);

        run.AddItems(processed);

        if (processed >= BatchSize)
        {
            run.BudgetExceeded();
        }
    }
}
