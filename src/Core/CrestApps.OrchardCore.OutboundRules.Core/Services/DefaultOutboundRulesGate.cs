using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Telemetry;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// The gate every outbound call and text passes: collects the facts, judges them, stores the decision and issues the
/// permit. Whatever goes wrong refuses.
/// </summary>
public sealed class DefaultOutboundRulesGate : IOutboundRulesGate
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly IOutboundRuleSetProvider _ruleSets;
    private readonly OutboundRuleEvaluator _evaluator;
    private readonly OutboundFactCollector _collector;
    private readonly OutboundRulesSettingsReader _settings;
    private readonly IOutboundDecisionStore _store;
    private readonly IEnumerable<IOutboundRefusalObserver> _refusalObservers;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly TimeProvider _timeProvider;
    private readonly OutboundSourceOptions _sources;
    private readonly OutboundRulesOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultOutboundRulesGate"/> class.
    /// </summary>
    /// <param name="ruleSets">Gives the rules in force.</param>
    /// <param name="evaluator">Judges a contact.</param>
    /// <param name="collector">Collects the facts.</param>
    /// <param name="settings">Reads the site's settings.</param>
    /// <param name="store">Keeps the decisions.</param>
    /// <param name="refusalObservers">Are told when a contact is refused.</param>
    /// <param name="distributedLock">The lock that makes the contacts to one number take turns.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="timeProvider">The time provider, which limits how long a decision takes.</param>
    /// <param name="sources">The registered paths.</param>
    /// <param name="options">The host's settings.</param>
    /// <param name="logger">The logger.</param>
    public DefaultOutboundRulesGate(
        IOutboundRuleSetProvider ruleSets,
        OutboundRuleEvaluator evaluator,
        OutboundFactCollector collector,
        OutboundRulesSettingsReader settings,
        IOutboundDecisionStore store,
        IEnumerable<IOutboundRefusalObserver> refusalObservers,
        IDistributedLock distributedLock,
        IClock clock,
        TimeProvider timeProvider,
        IOptions<OutboundSourceOptions> sources,
        IOptions<OutboundRulesOptions> options,
        ILogger<DefaultOutboundRulesGate> logger)
    {
        _ruleSets = ruleSets;
        _evaluator = evaluator;
        _collector = collector;
        _settings = settings;
        _store = store;
        _refusalObservers = refusalObservers;
        _distributedLock = distributedLock;
        _clock = clock;
        _timeProvider = timeProvider;
        _sources = sources.Value;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<OutboundDecision> DecideAsync(OutboundContactRequest request, CancellationToken cancellationToken = default)
    {
        ValidateAttempt(request);

        return await RunAsync("decide", request, async token =>
        {
            var known = await _store.FindAsync(request.AttemptKey, token);
            var judged = await JudgeAsync(request, known?.Overrides, isPreview: false, asIfEnforced: false, atUtc: null, token);

            // Work that waits is asked about again and again. The same answer isn't written again, and an attempt that was
            // made keeps the evidence it was made with.
            if (known is not null && (known.AttemptedUtc is not null || IsSameAnswer(known, judged)))
            {
                return judged.Decision with { DecisionId = known.ItemId };
            }

            var record = await _store.SaveAsync(
                request.AttemptKey,
                () => CreateRecord(judged.Request),
                record =>
                {
                    if (record.AttemptedUtc is not null)
                    {
                        return false;
                    }

                    record.Request = judged.Request;
                    record.Apply(judged.Decision, judged.Facts.All);

                    return true;
                },
                token);

            await NotifyRefusedAsync(judged, token);

            return judged.Decision with { DecisionId = record.ItemId };
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<OutboundConfirmation> ConfirmAsync(
        string attemptKey,
        OutboundConfirmOptions options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(attemptKey);

        OutboundDecisionRecord known;

        try
        {
            known = await _store.FindAsync(attemptKey, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The decision of an outbound attempt couldn't be read, so the contact isn't made.");

            return new OutboundConfirmation
            {
                Decision = CreateRefusal(attemptKey, purpose: null, OutboundReasonCodes.GateUnavailable, exception.GetType().Name),
            };
        }

        if (known is null || known.DestinationHash is not null)
        {
            return new OutboundConfirmation
            {
                Decision = CreateRefusal(attemptKey, purpose: null, OutboundReasonCodes.AttemptNotFound, detail: null),
            };
        }

        return await ConfirmAsync(known.Request, options ?? new OutboundConfirmOptions(), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<OutboundConfirmation> AuthorizeAsync(
        OutboundContactRequest request,
        OutboundConfirmOptions options = null,
        CancellationToken cancellationToken = default)
    {
        ValidateAttempt(request);

        return ConfirmAsync(request, options ?? new OutboundConfirmOptions(), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<OutboundDecision> PreviewAsync(
        OutboundContactRequest request,
        OutboundPreviewOptions options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return RunAsync("preview", request, async token =>
        {
            var judged = await JudgeAsync(
                request,
                overrides: null,
                isPreview: true,
                asIfEnforced: options?.AsIfEnforced == true,
                options?.AtUtc,
                token);

            return judged.Decision with { Facts = judged.Facts.All };
        }, cancellationToken);
    }

    private async Task<OutboundConfirmation> ConfirmAsync(
        OutboundContactRequest request,
        OutboundConfirmOptions options,
        CancellationToken cancellationToken)
    {
        OutboundPermit permit = null;

        if (options.CallerId.HasValue)
        {
            request = request with { CallerId = options.CallerId };
        }

        var decision = await RunAsync("confirm", request, async token =>
        {
            // The last contact a cap allows can be asked for by two workers at once. They take turns, and the second one
            // sees the permit of the first.
            var (locker, isLocked) = await _distributedLock.TryAcquireLockAsync(GetLockKey(request), _lockTimeout, _lockExpiration);

            if (!isLocked)
            {
                return CreateRefusal(request.AttemptKey, request.Purpose, OutboundReasonCodes.GateUnavailable, "lock");
            }

            await using var acquired = locker;

            var known = await _store.FindAsync(request.AttemptKey, token);

            if (WasMade(known, options))
            {
                return CreateRefusal(request.AttemptKey, request.Purpose, OutboundReasonCodes.AttemptAlreadyUsed, options.LegRole) with
                {
                    DecisionId = known.ItemId,
                };
            }

            var judged = await JudgeAsync(request, known?.Overrides, isPreview: false, asIfEnforced: false, atUtc: null, token);
            var permitState = judged.Decision.IsAllowed ? CreatePermitState(judged.Decision) : null;
            var wasMade = false;

            var record = await _store.SaveAsync(
                request.AttemptKey,
                () => CreateRecord(judged.Request),
                record =>
                {
                    wasMade = WasMade(record, options);

                    if (wasMade)
                    {
                        return false;
                    }

                    record.Request = judged.Request;
                    record.Apply(judged.Decision, judged.Facts.All);

                    // An older permit ends with the new one: only the newest can be used.
                    record.Permit = permitState;

                    if (permitState is not null)
                    {
                        MarkOverridesUsed(record, judged.Decision);
                    }

                    return true;
                },
                token);

            if (wasMade)
            {
                return CreateRefusal(request.AttemptKey, request.Purpose, OutboundReasonCodes.AttemptAlreadyUsed, options.LegRole) with
                {
                    DecisionId = record.ItemId,
                };
            }

            var decision = judged.Decision with { DecisionId = record.ItemId };

            if (known is null || !IsSameAnswer(known, judged))
            {
                await NotifyRefusedAsync(judged, token);
            }

            if (permitState is not null)
            {
                permit = new OutboundPermit(
                    permitState.Id,
                    record.ItemId,
                    record.AttemptKey,
                    judged.Request.Channel,
                    judged.Request.Destination,
                    judged.Request.CallerId,
                    decision.PermittedCallerIds,
                    decision.Obligations,
                    permitState.IssuedUtc,
                    permitState.ExpiresUtc);
            }

            return decision;
        }, cancellationToken);

        return new OutboundConfirmation
        {
            Decision = decision,
            // Something may have failed after the permit was made; then the decision refuses, and there is none.
            Permit = decision.IsAllowed ? permit : null,
        };
    }

    private async Task NotifyRefusedAsync(Judged judged, CancellationToken cancellationToken)
    {
        if (judged.Decision.IsAllowed)
        {
            return;
        }

        foreach (var observer in _refusalObservers)
        {
            try
            {
                await observer.RefusedAsync(judged.Request, judged.Decision, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "'{Observer}' failed on a refused contact. The contact stays refused.", observer.GetType().Name);
            }
        }
    }

    private async Task<Judged> JudgeAsync(
        OutboundContactRequest request,
        OutboundOverride[] overrides,
        bool isPreview,
        bool asIfEnforced,
        DateTime? atUtc,
        CancellationToken cancellationToken)
    {
        var nowUtc = atUtc ?? _clock.UtcNow;

        if (string.IsNullOrEmpty(request.SourceKey) || !_sources.Sources.TryGetValue(request.SourceKey, out var source))
        {
            return new Judged(
                request,
                OutboundFacts.Empty,
                CreateRefusal(request.AttemptKey, request.Purpose, OutboundReasonCodes.SourceNotRegistered, request.SourceKey));
        }

        request = await CompleteAsync(request, source);

        if (!string.Equals(request.Channel, source.Channel, StringComparison.OrdinalIgnoreCase) || !source.Permits(request.Purpose))
        {
            return new Judged(
                request,
                OutboundFacts.Empty,
                CreateRefusal(request.AttemptKey, request.Purpose, OutboundReasonCodes.SourceNotPermitted, $"{request.Channel}/{request.Purpose}"));
        }

        var ruleSet = _ruleSets.GetRuleSet();
        var facts = await _collector.CollectAsync(request, ruleSet, _evaluator.FactKeys, nowUtc, isPreview, cancellationToken);

        // The sources may have taken a moment, and the hours end at a second.
        nowUtc = atUtc ?? _clock.UtcNow;

        var decision = _evaluator.Evaluate(
            ruleSet,
            request,
            facts,
            nowUtc,
            TimeSpan.FromMinutes(Math.Max(1, _options.RetryMinutes)),
            asIfEnforced);

        foreach (var failed in decision.Results.Where(result => result.ReasonCode == OutboundReasonCodes.GateUnavailable))
        {
            _logger.LogError("The outbound rule '{Rule}' failed with {Problem}, so the contact isn't made.", failed.RuleId, failed.Detail);
        }

        return new Judged(request, facts, ApplyOverrides(decision, request, overrides, nowUtc));
    }

    private static OutboundDecision ApplyOverrides(
        OutboundDecision decision,
        OutboundContactRequest request,
        OutboundOverride[] overrides,
        DateTime nowUtc)
    {
        // Only a person can set a refusal aside, and only for a contact they make themselves.
        if (overrides is null || overrides.Length == 0 || request.Technology.IsAutomated())
        {
            return decision;
        }

        var results = decision.Results
            .Select(result => result.Overridable &&
                result.Outcome != OutboundOutcome.Allowed &&
                overrides.Any(item => item.ExpiresUtc > nowUtc &&
                    item.Destination == request.Destination &&
                    string.Equals(item.RuleId, result.RuleId, StringComparison.Ordinal))
                    ? result with { Overridden = true }
                    : result)
            .ToArray();

        return OutboundRuleEvaluator.Recombine(decision with { Results = results });
    }

    private static void MarkOverridesUsed(OutboundDecisionRecord record, OutboundDecision decision)
    {
        foreach (var item in record.Overrides.Where(item => decision.Results.Any(result => result.Overridden && result.RuleId == item.RuleId)))
        {
            item.UsedUtc ??= decision.DecidedUtc;
        }
    }

    private async Task<OutboundContactRequest> CompleteAsync(OutboundContactRequest request, OutboundSource source)
    {
        if (string.IsNullOrEmpty(request.Purpose) && source.UsesHandDialedPurpose)
        {
            var settings = await _settings.GetAsync();

            request = request with
            {
                Purpose = settings.HandDialedPurpose,
                PurposeClaimedBy = settings.HandDialedPurposeClaimedBy,
            };
        }

        return request with
        {
            SourceKey = source.Key,
            Channel = string.IsNullOrEmpty(request.Channel) ? source.Channel : request.Channel,
            Purpose = OutboundPurposes.Normalize(string.IsNullOrEmpty(request.Purpose) ? source.DefaultPurpose : request.Purpose),
            Technology = request.Technology == OutboundTechnology.None ? source.Technology : request.Technology,
        };
    }

    private OutboundPermitState CreatePermitState(OutboundDecision decision)
    {
        var nowUtc = _clock.UtcNow;
        var expiresUtc = nowUtc + _options.PermitLifetime;

        // A permit never outlives the hours it was given in.
        if (decision.ValidUntilUtc is DateTime validUntilUtc && validUntilUtc < expiresUtc)
        {
            expiresUtc = validUntilUtc;
        }

        return new OutboundPermitState
        {
            Id = IdGenerator.GenerateId(),
            IssuedUtc = nowUtc,
            ExpiresUtc = expiresUtc,
        };
    }

    private OutboundDecisionRecord CreateRecord(OutboundContactRequest request)
        => new()
        {
            ItemId = IdGenerator.GenerateId(),
            AttemptKey = request.AttemptKey,
            Request = request,
            CreatedUtc = _clock.UtcNow,
        };

    private static bool WasMade(OutboundDecisionRecord record, OutboundConfirmOptions options)
        => record is not null && !options.IsRepeat && record.UsedRoles.ContainsKey(options.LegRole);

    private static bool IsSameAnswer(OutboundDecisionRecord record, Judged judged)
        => record.Outcome == judged.Decision.Outcome &&
            record.NotBeforeUtc == judged.Decision.NotBeforeUtc &&
            string.Equals(record.ReasonCode, judged.Decision.ReasonCode, StringComparison.Ordinal) &&
            string.Equals(record.RuleId, judged.Decision.DecidingResult?.RuleId, StringComparison.Ordinal) &&
            string.Equals(record.RuleSetVersion, judged.Decision.RuleSetVersion, StringComparison.Ordinal) &&
            string.Equals(record.Request.Purpose, judged.Request.Purpose, StringComparison.Ordinal) &&
            record.Request.Destination == judged.Request.Destination &&
            record.Request.CallerId == judged.Request.CallerId;

    private async Task<OutboundDecision> RunAsync(
        string step,
        OutboundContactRequest request,
        Func<CancellationToken, Task<OutboundDecision>> askAsync,
        CancellationToken cancellationToken)
    {
        var source = string.IsNullOrEmpty(request.SourceKey) ? null : _sources.Sources.GetValueOrDefault(request.SourceKey);
        var started = _timeProvider.GetTimestamp();

        using var timeLimit = new CancellationTokenSource(source?.TimeLimit ?? TimeSpan.FromSeconds(10), _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeLimit.Token);

        OutboundDecision decision;

        try
        {
            decision = await askAsync(linked.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "The outbound rules couldn't decide about a contact of '{Source}', so it isn't made.", source?.Key ?? OutboundRulesTelemetry.UnknownSource);

            decision = CreateRefusal(
                request.AttemptKey,
                request.Purpose,
                OutboundReasonCodes.GateUnavailable,
                timeLimit.IsCancellationRequested ? "time-limit" : exception.GetType().Name);
        }

        OutboundRulesTelemetry.RecordDecision(source?.Key ?? OutboundRulesTelemetry.UnknownSource, step, decision, _timeProvider.GetElapsedTime(started));

        return decision;
    }

    private OutboundDecision CreateRefusal(string attemptKey, string purpose, string reasonCode, string detail)
        => new()
        {
            AttemptKey = attemptKey,
            Purpose = purpose,
            Outcome = OutboundOutcome.Refused,
            DecidedUtc = _clock.UtcNow,
            Results = [OutboundRuleEvaluator.CreateRefusal(reasonCode, detail)],
        };

    private static string GetLockKey(OutboundContactRequest request)
        => $"OutboundRules:{(request.Destination.HasValue ? request.Destination.Value : request.AttemptKey)}";

    private static void ValidateAttempt(OutboundContactRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrEmpty(request.AttemptKey))
        {
            throw new ArgumentException("A contact needs the stable key of its attempt.", nameof(request));
        }

        if (request.AttemptKey.Length > Indexes.OutboundDecisionIndex.AttemptKeyLength)
        {
            throw new ArgumentException("The attempt's key is too long.", nameof(request));
        }
    }

    private sealed record Judged(
        OutboundContactRequest Request,
        OutboundFacts Facts,
        OutboundDecision Decision);
}
