using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Modules;
using YesSql;
using IIdGenerator = OrchardCore.Entities.IIdGenerator;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Starts checks of past decisions and finds their results. The work itself runs in the background, a part at a time.
/// </summary>
public sealed class OutboundAudits
{
    private const int MaximumPageSize = 200;

    private readonly IOutboundRuleSetProvider _ruleSets;
    private readonly ResumableSteps _steps;
    private readonly IStore _store;
    private readonly IClock _clock;
    private readonly IIdGenerator _idGenerator;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundAudits"/> class.
    /// </summary>
    /// <param name="ruleSets">Today's rules.</param>
    /// <param name="steps">What runs long work in parts.</param>
    /// <param name="store">The site's database.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="idGenerator">What makes identifiers.</param>
    public OutboundAudits(
        IOutboundRuleSetProvider ruleSets,
        ResumableSteps steps,
        IStore store,
        IClock clock,
        IIdGenerator idGenerator)
    {
        _ruleSets = ruleSets;
        _steps = steps;
        _store = store;
        _clock = clock;
        _idGenerator = idGenerator;
    }

    /// <summary>
    /// Starts a check.
    /// </summary>
    /// <param name="audit">What to check: the rules, the period and the way of contact.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task StartAsync(OutboundAudit audit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(audit);

        audit.ItemId = _idGenerator.GenerateUniqueId();
        audit.CreatedUtc = _clock.UtcNow;
        audit.RuleSetVersion = audit.Rules == OutboundAuditRules.Today ? _ruleSets.GetRuleSet().Version : null;

        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(audit, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        await _steps.RequestAsync(OutboundAuditStep.StepName, new Dictionary<string, string>(StringComparer.Ordinal) { [audit.ItemId] = string.Empty });
    }

    /// <summary>
    /// Finds a check.
    /// </summary>
    /// <param name="itemId">The identifier of the check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<OutboundAudit> FindAsync(string itemId, CancellationToken cancellationToken = default)
    {
        await using var session = _store.CreateSession();

        return await FindAsync(session, itemId, cancellationToken);
    }

    /// <summary>
    /// Lists the checks, the newest first.
    /// </summary>
    /// <param name="skip">How many to leave out.</param>
    /// <param name="take">How many to give.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The checks of the page, and how many there are.</returns>
    public async Task<(IReadOnlyList<OutboundAudit> Audits, int Count)> PageAsync(int skip, int take, CancellationToken cancellationToken = default)
    {
        await using var session = _store.CreateSession();

        var audits = session.Query<OutboundAudit, OutboundAuditIndex>(collection: OutboundRulesConstants.CollectionName);

        return (
            [.. await audits
                .OrderByDescending(index => index.CreatedUtc)
                .ThenByDescending(index => index.Id)
                .Skip(skip)
                .Take(Math.Clamp(take, 1, MaximumPageSize))
                .ListAsync(cancellationToken)],
            await audits.CountAsync(cancellationToken));
    }

    /// <summary>
    /// Goes on with a check that runs.
    /// </summary>
    /// <param name="itemId">The identifier of the check.</param>
    /// <param name="changeAsync">Does a part of the work. It gets the session to read the decisions with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The check, or <see langword="null"/> when it is gone or has ended.</returns>
    public async Task<OutboundAudit> ContinueAsync(string itemId, Func<OutboundAudit, ISession, Task> changeAsync, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeAsync);

        await using var session = _store.CreateSession();

        var audit = await FindAsync(session, itemId, cancellationToken);

        if (audit?.State != OutboundCheckState.Running)
        {
            return null;
        }

        await changeAsync(audit, session);

        if (audit.State != OutboundCheckState.Running)
        {
            audit.EndedUtc = _clock.UtcNow;
        }

        await session.SaveAsync(audit, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        return audit;
    }

    private static Task<OutboundAudit> FindAsync(ISession session, string itemId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(itemId)
            ? Task.FromResult<OutboundAudit>(null)
            : session
                .Query<OutboundAudit, OutboundAuditIndex>(index => index.ItemId == itemId, collection: OutboundRulesConstants.CollectionName)
                .FirstOrDefaultAsync(cancellationToken);
}
