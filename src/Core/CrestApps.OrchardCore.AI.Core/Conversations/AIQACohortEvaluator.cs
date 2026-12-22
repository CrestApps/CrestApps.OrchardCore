using System.Diagnostics;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes.AIChat;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Indexes;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Scores a QA cohort's sample of closed conversations: each conversation of the cohort's profiles is sampled by a stable
/// hash of its identifier, and the sampled ones are evaluated once, after they close, against the cohort's criteria, with
/// the knowledge-base check when the cohort asks for it.
/// </summary>
/// <remarks>
/// A pass reads the conversations by their last activity, from the cohort's cursor on. Closing a conversation does not
/// change its last activity, so one that is still open when the cursor passes it is remembered in
/// <see cref="AIQACohort.Progress"/> and scored once it closes; so is one that could not be scored, which is tried again a
/// few times.
/// </remarks>
public sealed class AIQACohortEvaluator
{
    /// <summary>
    /// The most conversations one pass scores per cohort.
    /// </summary>
    public const int BatchSize = 50;

    /// <summary>
    /// How many times a conversation is tried before it is given up.
    /// </summary>
    public const int MaxAttempts = 5;

    // How many conversations one pass reads from the index: open ones and ones out of the sample are only passed.
    private const int ScanSize = 500;

    // How many identifiers one query looks up.
    private const int LookupSize = 500;

    // How many conversations a cohort remembers behind its cursor, so its document stays small.
    private const int MaxPending = 5000;

    // A judge that fails this many times in a row is most likely down, so the pass stops instead of failing them all.
    private const int MaxConsecutiveFailures = 5;

    // A conversation saved by a slow request appears later than its last activity, so the newest ones wait for a next pass.
    private static readonly TimeSpan _settleTime = TimeSpan.FromMinutes(5);

    // A stored time holds whole seconds, and saving a conversation again cuts its last activity down to them, so the cursor
    // is a whole second too and the conversations of that second are told apart by their identifiers.
    private static readonly TimeSpan _cursorPrecision = TimeSpan.FromSeconds(1);

    // How far a cohort that kept only a cursor looks back once, for conversations that closed after the cursor passed them.
    private static readonly TimeSpan _upgradeWindow = TimeSpan.FromDays(1);

    // How long after each failed attempt a conversation is tried again.
    private static readonly TimeSpan[] _retryDelays =
    [
        TimeSpan.FromMinutes(10),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(6),
        TimeSpan.FromHours(24),
    ];

    private readonly ISession _session;
    private readonly YesSqlStoreOptions _storeOptions;
    private readonly IAIChatSessionPromptStore _promptStore;
    private readonly IAIProfileManager _profileManager;
    private readonly AIConversationEvaluationService _evaluationService;
    private readonly AIConversationKnowledgeCollector _knowledgeCollector;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIQACohortEvaluator"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="storeOptions">The YesSql store options, which name the AI collection.</param>
    /// <param name="promptStore">The chat session prompt store.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="evaluationService">Scores the conversations.</param>
    /// <param name="knowledgeCollector">Finds what the knowledge base holds on what was asked.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public AIQACohortEvaluator(
        ISession session,
        IOptions<YesSqlStoreOptions> storeOptions,
        IAIChatSessionPromptStore promptStore,
        IAIProfileManager profileManager,
        AIConversationEvaluationService evaluationService,
        AIConversationKnowledgeCollector knowledgeCollector,
        IClock clock,
        ILogger<AIQACohortEvaluator> logger)
    {
        _session = session;
        _storeOptions = storeOptions.Value;
        _promptStore = promptStore;
        _profileManager = profileManager;
        _evaluationService = evaluationService;
        _knowledgeCollector = knowledgeCollector;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Whether a conversation falls in a cohort's sample. Stable, so a conversation is in or out for good.
    /// </summary>
    /// <param name="cohortId">The cohort.</param>
    /// <param name="sessionId">The conversation.</param>
    /// <param name="samplePercent">The share sampled, from 1 to 100.</param>
    /// <returns><see langword="true"/> when the conversation is scored.</returns>
    public static bool IsSampled(string cohortId, string sessionId, int samplePercent)
    {
        if (samplePercent >= 100)
        {
            return true;
        }

        if (samplePercent <= 0 || string.IsNullOrEmpty(sessionId))
        {
            return false;
        }

        // FNV-1a over the characters: stable across processes and versions, unlike string.GetHashCode.
        var hash = 2166136261u;

        foreach (var character in $"{cohortId}:{sessionId}")
        {
            hash = (hash ^ character) * 16777619u;
        }

        return hash % 100 < samplePercent;
    }

    /// <summary>
    /// Scores the cohort's next conversations and moves its cursor past them. Each evaluation is committed as soon as it is
    /// made; save the cohort afterwards.
    /// </summary>
    /// <param name="cohort">The cohort.</param>
    /// <param name="evaluations">
    /// Receives each evaluation once it is committed, so the caller also has those of a pass that fails later.
    /// </param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task EvaluateNextAsync(AIQACohort cohort, ICollection<AIConversationEvaluation> evaluations, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cohort);
        ArgumentNullException.ThrowIfNull(evaluations);

        using var telemetry = TelemetryScope.Start(
            AIModuleTelemetry.ActivitySource,
            "crestapps.ai.eval.qa_cohort",
            AIModuleTelemetry.EvaluationDuration,
            new TagList
            {
                { AIModuleTelemetry.KindTag, AIModuleTelemetry.KindQACohort },
            });

        telemetry.SetSpanTag("crestapps.ai.qa_cohort.id", cohort.ItemId);

        try
        {
            var failed = await EvaluateNextCoreAsync(cohort, evaluations, cancellationToken);

            telemetry.SetSpanTag("crestapps.ai.eval.count", evaluations.Count);

            if (failed > 0)
            {
                // Conversations that could not be scored were logged, and are tried again later.
                telemetry.SetOutcome(AIModuleTelemetry.OutcomePartial);
            }
            else if (evaluations.Count == 0)
            {
                telemetry.SetOutcome(CrestAppsOrchardCoreTelemetry.OutcomeSkipped);
            }
            else
            {
                telemetry.Succeed();
            }
        }
        catch (Exception ex)
        {
            telemetry.Fail(ex);

            throw;
        }
    }

    private async Task<int> EvaluateNextCoreAsync(AIQACohort cohort, ICollection<AIConversationEvaluation> evaluations, CancellationToken cancellationToken)
    {
        var pass = new CohortPass(AIConversationEvaluator.ParseCriteria(cohort.Criteria), _clock.UtcNow, evaluations);

        if (!cohort.Enabled || cohort.ProfileIds is not { Count: > 0 })
        {
            return pass.Failed;
        }

        var profileIds = cohort.ProfileIds.Distinct(StringComparer.Ordinal).ToArray();

        await RememberConversationsBehindTheCursorAsync(cohort, profileIds, cancellationToken);
        await ScorePendingAsync(cohort, profileIds, pass, cancellationToken);
        await ScoreNewAsync(cohort, profileIds, pass, cancellationToken);

        var pending = cohort.Progress.Pending;

        if (pending.Count > MaxPending)
        {
            _logger.LogWarning(
                "QA cohort '{CohortId}' has more than {MaxPending} conversations waiting to close, so the oldest {Count} are not scored.",
                cohort.ItemId.SanitizeLogValue(),
                MaxPending,
                pending.Count - MaxPending);

            pending.RemoveRange(0, pending.Count - MaxPending);
        }

        return pass.Failed;
    }

    /// <summary>
    /// Remembers the open conversations the cursor is already past, once for each profile: those of a new cohort, of a
    /// profile added to it, and of a cohort that kept only a cursor before. The last one also looks at the conversations
    /// that closed shortly before; the ones already scored are left alone.
    /// </summary>
    private async Task RememberConversationsBehindTheCursorAsync(AIQACohort cohort, string[] profileIds, CancellationToken cancellationToken)
    {
        var isFirstPass = cohort.Progress is null;
        var progress = cohort.Progress ??= new AIQACohortProgress();
        var addedIds = profileIds.Except(progress.ProfileIds, StringComparer.Ordinal).ToArray();

        progress.ProfileIds = [.. profileIds];

        // Without a cursor every conversation is still ahead.
        if (addedIds.Length == 0 || cohort.CursorUtc is null)
        {
            return;
        }

        var cursor = ToWholeSecond(cohort.CursorUtc.Value);
        var ahead = cursor + _cursorPrecision;

        var query = _session.QueryIndex<AIChatSessionIndex>(
            index => index.ProfileId.IsIn(addedIds) && index.LastActivityUtc < ahead,
            _storeOptions.AICollectionName);

        if (isFirstPass)
        {
            var closedSince = cursor - _upgradeWindow;

            query = query.Where(index => index.Status == ChatSessionStatus.Active ||
                (index.Status == ChatSessionStatus.Closed && index.LastActivityUtc >= closedSince));
        }
        else
        {
            query = query.Where(index => index.Status == ChatSessionStatus.Active);
        }

        var rows = await query
            .OrderByDescending(index => index.LastActivityUtc)
            .Take(MaxPending)
            .ListAsync(cancellationToken);

        var pendingIds = progress.Pending.Select(pending => pending.SessionId).ToHashSet(StringComparer.Ordinal);

        // Oldest first, as the ones added later are.
        foreach (var row in rows.Reverse())
        {
            if (row.LastActivityUtc >= cursor)
            {
                progress.CursorSessionIds.Add(row.SessionId);
            }

            if (IsSampled(cohort.ItemId, row.SessionId, cohort.SamplePercent) && pendingIds.Add(row.SessionId))
            {
                progress.Pending.Add(new AIQACohortPendingSession { SessionId = row.SessionId });
            }
        }
    }

    private async Task ScorePendingAsync(AIQACohort cohort, string[] profileIds, CohortPass pass, CancellationToken cancellationToken)
    {
        var progress = cohort.Progress;
        var ahead = ToWholeSecond(cohort.CursorUtc ?? DateTime.MinValue) + _cursorPrecision;
        var due = progress.Pending.Where(pending => pending.NotBeforeUtc is null || pending.NotBeforeUtc <= pass.StartedUtc).ToList();

        if (due.Count == 0)
        {
            return;
        }

        var rows = new Dictionary<string, AIChatSessionIndex>(StringComparer.Ordinal);

        foreach (var ids in due.Select(pending => pending.SessionId).Chunk(LookupSize))
        {
            foreach (var row in await _session.QueryIndex<AIChatSessionIndex>(index => index.SessionId.IsIn(ids), _storeOptions.AICollectionName).ListAsync(cancellationToken))
            {
                rows[row.SessionId] = row;
            }
        }

        var closed = new List<AIQACohortPendingSession>();

        foreach (var pending in due)
        {
            // One with newer activity is ahead of the cursor again, where it is found like any other. One that is gone,
            // abandoned or of a profile no longer in the cohort is never scored.
            if (!rows.TryGetValue(pending.SessionId, out var row) ||
                row.Status is not (ChatSessionStatus.Active or ChatSessionStatus.Closed) ||
                row.LastActivityUtc >= ahead ||
                !profileIds.Contains(row.ProfileId, StringComparer.Ordinal))
            {
                progress.Pending.Remove(pending);
            }
            else if (row.Status == ChatSessionStatus.Closed)
            {
                closed.Add(pending);
            }
        }

        var conversations = new ConversationBatches(this, cohort, closed.Select(pending => pending.SessionId));

        foreach (var pending in closed)
        {
            if (pass.IsOver)
            {
                return;
            }

            var chatSession = await conversations.TakeAsync(pending.SessionId, cancellationToken);

            // A cohort scores the conversations that close from its creation on.
            if (chatSession is null || (pending.Attempts == 0 && (chatSession.ClosedAtUtc ?? chatSession.LastActivityUtc) < cohort.CreatedUtc))
            {
                progress.Pending.Remove(pending);
            }
            else if (await TryScoreAsync(cohort, chatSession, pass, cancellationToken))
            {
                progress.Pending.Remove(pending);
            }
            else
            {
                PlanRetry(cohort, pending, pass);
            }
        }
    }

    private async Task ScoreNewAsync(AIQACohort cohort, string[] profileIds, CohortPass pass, CancellationToken cancellationToken)
    {
        var progress = cohort.Progress;
        var cursor = ToWholeSecond(cohort.CursorUtc ?? DateTime.MinValue);
        var ahead = cursor + _cursorPrecision;
        var settledUtc = pass.StartedUtc - _settleTime;
        var cursorSessionIds = progress.CursorSessionIds.ToHashSet(StringComparer.Ordinal);
        var pendingIds = progress.Pending.Select(pending => pending.SessionId).ToHashSet(StringComparer.Ordinal);

        var rows = (await _session.QueryIndex<AIChatSessionIndex>(
                index => index.ProfileId.IsIn(profileIds) && index.LastActivityUtc >= cursor && index.LastActivityUtc <= settledUtc,
                _storeOptions.AICollectionName)
            .OrderBy(index => index.LastActivityUtc)
            .ThenBy(index => index.SessionId)
            .Take(ScanSize + cursorSessionIds.Count)
            .ListAsync(cancellationToken))
            .Where(row => row.LastActivityUtc >= ahead || !cursorSessionIds.Contains(row.SessionId))
            .ToList();

        var conversations = new ConversationBatches(this, cohort, rows.Where(IsToScore).Select(row => row.SessionId));

        foreach (var row in rows)
        {
            if (IsToScore(row))
            {
                // Before the cursor moves, so the next pass starts with this one.
                if (pass.IsOver)
                {
                    return;
                }

                var chatSession = await conversations.TakeAsync(row.SessionId, cancellationToken);

                if (chatSession is not null && !await TryScoreAsync(cohort, chatSession, pass, cancellationToken))
                {
                    var pending = new AIQACohortPendingSession { SessionId = row.SessionId };

                    progress.Pending.Add(pending);
                    PlanRetry(cohort, pending, pass);
                }
            }
            else if (row.Status == ChatSessionStatus.Active && IsSampled(cohort.ItemId, row.SessionId, cohort.SamplePercent) && pendingIds.Add(row.SessionId))
            {
                progress.Pending.Add(new AIQACohortPendingSession { SessionId = row.SessionId });
            }

            MoveCursor(cohort, row);
        }

        bool IsToScore(AIChatSessionIndex row)
            => row.Status == ChatSessionStatus.Closed &&
                !pendingIds.Contains(row.SessionId) &&
                IsSampled(cohort.ItemId, row.SessionId, cohort.SamplePercent);
    }

    private static void MoveCursor(AIQACohort cohort, AIChatSessionIndex row)
    {
        var lastActivityUtc = ToWholeSecond(row.LastActivityUtc);

        if (cohort.CursorUtc is null || lastActivityUtc > ToWholeSecond(cohort.CursorUtc.Value))
        {
            cohort.CursorUtc = lastActivityUtc;
            cohort.Progress.CursorSessionIds.Clear();
        }

        cohort.Progress.CursorSessionIds.Add(row.SessionId);
    }

    // The index reads a time back without its kind, and a time stored without one would be shifted.
    private static DateTime ToWholeSecond(DateTime value)
        => new(value.Ticks - (value.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);

    private void PlanRetry(AIQACohort cohort, AIQACohortPendingSession pending, CohortPass pass)
    {
        pending.Attempts++;

        if (pending.Attempts < MaxAttempts)
        {
            pending.NotBeforeUtc = pass.StartedUtc + _retryDelays[pending.Attempts - 1];

            return;
        }

        cohort.Progress.Pending.Remove(pending);

        _logger.LogWarning(
            "Conversation '{SessionId}' could not be scored for QA cohort '{CohortId}' after {Attempts} attempts, so it is given up.",
            pending.SessionId.SanitizeLogValue(),
            cohort.ItemId.SanitizeLogValue(),
            pending.Attempts);
    }

    /// <summary>
    /// Scores a conversation once in a pass.
    /// </summary>
    /// <returns><see langword="true"/> when it was scored or has nothing to score; <see langword="false"/> when it failed.</returns>
    private async Task<bool> TryScoreAsync(AIQACohort cohort, AIChatSession chatSession, CohortPass pass, CancellationToken cancellationToken)
    {
        AIConversationEvaluation evaluation = null;

        try
        {
            var turns = AIConversationTranscript.GetTurns(await _promptStore.GetPromptsAsync(chatSession.SessionId));

            if (!turns.Any(turn => turn.Role == AIConversationTurn.CustomerRole))
            {
                return true;
            }

            pass.Attempts++;

            var profile = await _profileManager.FindByIdAsync(chatSession.ProfileId, cancellationToken);
            var knowledge = cohort.CheckKnowledge
                ? await _knowledgeCollector.CollectAsync(profile, turns, cancellationToken)
                : null;

            evaluation = await _evaluationService.EvaluateTurnsAsync(
                profile,
                chatSession,
                turns,
                pass.Criteria,
                cohort.PassingScore,
                cohort.GetLabel(),
                instructions: null,
                cohort.JudgeDeploymentName,
                knowledge,
                cohort.ItemId,
                cancellationToken);

            if (evaluation is null)
            {
                _logger.LogWarning("Conversation '{SessionId}' could not be scored for QA cohort '{CohortId}': no AI deployment can judge it.", chatSession.SessionId.SanitizeLogValue(), cohort.ItemId.SanitizeLogValue());
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // A call that timed out is an OperationCanceledException too, and is one more failure of this conversation.
            _logger.LogWarning(ex, "Conversation '{SessionId}' could not be scored for QA cohort '{CohortId}'.", chatSession.SessionId.SanitizeLogValue(), cohort.ItemId.SanitizeLogValue());
        }

        if (evaluation is null)
        {
            pass.Failed++;
            pass.ConsecutiveFailures++;

            return false;
        }

        // Committed before the next conversation, so no write stays open while a model answers. A failure ends the pass,
        // because YesSql stores nothing more in this session. The answer is paid for, so a site that stops still stores it.
        await _session.SaveChangesAsync(CancellationToken.None);

        pass.Evaluations.Add(evaluation);
        pass.ConsecutiveFailures = 0;

        return true;
    }

    /// <summary>
    /// What one pass over a cohort did so far.
    /// </summary>
    private sealed class CohortPass
    {
        public CohortPass(IReadOnlyList<string> criteria, DateTime startedUtc, ICollection<AIConversationEvaluation> evaluations)
        {
            Criteria = criteria;
            StartedUtc = startedUtc;
            Evaluations = evaluations;
        }

        public IReadOnlyList<string> Criteria { get; }

        public DateTime StartedUtc { get; }

        public ICollection<AIConversationEvaluation> Evaluations { get; }

        public int Attempts { get; set; }

        public int Failed { get; set; }

        public int ConsecutiveFailures { get; set; }

        public bool IsOver
            => Attempts >= BatchSize || ConsecutiveFailures >= MaxConsecutiveFailures;
    }

    /// <summary>
    /// Loads the conversations to score a batch at a time, in the order they are asked for, without the ones the cohort
    /// scored before.
    /// </summary>
    private sealed class ConversationBatches
    {
        private readonly AIQACohortEvaluator _evaluator;
        private readonly string _cohortId;
        private readonly string _label;
        private readonly Queue<string[]> _batches;
        private readonly HashSet<string> _loaded = new(StringComparer.Ordinal);
        private readonly Dictionary<string, AIChatSession> _sessions = new(StringComparer.Ordinal);

        public ConversationBatches(AIQACohortEvaluator evaluator, AIQACohort cohort, IEnumerable<string> sessionIds)
        {
            _evaluator = evaluator;
            _batches = new Queue<string[]>(sessionIds.Distinct(StringComparer.Ordinal).Chunk(BatchSize));
            _cohortId = cohort.ItemId;
            _label = cohort.GetLabel().Trim();
        }

        /// <summary>
        /// Takes a conversation, or <see langword="null"/> when it is gone, was scored before or was already taken.
        /// </summary>
        public async Task<AIChatSession> TakeAsync(string sessionId, CancellationToken cancellationToken)
        {
            while (!_loaded.Contains(sessionId) && _batches.TryDequeue(out var ids))
            {
                await LoadAsync(ids, cancellationToken);
            }

            return _sessions.Remove(sessionId, out var chatSession) ? chatSession : null;
        }

        private async Task LoadAsync(string[] ids, CancellationToken cancellationToken)
        {
            var session = _evaluator._session;
            var collectionName = _evaluator._storeOptions.AICollectionName;

            // Two cohorts can have one name, so an evaluation is matched by its cohort. One saved before evaluations named
            // their cohort is matched by its label.
            var scored = (await session.Query<AIConversationEvaluation, AIConversationEvaluationIndex>(
                    index => index.SessionId.IsIn(ids),
                    collectionName)
                .ListAsync(cancellationToken))
                .Where(evaluation => string.IsNullOrEmpty(evaluation.CohortId)
                    ? string.Equals(evaluation.Label, _label, StringComparison.Ordinal)
                    : string.Equals(evaluation.CohortId, _cohortId, StringComparison.Ordinal))
                .Select(evaluation => evaluation.SessionId)
                .ToHashSet(StringComparer.Ordinal);

            _loaded.UnionWith(ids);

            var toScore = ids.Where(id => !scored.Contains(id)).ToArray();

            if (toScore.Length == 0)
            {
                return;
            }

            foreach (var chatSession in await session.Query<AIChatSession, AIChatSessionIndex>(index => index.SessionId.IsIn(toScore), collectionName).ListAsync(cancellationToken))
            {
                _sessions[chatSession.SessionId] = chatSession;
            }
        }
    }
}
