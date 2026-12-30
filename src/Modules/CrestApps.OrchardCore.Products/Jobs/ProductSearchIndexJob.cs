using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Products.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Products.Jobs;

/// <summary>
/// Rebuilds the product search records when they no longer match the product definitions.
/// </summary>
/// <remarks>
/// Publishing keeps single records current. This job catches what publishing cannot: the feature being
/// enabled on a site that already has products, a field being marked filterable, or a product type's sales
/// mode changing. It compares a fingerprint of those definitions with the one the records were built from,
/// so an unchanged site costs little more than a stored run every five minutes.
/// </remarks>
public sealed class ProductSearchIndexJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ProductSearchIndex";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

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
        job.Title = LocalizationSource.Create<ProductSearchIndexJob>("Product search indexing");
        job.Description = LocalizationSource.Create<ProductSearchIndexJob>("Rebuilds the product search index when product types or their attributes change.");

        // Looking for a change costs a stored run, and a changed product type can wait a few minutes.
        // Not on the minute of the other five-minute jobs.
        job.Schedule = "1-59/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var indexer = serviceProvider.GetRequiredService<ProductSearchIndexer>();
        var fingerprint = await indexer.GetFingerprintAsync();

        if (string.Equals(fingerprint, await indexer.GetSavedFingerprintAsync(), StringComparison.Ordinal))
        {
            run.Skip();

            return;
        }

        var logger = serviceProvider.GetRequiredService<ILogger<ProductSearchIndexJob>>();
        var shellHost = serviceProvider.GetRequiredService<IShellHost>();
        var shellSettings = serviceProvider.GetRequiredService<ShellSettings>();

        logger.LogInformation("Rebuilding the product search index because product types or their attributes changed.");

        var count = await ProductSearchIndexer.RebuildAsync(shellHost, shellSettings, cancellationToken);

        run.AddItems(count, "indexed");

        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        await indexer.SaveStateAsync(fingerprint);

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Rebuilt the product search index with {Count} products.", count);
        }
    }
}
