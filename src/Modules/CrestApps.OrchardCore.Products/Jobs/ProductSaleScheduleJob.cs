using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Products.Indexes;
using CrestApps.OrchardCore.Products.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Products.Jobs;

/// <summary>
/// Builds a product's search record again when its sale starts or ends, so listings and its page show the sale price
/// only while it runs.
/// </summary>
/// <remarks>
/// It looks back to the last time it updated something, kept in <see cref="ProductSaleScheduleState"/>, so a sale that
/// started or ended while the site was down is caught up. Building a record again is harmless.
/// </remarks>
public sealed class ProductSaleScheduleJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ProductSaleSchedule";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <inheritdoc/>
    protected override string LockName => ProductsConstants.SearchRecordJobsLock;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => TimeSpan.FromMinutes(20);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ProductSaleScheduleJob>("Product sales");
        job.Description = LocalizationSource.Create<ProductSaleScheduleJob>("Updates listings when a product's sale starts or ends.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var now = serviceProvider.GetRequiredService<IClock>().UtcNow;
        var session = serviceProvider.GetRequiredService<ISession>();
        var state = await session.Query<ProductSaleScheduleState>().FirstOrDefaultAsync(cancellationToken);
        var from = state?.CheckedUntilUtc ?? now.AddDays(-1);

        var changed = await session.QueryIndex<ProductSaleIndex>(index =>
                (index.StartsUtc > from && index.StartsUtc <= now) ||
                (index.EndsUtc > from && index.EndsUtc <= now))
            .ListAsync(cancellationToken);

        var ids = changed.Select(index => index.ContentItemId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();

        if (ids.Count > 0)
        {
            var contentManager = serviceProvider.GetRequiredService<IContentManager>();
            var indexer = serviceProvider.GetRequiredService<ProductSearchIndexer>();

            foreach (var item in await contentManager.GetAsync(ids, VersionOptions.Published))
            {
                await indexer.IndexAsync(item);
            }

            var logger = serviceProvider.GetRequiredService<ILogger<ProductSaleScheduleJob>>();

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Updated the listings of {Count} products whose sale started or ended.", ids.Count);
            }

            // Only a run that found something moves the start of the window. The ones between have nothing to skip, so
            // they don't write to the database every minute.
            state ??= new ProductSaleScheduleState();
            state.CheckedUntilUtc = now;
            await session.SaveAsync(state, cancellationToken: cancellationToken);

            run.AddItems(ids.Count, "indexed");
        }
    }
}

/// <summary>
/// How far <see cref="ProductSaleScheduleJob"/> got. A tenant has one.
/// </summary>
public sealed class ProductSaleScheduleState
{
    /// <summary>
    /// Gets or sets the time up to which the sales that started or ended are in the listings.
    /// </summary>
    public DateTime CheckedUntilUtc { get; set; }
}
