using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketplace.Jobs;

/// <summary>
/// Every hour: releases vendors' earnings whose hold ended, and pays them out when the store pays out by itself.
/// </summary>
public sealed class MarketplaceJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Marketplace";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MarketplaceJob>("Marketplace releases and payouts");
        job.Description = LocalizationSource.Create<MarketplaceJob>("Releases vendors' earnings whose hold ended and whose orders are fulfilled, and pays them out when payouts are automatic.");
        job.Schedule = "30 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var released = 0;

        // Saved before the payouts, which read it in scopes of their own.
        await ScopedWork.RunAsync(serviceProvider, async services => released = await services.GetRequiredService<MarketplaceService>().ReleaseDueAsync(500, cancellationToken));

        run.AddItems(released, "released");

        // Each transfer is counted on crestapps.marketplace.payouts, by provider and outcome.
        if ((await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<MarketplaceSettings>()).AutomaticPayouts &&
            serviceProvider.GetRequiredService<MarketplaceService>().CanPayOut)
        {
            await PayOutAllAsync(serviceProvider, run, cancellationToken);
        }
    }

    // Pays every active vendor whose payouts are set up, each in a scope of its own: what fails for one, and what it left
    // unsaved, never reaches the vendors after it.
    private static async Task PayOutAllAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<MarketplaceJob>>();
        List<string> vendorIds = [];

        await ScopedWork.RunAsync(serviceProvider, async services => vendorIds = [.. (await services.GetRequiredService<IVendorStore>().ListAllAsync(cancellationToken))
            .Where(vendor => vendor.Status == VendorStatus.Active && vendor.PayoutsEnabled)
            .Select(vendor => vendor.ItemId)]);

        foreach (var vendorId in vendorIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await ScopedWork.RunAsync(serviceProvider, async services =>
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
                run.ReportError(exception);
            }
        }
    }
}
