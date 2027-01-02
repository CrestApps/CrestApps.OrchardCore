using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Payroll.BackgroundTasks;

/// <summary>
/// Tells the people who manage payroll filings, once a day, which deposits and forms are due in the next days. Each is
/// told once.
/// </summary>
[BackgroundTask(
    Title = "Payroll taxes that are due",
    Schedule = "40 6 * * *",
    Description = "Tells who may manage payroll filings about the tax deposits and forms due within 5 days.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
public sealed class PayrollTaxDueBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        return this.RunAsync(async run => run.AddItems(await serviceProvider.GetRequiredService<IPayrollTaxDueNotifier>().NotifyAsync(cancellationToken), "notices"));
    }
}
