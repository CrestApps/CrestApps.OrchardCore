using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.Jobs;

/// <summary>
/// Charges the transactions whose scheduled charge of a saved payment method is due, and the retries of the ones
/// declined before (<see cref="ISavedPaymentMethodChargeService"/>).
/// </summary>
public sealed class SavedPaymentMethodChargeJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SavedPaymentMethodCharge";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SavedPaymentMethodChargeJob>("Saved card charges");
        job.Description = LocalizationSource.Create<SavedPaymentMethodChargeJob>("Charges the transactions scheduled to be charged to a saved payment method, and retries the declined ones on the retry schedule.");
        job.Schedule = "30 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var clock = serviceProvider.GetRequiredService<IClock>();

        run.AddItems(await serviceProvider.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeDueAsync(clock.UtcNow, cancellationToken), "charged");
    }
}
