using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Marketing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketing.Jobs;

/// <summary>
/// Every minute: counts a batch of the orders paid before Marketing was turned on into customers' purchases, and hands
/// each campaign that's sending or whose time has come to the outreach engine, which sends it in batches.
/// </summary>
public sealed class MarketingJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Marketing";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <inheritdoc/>
    protected override string LockName => CheckoutJobLocks.PaidOrders;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => CheckoutJobLocks.Timeout;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<MarketingJob>("Marketing");
        job.Description = LocalizationSource.Create<MarketingJob>("Builds customers' purchases from earlier orders, and starts sending campaigns through the outreach engine.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        await serviceProvider.GetRequiredService<CustomerPurchasesService>().BackfillAsync(cancellationToken);

        var baseUrl = (await serviceProvider.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).BaseUrl;

        // Without the site's address there's no unsubscribe link, so nothing goes out.
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            run.Skip();

            return;
        }

        var campaigns = serviceProvider.GetRequiredService<CampaignService>();
        var due = await serviceProvider.GetRequiredService<ICampaignStore>().ListDueAsync(serviceProvider.GetRequiredService<IClock>().UtcNow, cancellationToken);

        foreach (var campaign in due)
        {
            run.AddItems(1, await campaigns.StartSendingAsync(campaign, cancellationToken) ? "started" : "not_started");
        }
    }
}
