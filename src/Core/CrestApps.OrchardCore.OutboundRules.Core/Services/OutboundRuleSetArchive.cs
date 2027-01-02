using System.Collections.Concurrent;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Services;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps every version of the rules that a decision was made with. An update of the site brings other rules, and a past
/// decision can only be explained with the ones it knew.
/// </summary>
public sealed class OutboundRuleSetArchive
{
    private readonly ConcurrentDictionary<string, bool> _kept = new(StringComparer.Ordinal);
    private readonly IStore _store;
    private readonly IOutboundRuleSetProvider _ruleSets;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleSetArchive"/> class.
    /// </summary>
    /// <param name="store">The site's database.</param>
    /// <param name="ruleSets">Today's rules.</param>
    /// <param name="clock">The clock.</param>
    public OutboundRuleSetArchive(
        IStore store,
        IOutboundRuleSetProvider ruleSets,
        IClock clock)
    {
        _store = store;
        _ruleSets = ruleSets;
        _clock = clock;
    }

    /// <summary>
    /// Keeps the rules of a decision with the decision itself: both are stored, or neither.
    /// </summary>
    /// <param name="session">The session that stores the decision.</param>
    /// <param name="version">The version the decision names.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task KeepAsync(ISession session, string version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (string.IsNullOrEmpty(version) || _kept.ContainsKey(version))
        {
            return;
        }

        if (await QueryAsync(session, version, cancellationToken) is not null)
        {
            _kept.TryAdd(version, true);

            return;
        }

        var ruleSet = _ruleSets.GetRuleSet();

        if (!string.Equals(ruleSet.Version, version, StringComparison.Ordinal))
        {
            return;
        }

        await session.SaveAsync(new OutboundRuleSetSnapshot
        {
            Version = version,
            Content = OutboundRuleSetReader.Write(ruleSet),
            FirstUsedUtc = _clock.UtcNow,
        }, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Finds the rules of a version.
    /// </summary>
    /// <param name="version">The version a decision names.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rules, or <see langword="null"/> when they weren't kept.</returns>
    public async Task<OutboundRuleSet> FindAsync(string version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(version))
        {
            return null;
        }

        var ruleSet = _ruleSets.GetRuleSet();

        if (string.Equals(ruleSet.Version, version, StringComparison.Ordinal))
        {
            return ruleSet;
        }

        await using var session = _store.CreateSession();

        return await QueryAsync(session, version, cancellationToken) is { } snapshot
            ? OutboundRuleSetReader.ReadWritten(snapshot.Version, snapshot.Content)
            : null;
    }

    private static Task<OutboundRuleSetSnapshot> QueryAsync(ISession session, string version, CancellationToken cancellationToken)
        => session
            .Query<OutboundRuleSetSnapshot, OutboundRuleSetIndex>(index => index.Version == version, collection: OutboundRulesConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
}
