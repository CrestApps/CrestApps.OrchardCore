using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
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
        var marketplace = serviceProvider.GetRequiredService<MarketplaceService>();

        run.AddItems(await marketplace.ReleaseDueAsync(500, cancellationToken), "released");

        // Each transfer is counted on crestapps.marketplace.payouts, by provider and outcome.
        if ((await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<MarketplaceSettings>()).AutomaticPayouts && marketplace.CanPayOut)
        {
            await marketplace.PayOutAllAsync(cancellationToken);
        }
    }
}
