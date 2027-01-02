using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps the decisions in the site's database.
/// </summary>
public sealed class OutboundDecisionStore : IOutboundDecisionStore
{
    private const int MaximumTries = 8;

    // More attempts to one person than any cap allows: enough to say that the cap is used up.
    private const int MaximumCounted = 200;

    private const int MaximumPageSize = 1_000;

    private static readonly TimeSpan _busyDelay = TimeSpan.FromMilliseconds(50);

    private readonly IStore _store;
    private readonly ISession _session;
    private readonly OutboundRuleSetArchive _ruleSets;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionStore"/> class.
    /// </summary>
    /// <param name="store">The document store.</param>
    /// <param name="session">The session of the work that asks.</param>
    /// <param name="ruleSets">Keeps the rules the decisions are made with.</param>
    /// <param name="timeProvider">The time provider, which waits between tries.</param>
    public OutboundDecisionStore(
        IStore store,
        ISession session,
        OutboundRuleSetArchive ruleSets,
        TimeProvider timeProvider)
    {
        _store = store;
        _session = session;
        _ruleSets = ruleSets;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    public async Task<OutboundDecisionRecord> FindAsync(string attemptKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(attemptKey))
        {
            return null;
        }

        await using var session = _store.CreateSession();

        return await QueryAsync(session, attemptKey, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<OutboundDecisionRecord> FindByIdAsync(string decisionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(decisionId))
        {
            return null;
        }

        await using var session = _store.CreateSession();

        return await session
            .Query<OutboundDecisionRecord, OutboundDecisionIndex>(index => index.ItemId == decisionId, collection: OutboundRulesConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<OutboundDecisionRecord> SaveAsync(
        string attemptKey,
        Func<OutboundDecisionRecord> create,
        Func<OutboundDecisionRecord, bool> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(attemptKey);
        ArgumentNullException.ThrowIfNull(change);

        await ReleaseWriteLockAsync(cancellationToken);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var session = _store.CreateSession();

                var record = await QueryAsync(session, attemptKey, cancellationToken);
                var isNew = record is null;

                if (isNew)
                {
                    if (create is null)
                    {
                        return null;
                    }

                    record = create();
                }

                if (!change(record) && !isNew)
                {
                    return record;
                }

                await _ruleSets.KeepAsync(session, record.RuleSetVersion, cancellationToken);
                await session.SaveAsync(record, checkConcurrency: !isNew, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
                await session.SaveChangesAsync(cancellationToken);

                return record;
            }
            catch (Exception exception)
            {
                if (attempt >= MaximumTries || !CanTryAgain(exception))
                {
                    throw;
                }
            }

            await Task.Delay(_busyDelay * attempt, _timeProvider, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AttemptFact>> ListAttemptsAsync(
        IReadOnlyCollection<string> destinations,
        string party,
        DateTime sinceUtc,
        DateTime nowUtc,
        string exceptAttemptKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destinations);

        var found = new Dictionary<string, OutboundDecisionRecord>(StringComparer.Ordinal);

        await using var session = _store.CreateSession();

        // Two small lookups instead of one with an "or", which a database can't answer from an index.
        await AddAsync(session.Query<OutboundDecisionRecord, OutboundDecisionIndex>(
            index => index.Destination.IsIn(destinations) && index.CountedUtc > sinceUtc,
            collection: OutboundRulesConstants.CollectionName));

        if (!string.IsNullOrEmpty(party))
        {
            await AddAsync(session.Query<OutboundDecisionRecord, OutboundDecisionIndex>(
                index => index.Party == party && index.CountedUtc > sinceUtc,
                collection: OutboundRulesConstants.CollectionName));
        }

        return found.Values
            .Select(record => new AttemptFact
            {
                AtUtc = record.AttemptedUtc ?? record.Permit.IssuedUtc,
                Channel = record.Request.Channel,
                Purpose = record.Request.Purpose,
                Topic = record.Request.Topic,
            })
            .OrderBy(attempt => attempt.AtUtc)
            .ToArray();

        async Task AddAsync(IQuery<OutboundDecisionRecord, OutboundDecisionIndex> query)
        {
            var records = await query
                .OrderByDescending(index => index.CountedUtc)
                .Take(MaximumCounted)
                .ListAsync(cancellationToken);

            foreach (var record in records)
            {
                // A permit nobody used in time reserved an attempt that was never made.
                var isOver = record.AttemptState == OutboundAttemptState.None && record.Permit?.ExpiresUtc <= nowUtc;

                if (!isOver && !string.Equals(record.AttemptKey, exceptAttemptKey, StringComparison.Ordinal))
                {
                    found[record.AttemptKey] = record;
                }
            }
        }
    }

    /// <inheritdoc/>
    public async Task<OutboundDecisionPage> PageAsync(OutboundDecisionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var session = _store.CreateSession();

        var decisions = session.Query<OutboundDecisionRecord, OutboundDecisionIndex>(collection: OutboundRulesConstants.CollectionName);

        if (!string.IsNullOrEmpty(query.Destination))
        {
            decisions = decisions.Where(index => index.Destination == query.Destination);
        }

        if (query.Outcome is OutboundOutcome outcome)
        {
            var value = (int)outcome;

            decisions = decisions.Where(index => index.Outcome == value);
        }

        if (!string.IsNullOrEmpty(query.SourceKey))
        {
            decisions = decisions.Where(index => index.SourceKey == query.SourceKey);
        }

        if (query.OnlyOverridden)
        {
            decisions = decisions.Where(index => index.HasOverride);
        }

        if (query.OnlyMissedObligations)
        {
            decisions = decisions.Where(index => index.HasMissedObligation);
        }

        if (query.FromUtc is DateTime fromUtc)
        {
            decisions = decisions.Where(index => index.CreatedUtc >= fromUtc);
        }

        return new OutboundDecisionPage(
            await decisions.CountAsync(cancellationToken),
            [.. await decisions
                .OrderByDescending(index => index.CreatedUtc)
                .ThenByDescending(index => index.Id)
                .Skip(query.Skip)
                .Take(Math.Clamp(query.Take, 1, MaximumPageSize))
                .ListAsync(cancellationToken)]);
    }

    private static Task<OutboundDecisionRecord> QueryAsync(ISession session, string attemptKey, CancellationToken cancellationToken)
        => session
            .Query<OutboundDecisionRecord, OutboundDecisionIndex>(index => index.AttemptKey == attemptKey, collection: OutboundRulesConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

    // SQLite has one write lock for the whole database. When the work that asks has written already, its open transaction
    // holds it, and the transaction here would wait for its own caller. What the caller did is kept first.
    private async Task ReleaseWriteLockAsync(CancellationToken cancellationToken)
    {
        if (_session.CurrentTransaction is not null &&
            string.Equals(_store.Configuration.SqlDialect.Name, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            await _session.SaveChangesAsync(cancellationToken);
        }
    }

    private static bool CanTryAgain(Exception exception)
    {
        if (exception is ConcurrencyException || TransientDatabaseErrors.IsTransient(exception))
        {
            return true;
        }

        // Another node created the record first. Each database says so in its own words.
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
