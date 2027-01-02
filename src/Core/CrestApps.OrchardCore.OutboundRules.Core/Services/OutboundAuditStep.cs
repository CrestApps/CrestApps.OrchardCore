using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Makes the decisions of a period again, a part at a time, so that a year of them doesn't hold up the site.
/// </summary>
public sealed class OutboundAuditStep : IResumableStep
{
    /// <summary>
    /// The name of the step.
    /// </summary>
    public const string StepName = "OutboundRules.Audits";

    private const int PageSize = 500;

    private static readonly TimeSpan _runTime = TimeSpan.FromSeconds(50);

    private readonly Dictionary<string, OutboundRuleSet> _ruleSets = new(StringComparer.Ordinal);
    private readonly OutboundAudits _audits;
    private readonly OutboundReplayer _replayer;
    private readonly OutboundRuleSetArchive _archive;
    private readonly OutboundRuleConfirmationStore _confirmations;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundAuditStep"/> class.
    /// </summary>
    /// <param name="audits">The checks.</param>
    /// <param name="replayer">What makes a decision again.</param>
    /// <param name="archive">The rules of every version.</param>
    /// <param name="confirmations">Today's reviews.</param>
    /// <param name="timeProvider">The time the work takes.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public OutboundAuditStep(
        OutboundAudits audits,
        OutboundReplayer replayer,
        OutboundRuleSetArchive archive,
        OutboundRuleConfirmationStore confirmations,
        TimeProvider timeProvider,
        ILogger<OutboundAuditStep> logger,
        IStringLocalizer<OutboundAuditStep> stringLocalizer)
    {
        _audits = audits;
        _replayer = replayer;
        _archive = archive;
        _confirmations = confirmations;
        _timeProvider = timeProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var started = _timeProvider.GetTimestamp();

        while (context.Data.Count > 0 && _timeProvider.GetElapsedTime(started) < _runTime)
        {
            var itemId = context.Data.Keys.First();

            if (!await ContinueAsync(itemId, cancellationToken))
            {
                context.Data.Remove(itemId);
            }
        }

        return context.Data.Count == 0;
    }

    private async Task<bool> ContinueAsync(string itemId, CancellationToken cancellationToken)
    {
        var audit = await _audits.ContinueAsync(itemId, async (audit, session) =>
        {
            try
            {
                await CheckPageAsync(audit, session, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The check '{AuditId}' of past outbound decisions couldn't go on.", audit.ItemId);

                audit.State = OutboundCheckState.Failed;
                audit.Problem = S["Something went wrong. Start the check again, and look in the site's log when it happens again."];
            }
        }, cancellationToken);

        return audit?.State == OutboundCheckState.Running;
    }

    private async Task CheckPageAsync(OutboundAudit audit, ISession session, CancellationToken cancellationToken)
    {
        var isToday = audit.Rules == OutboundAuditRules.Today;
        var today = isToday ? await FindRulesAsync(audit.RuleSetVersion, cancellationToken) : null;

        if (isToday && today is null)
        {
            audit.State = OutboundCheckState.Failed;
            audit.Problem = S["The site was updated and has other rules now. Start the check again."];

            return;
        }

        var reviews = isToday
            ? (await _confirmations.ListAsync()).Select(item => item.ToFact()).ToArray()
            : null;
        var records = await ListAsync(audit, session, cancellationToken);

        foreach (var record in records)
        {
            var rules = today ?? await FindRulesAsync(record.RuleSetVersion, cancellationToken);

            audit.Add(record, rules is null ? null : _replayer.Replay(record, rules, reviews));
            audit.Cursor = record.Id;
        }

        if (records.Count < PageSize)
        {
            audit.State = OutboundCheckState.Done;
        }
    }

    private static async Task<IReadOnlyCollection<OutboundDecisionRecord>> ListAsync(OutboundAudit audit, ISession session, CancellationToken cancellationToken)
    {
        var query = session
            .Query<OutboundDecisionRecord, OutboundDecisionIndex>(
                index => index.CreatedUtc >= audit.FromUtc && index.CreatedUtc < audit.ToUtc && index.DocumentId > audit.Cursor,
                collection: OutboundRulesConstants.CollectionName);

        if (!string.IsNullOrEmpty(audit.SourceKey))
        {
            query = query.Where(index => index.SourceKey == audit.SourceKey);
        }

        return [.. await query
            .OrderBy(index => index.DocumentId)
            .Take(PageSize)
            .ListAsync(cancellationToken)];
    }

    private async Task<OutboundRuleSet> FindRulesAsync(string version, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(version))
        {
            return null;
        }

        if (!_ruleSets.TryGetValue(version, out var ruleSet))
        {
            _ruleSets[version] = ruleSet = await _archive.FindAsync(version, cancellationToken);
        }

        return ruleSet;
    }
}
