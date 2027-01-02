using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Reads the work of the runs from YesSql.
/// </summary>
public sealed class MoodleRunStore : IMoodleRunStore
{
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRunStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public MoodleRunStore(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public Task<MoodleRun> FindAsync(string runId, CancellationToken cancellationToken = default)
        => _session
            .Query<MoodleRun, LeasedWorkItemIndex>(index => index.ItemId == runId, collection: MoodleConstants.MoveCollectionName)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, MoodleRun>> FindAsync(IReadOnlyCollection<string> runIds, CancellationToken cancellationToken = default)
    {
        if (runIds.Count == 0)
        {
            return new Dictionary<string, MoodleRun>(StringComparer.Ordinal);
        }

        var work = await _session
            .Query<MoodleRun, LeasedWorkItemIndex>(index => index.ItemId.IsIn(runIds), collection: MoodleConstants.MoveCollectionName)
            .ListAsync(cancellationToken);

        return work.ToDictionary(item => item.ItemId, StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public Task SaveAsync(MoodleRun work, CancellationToken cancellationToken = default)
        => _session.SaveAsync(work, checkConcurrency: true, collection: MoodleConstants.MoveCollectionName, cancellationToken: cancellationToken);
}
