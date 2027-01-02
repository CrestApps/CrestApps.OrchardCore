using CrestApps.Core;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Keeps what people decided in YesSql, one document for each Moodle site.
/// </summary>
public sealed class MoodleReviewService : IMoodleReviewService
{
    private const string LockName = "MoodleReview_";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly ISession _session;
    private readonly IDistributedLock _locks;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReviewService"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="locks">Keeps two changes apart.</param>
    public MoodleReviewService(
        ISession session,
        IDistributedLock locks)
    {
        _session = session;
        _locks = locks;
    }

    /// <inheritdoc/>
    public Task<MoodleReview> FindAsync(string siteKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(siteKey);

        return _session
            .Query<MoodleReview, MoodleReviewIndex>(index => index.SiteKey == siteKey, collection: MoodleConstants.MoveCollectionName)
            .OrderBy(index => index.ItemId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<MoodleReview> ChangeAsync(string siteKey, Action<MoodleReview> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var (locker, locked) = await _locks.TryAcquireLockAsync(LockName + siteKey, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return null;
        }

        await using (locker)
        {
            var review = await FindAsync(siteKey, cancellationToken) ?? new MoodleReview { ItemId = UniqueId.GenerateId(), SiteKey = siteKey };

            change(review);

            await _session.SaveAsync(review, collection: MoodleConstants.MoveCollectionName, cancellationToken: cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            return review;
        }
    }
}
