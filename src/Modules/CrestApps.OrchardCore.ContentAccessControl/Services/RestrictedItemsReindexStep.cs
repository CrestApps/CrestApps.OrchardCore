using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Indexes the roles of every restricted item of an upgraded tenant again, a few batches every minute from where the last
/// run got to, until none is left. Until an item is indexed, lists and searches leave it out.
/// </summary>
internal sealed class RestrictedItemsReindexStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "ContentAccessControl.RestrictedItems";

    // 20 batches of 100 items a minute.
    private const int BatchesPerRun = 20;

    private readonly RestrictedItemsIndexer _indexer;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestrictedItemsReindexStep"/> class.
    /// </summary>
    /// <param name="indexer">Indexes the items.</param>
    public RestrictedItemsReindexStep(RestrictedItemsIndexer indexer)
    {
        _indexer = indexer;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var (progress, done) = await _indexer.IndexBatchesAsync(contentTypes: null, include: null, ReindexProgress.Parse(context.Cursor), BatchesPerRun);

        context.Cursor = progress.ToString();

        return done;
    }
}
