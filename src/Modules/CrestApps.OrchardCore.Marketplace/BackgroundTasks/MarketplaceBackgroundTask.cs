using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketplace.BackgroundTasks;

/// <summary>
/// Every hour: releases vendors' earnings whose hold ended, and pays them out when the store pays out by itself.
/// </summary>
[BackgroundTask(
    Title = "Marketplace releases and payouts",
    Schedule = "30 * * * *",
    Description = "Releases vendors' earnings whose hold ended and whose orders are fulfilled, and pays them out when payouts are automatic.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class MarketplaceBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        return this.RunAsync(async run =>
        {
            var released = 0;

            // Saved before the payouts, which read it in scopes of their own.
            await InScopeAsync(serviceProvider, async services => released = await services.GetRequiredService<MarketplaceService>().ReleaseDueAsync(500, cancellationToken));

            run.AddItems(released, "released");

            // Each transfer is counted on crestapps.marketplace.payouts, by provider and outcome.
            if ((await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<MarketplaceSettings>()).AutomaticPayouts &&
                serviceProvider.GetRequiredService<MarketplaceService>().CanPayOut)
            {
                await PayOutAllAsync(serviceProvider, run, cancellationToken);
            }
        });
    }

    // Pays every active vendor whose payouts are set up, each in a scope of its own: what fails for one, and what it left
    // unsaved, never reaches the vendors after it.
    private static async Task PayOutAllAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<MarketplaceBackgroundTask>>();
        List<string> vendorIds = [];

        await InScopeAsync(serviceProvider, async services => vendorIds = [.. (await services.GetRequiredService<IVendorStore>().ListAllAsync(cancellationToken))
            .Where(vendor => vendor.Status == VendorStatus.Active && vendor.PayoutsEnabled)
            .Select(vendor => vendor.ItemId)]);

        foreach (var vendorId in vendorIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await InScopeAsync(serviceProvider, async services =>
                {
                    if (await services.GetRequiredService<IVendorStore>().FindByIdAsync(vendorId, cancellationToken) is { } vendor)
                    {
                        await services.GetRequiredService<MarketplaceService>().PayOutAsync(vendor, cancellationToken);
                    }
                });
            }
            catch (Exception exception) when (!exception.IsFatal() && !cancellationToken.IsCancellationRequested)
            {
                run.AddItems(1, CrestAppsOrchardCoreTelemetry.OutcomeError);
                logger.LogError(exception, "Vendor '{VendorId}' couldn't be paid out. The next payout run tries again.", vendorId);
            }
        }
    }

    private static async Task InScopeAsync(IServiceProvider serviceProvider, Func<IServiceProvider, Task> operation)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => operation(scope.ServiceProvider));

            return;
        }

        await using var scope = serviceProvider.CreateAsyncScope();

        await operation(scope.ServiceProvider);
    }
}
