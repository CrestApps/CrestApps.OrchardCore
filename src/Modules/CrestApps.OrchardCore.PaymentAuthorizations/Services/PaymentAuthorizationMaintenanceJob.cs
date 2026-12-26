using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Every hour: ends authorizations past their last day and closes those nobody signed.
/// </summary>
internal sealed class PaymentAuthorizationMaintenanceJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "PaymentAuthorizationMaintenance";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<PaymentAuthorizationMaintenanceJob>("Payment authorization upkeep");
        job.Description = LocalizationSource.Create<PaymentAuthorizationMaintenanceJob>("Ends the payment authorizations that are past their last day, and closes the requests that nobody signed 30 days after their link expired.");
        job.Schedule = "23 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var changed = await serviceProvider.GetRequiredService<PaymentAuthorizationMaintenance>().RunAsync(cancellationToken);

        run.AddItems(changed, "changed");

        if (changed == 0)
        {
            run.Skip();
        }
    }
}
