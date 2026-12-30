using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Taxation.BackgroundTasks;

/// <summary>
/// Tells the people who manage the income tax rules, once a day, which rules end soon with nothing after them. Each tax
/// and last day is told once.
/// </summary>
[BackgroundTask(
    Title = "Income tax rules that end",
    Schedule = "20 6 * * *",
    Description = "Tells who may manage income tax rules about the rules somebody needs that end within 45 days and have no later version.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
public sealed class IncomeTaxRulesEndingBackgroundTask : IBackgroundTask
{
    /// <inheritdoc />
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        return this.RunAsync(async run => run.AddItems(await serviceProvider.GetRequiredService<IIncomeTaxRulesEndingService>().NotifyAsync(cancellationToken), "people"));
    }
}
