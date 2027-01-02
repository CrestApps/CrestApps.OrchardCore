using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Each hour, runs the enabled posting rules of billing review: approves the waiting items of each rule's source and
/// posts them when the rule says so, up to the cut-off day of the settings, and returns deferred items whose day came.
/// </summary>
[BackgroundTask(
    Title = "Billing Posting Rules",
    Schedule = "40 * * * *",
    Description = "Approves and posts the billable items of the sources billing review trusts, and returns deferred items whose day came.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class BillingPostingRulesBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => BackgroundTaskTelemetry.RunAsync(
            nameof(BillingPostingRulesBackgroundTask),
            run => RunAsync(serviceProvider, run, cancellationToken),
            TimeSpan.FromMilliseconds(900_000));

    private static async Task RunAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var review = serviceProvider.GetRequiredService<IBillingReviewService>();
        var localClock = serviceProvider.GetRequiredService<ILocalClock>();
        var settings = await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<BillingReviewSettings>();
        var logger = serviceProvider.GetRequiredService<ILogger<BillingPostingRulesBackgroundTask>>();
        var today = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime);
        var approved = await review.ApplyPostingRulesAsync(today, today.AddDays(-Math.Max(0, settings.DefaultCutOffDays)), cancellationToken);

        if (approved == 0)
        {
            run.Skip();

            return;
        }

        run.AddItems(approved);

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("The billing posting rules approved {Count} items.", approved);
        }
    }
}
