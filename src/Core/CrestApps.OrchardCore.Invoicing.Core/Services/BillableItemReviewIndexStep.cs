using System.Globalization;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using YesSql;
using YesSql.Indexes;
using YesSql.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Indexes the billable items kept before billing review for the review queue, a batch at a time from where the last
/// run got to. Saving an item writes its review index row; nothing of the item changes, so running it twice is harmless.
/// </summary>
public sealed class BillableItemReviewIndexStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Invoicing.BillableItemReviewIndex";

    private const int BatchSize = 200;
    private const int BatchesPerRun = 10;

    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillableItemReviewIndexStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public BillableItemReviewIndexStep(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var after = long.TryParse(context.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cursor) ? cursor : 0;

        for (var batch = 0; batch < BatchesPerRun; batch++)
        {
            var from = after;
            var rows = (await _session.QueryIndex<BillableItemIndex>(index => index.DocumentId > from, collection: InvoicingConstants.CollectionName)
                .OrderBy(index => index.DocumentId)
                .Take(BatchSize)
                .ListAsync(cancellationToken)).ToList();
            var count = rows.Count;
            var ids = rows.Select(row => row.ItemId).ToArray();

            if (ids.Length > 0)
            {
                foreach (var item in await _session.Query<BillableItem, Core.Indexes.BillableItemIndex>(index => index.ItemId.IsIn(ids), collection: InvoicingConstants.CollectionName).ListAsync(cancellationToken))
                {
                    await _session.SaveAsync(item, false, InvoicingConstants.CollectionName, cancellationToken);
                }

                after = rows.Max(row => row.DocumentId);
            }

            await _session.SaveChangesAsync(cancellationToken);
            context.Cursor = after.ToString(CultureInfo.InvariantCulture);

            if (count < BatchSize)
            {
                return true;
            }
        }

        return false;
    }

    // Reads the billable item index table with the id of each row's document, which the index model doesn't expose, so
    // the items can be paged by it. Its name matches the table; nothing writes through it.
    private sealed class BillableItemIndex : MapIndex
    {
        public long DocumentId { get; set; }

        public string ItemId { get; set; }
    }
}
