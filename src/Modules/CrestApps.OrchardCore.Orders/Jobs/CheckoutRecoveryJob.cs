using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Orders.Jobs;

/// <summary>
/// Every 15 minutes, emails buyers who left a checkout without paying, when Settings › Commerce › Orders asks for it.
/// </summary>
public sealed class CheckoutRecoveryJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CheckoutRecovery";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CheckoutRecoveryJob>("Checkout recovery emails");
        job.Description = LocalizationSource.Create<CheckoutRecoveryJob>("Emails buyers who left a checkout without paying, once, with a link back to what they chose.");
        job.Schedule = "*/15 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var sent = await serviceProvider.GetRequiredService<CheckoutRecoveryService>().SendDueAsync(cancellationToken);

        run.AddItems(sent, "sent");
    }
}
