using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Every hour: bills what is due of every agreement and follows its invoices, whatever was missed since.
/// </summary>
public sealed class AgreementBillingJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AgreementBilling";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AgreementBillingJob>("Agreement billing");
        job.Description = LocalizationSource.Create<AgreementBillingJob>("Bills what agreements owe, credits days that no longer run, and follows whether their invoices are paid and their accounts can be charged.");
        job.Schedule = "25 * * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<IAgreementBillingService>().SyncDueAsync(cancellationToken);
}
