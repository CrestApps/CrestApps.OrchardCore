using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Every hour: bills what is due of every agreement and follows its invoices, whatever was missed since.
/// </summary>
[BackgroundTask(
    Title = "Agreement billing",
    Schedule = "25 * * * *",
    Description = "Bills what agreements owe, credits days that no longer run, and follows whether their invoices are paid and their accounts can be charged.",
    LockTimeout = 3_000,
    LockExpiration = 3_600_000)]
public sealed class AgreementBillingBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<IAgreementBillingService>().SyncDueAsync(cancellationToken);
}
