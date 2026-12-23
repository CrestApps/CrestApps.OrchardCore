using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Retention;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Removes the follow-ups that were completed or canceled longer ago than the site keeps them.
/// </summary>
/// <remarks>
/// An open follow-up is replaced by one of the same kind and record with an equal or higher sequence, also when that one has
/// ended (<see cref="FollowUpStepRunner"/>). Removing it would let the replaced one be sent, so it is kept until the open one
/// has ended too. The kept ones are paged past, so that they never hold up the ones behind them.
/// </remarks>
public sealed class FollowUpRetentionPolicy : IRetentionPolicy
{
    // The most records and ids one query names.
    private const int PageSize = 200;

    private readonly ISession _session;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpRetentionPolicy"/> class.
    /// </summary>
    /// <param name="session">The session the follow-ups are read and removed through.</param>
    /// <param name="siteService">The site service, for the follow-up settings.</param>
    public FollowUpRetentionPolicy(ISession session, ISiteService siteService)
    {
        _session = session;
        _siteService = siteService;
    }

    /// <inheritdoc/>
    public string Name => "FollowUps";

    /// <inheritdoc/>
    public bool TryGetCutoff(DateTime nowUtc, out DateTime cutoffUtc)
    {
        // An imported setting can be any number.
        var days = Math.Min(_siteService.GetSettings<FollowUpSettings>().RetentionDays, FollowUpSettings.MaxRetentionDays);

        return RetentionCutoff.TryCompute(nowUtc, days, minimumRetentionDays: 0, out cutoffUtc);
    }

    /// <inheritdoc/>
    public async Task<int> PurgeBatchAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        var take = batchSize <= 0 ? PageSize : batchSize;
        var expired = await ListExpiredAsync(cutoffUtc, take, cancellationToken);

        foreach (var ids in expired.Chunk(PageSize))
        {
            foreach (var followUp in await _session.Query<FollowUp, FollowUpIndex>(index => index.ItemId.IsIn(ids), collection: FollowUpsConstants.CollectionName).ListAsync(cancellationToken))
            {
                _session.Delete(followUp, FollowUpsConstants.CollectionName);
            }
        }

        return expired.Count;
    }

    private async Task<List<string>> ListExpiredAsync(DateTime cutoffUtc, int take, CancellationToken cancellationToken)
    {
        var expired = new List<string>();
        var lastId = 0L;

        while (expired.Count < take)
        {
            var afterId = lastId;
            var page = (await _session.QueryIndex<FollowUpIndex>(index => index.ClosedUtc != null && index.ClosedUtc < cutoffUtc && index.Id > afterId, collection: FollowUpsConstants.CollectionName)
                .OrderBy(index => index.Id)
                .Take(PageSize)
                .ListAsync(cancellationToken)).ToList();

            if (page.Count == 0)
            {
                break;
            }

            lastId = page[^1].Id;

            var open = await ListOpenAsync([.. page.Select(index => index.Subject).Distinct()], cancellationToken);

            expired.AddRange(page.Where(ended => !open.Any(waiting => IsReplacedBy(waiting, ended))).Select(ended => ended.ItemId).Take(take - expired.Count));

            if (page.Count < PageSize)
            {
                break;
            }
        }

        return expired;
    }

    private async Task<List<FollowUpIndex>> ListOpenAsync(string[] subjects, CancellationToken cancellationToken)
        => [.. await _session.QueryIndex<FollowUpIndex>(index => index.ClosedUtc == null && index.Subject.IsIn(subjects), collection: FollowUpsConstants.CollectionName).ListAsync(cancellationToken)];

    private static bool IsReplacedBy(FollowUpIndex waiting, FollowUpIndex ended)
        => waiting.Sequence <= ended.Sequence &&
            string.Equals(waiting.Subject, ended.Subject, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(waiting.Kind, ended.Kind, StringComparison.OrdinalIgnoreCase);
}
