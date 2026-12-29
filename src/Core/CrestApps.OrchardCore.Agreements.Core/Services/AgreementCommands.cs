using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.StateMachines;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Locking;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The agreement state machine (plan M09 G). Earlier states keep their stored names: <see cref="AgreementStatus.Paused"/>
/// is Suspended and <see cref="AgreementStatus.Canceled"/> is Cancelled.
/// </summary>
public static class AgreementStates
{
    /// <summary>
    /// The moves between states.
    /// </summary>
    public static readonly TransitionTable<AgreementStatus> Moves = new(new Dictionary<AgreementStatus, AgreementStatus[]>
    {
        [AgreementStatus.Draft] = [AgreementStatus.PendingSignature, AgreementStatus.Active],
        [AgreementStatus.PendingSignature] = [AgreementStatus.Active, AgreementStatus.Draft],
        [AgreementStatus.Active] = [AgreementStatus.Paused, AgreementStatus.Expired, AgreementStatus.Canceled, AgreementStatus.Renewed],
        [AgreementStatus.Paused] = [AgreementStatus.Active, AgreementStatus.Canceled],
        [AgreementStatus.Expired] = [AgreementStatus.Renewed],
        [AgreementStatus.Canceled] = [],
        [AgreementStatus.Renewed] = [],
    });

    /// <summary>
    /// Gives the state an action moves an agreement to.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>The state.</returns>
    public static AgreementStatus TargetOf(AgreementAction action)
        => action switch
        {
            AgreementAction.SendForSignature => AgreementStatus.PendingSignature,
            AgreementAction.Suspend => AgreementStatus.Paused,
            AgreementAction.Cancel => AgreementStatus.Canceled,
            _ => AgreementStatus.Active,
        };

    /// <summary>
    /// Tells whether an action is allowed from a state.
    /// </summary>
    /// <param name="from">The state.</param>
    /// <param name="action">The action.</param>
    /// <returns>Whether it is allowed.</returns>
    public static bool CanApply(AgreementStatus from, AgreementAction action)
        => action switch
        {
            AgreementAction.Activate => from is AgreementStatus.Draft or AgreementStatus.PendingSignature,
            AgreementAction.Sign => from == AgreementStatus.PendingSignature,
            AgreementAction.Resume => from == AgreementStatus.Paused,
            _ => Moves.CanMove(from, TargetOf(action)),
        };

    /// <summary>
    /// Tells whether an agreement's renewal is canceled with it: it hasn't started yet.
    /// </summary>
    /// <param name="renewal">The renewal.</param>
    /// <param name="nowUtc">The time it is, in UTC.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsCanceledWithItsParent(Agreement renewal, DateTime nowUtc)
        => CanApply(renewal.Status, AgreementAction.Cancel) && renewal.StartDate > AgreementPeriods.DayOf(renewal, nowUtc);
}

/// <summary>
/// What the top-ups keep on an agreement (in its <c>Properties</c>): the automatic top-ups whose charge failed, so each
/// is tried once a period and finance follows the failure.
/// </summary>
public sealed class AgreementTopUpState
{
    /// <summary>
    /// Gets or sets the keys of the automatic top-ups that couldn't be charged.
    /// </summary>
    public List<string> FailedKeys { get; set; } = [];
}

/// <summary>
/// Moves agreements through their states, renews, amends and tops them up (recipe R11). Each command holds a lock of the
/// agreement and reads it again once it has it, so it works on what the command before it left; a change made without the
/// lock, such as one saved in the editor, makes it fail instead of being overwritten. The observers are told once the
/// change is saved and the lock is free.
/// </summary>
internal sealed class AgreementCommandService : IAgreementLifecycleService, IAgreementRenewalService, IAgreementAmendmentService, IAgreementTopUpService, IAgreementMilestoneService
{
    private const string ChangedMeanwhile = "Someone else changed the agreement at the same time, so nothing was saved. Try again.";

    private static readonly JsonSerializerOptions _json = new();

    private readonly IAgreementManager _agreements;
    private readonly AgreementStore _store;
    private readonly AgreementChanges _changes;
    private readonly AgreementNotices _notices;
    private readonly ISession _session;
    private readonly IAgreementBalanceService _balances;
    private readonly IEnumerable<IAgreementTopUpCharger> _chargers;
    private readonly IDistributedLock _locks;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public AgreementCommandService(
        IAgreementManager agreements,
        AgreementStore store,
        AgreementChanges changes,
        AgreementNotices notices,
        ISession session,
        IAgreementBalanceService balances,
        IEnumerable<IAgreementTopUpCharger> chargers,
        IDistributedLock locks,
        IClock clock,
        ILogger<AgreementCommandService> logger)
    {
        _agreements = agreements;
        _store = store;
        _changes = changes;
        _notices = notices;
        _session = session;
        _balances = balances;
        _chargers = chargers;
        _locks = locks;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> ApplyAsync(string agreementId, AgreementAction action, CancellationToken cancellationToken = default)
    {
        var otherLocks = new List<ILocker>();

        // Canceling a renewal changes the agreement it renews too. An agreement is always locked before its renewal.
        var parentId = action == AgreementAction.Cancel && !string.IsNullOrEmpty(agreementId)
            ? (await _agreements.FindByIdAsync(agreementId, cancellationToken))?.ParentAgreementId
            : null;

        if (!string.IsNullOrEmpty(parentId) && !string.Equals(parentId, agreementId, StringComparison.Ordinal))
        {
            otherLocks.Add(await AgreementLock.AcquireAsync(_locks, parentId));
        }

        return await RunAsync(agreementId, async (agreement, result) =>
        {
            if (!AgreementStates.CanApply(agreement.Status, action))
            {
                result.Fail($"An agreement that is {agreement.Status} can't be moved by {action}.");

                return;
            }

            var started = !AgreementStates.IsCanceledWithItsParent(agreement, _clock.UtcNow);
            var from = Move(agreement, action);

            if (!await ValidateAsync(agreement, result, cancellationToken))
            {
                return;
            }

            // Read before anything is saved. A renewal that already started is an agreement in force: it stays.
            var renewals = action == AgreementAction.Cancel ? await LockUnstartedRenewalsAsync(agreement, otherLocks, cancellationToken) : [];
            var parent = action == AgreementAction.Cancel && !started ? await FindRenewedByAsync(agreement, parentId, cancellationToken) : null;

            // It no longer renews on its own either, which would only make the canceled renewal again.
            var turnedOff = parent?.RenewalPolicy is { AutoRenew: true };

            if (turnedOff)
            {
                var before = JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(parent, _json), _json);
                parent.RenewalPolicy.AutoRenew = false;

                if (!await _changes.CanKeepAsync(before, parent, cancellationToken))
                {
                    await _store.ForgetAsync(parentId, cancellationToken);
                    result.CanRetry = true;
                    result.Fail($"The usage of the agreement {parent.Number} can't be read now, so its automatic renewal can't be turned off. Nothing was canceled: try again later.");

                    return;
                }
            }

            await SaveMoveAsync(agreement, from, cancellationToken);

            foreach (var renewal in renewals)
            {
                await SaveMoveAsync(renewal, Move(renewal, action), cancellationToken);
            }

            // A renewal that never started renewed nothing: the agreement before it can be renewed again.
            if (parent is not null)
            {
                parent.RenewedById = null;

                if (turnedOff)
                {
                    result.NoLongerRenews = parent;
                    _changes.StateRenewalCanceled(agreement.Number);
                }

                await _agreements.UpdateAsync(parent, null, cancellationToken);
            }
        }, cancellationToken, otherLocks);
    }

    // The agreement a renewal renews, read again under the lock the caller holds.
    private async Task<Agreement> FindRenewedByAsync(Agreement renewal, string parentId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(parentId) || !string.Equals(parentId, renewal.ParentAgreementId, StringComparison.Ordinal))
        {
            return null;
        }

        await _store.ForgetAsync(parentId, cancellationToken);

        return await _agreements.FindByIdAsync(parentId, cancellationToken) is { } parent && string.Equals(parent.RenewedById, renewal.ItemId, StringComparison.Ordinal)
            ? parent
            : null;
    }

    // Moves an agreement and keeps when it was signed, suspended or canceled. Returns the status it had.
    private AgreementStatus Move(Agreement agreement, AgreementAction action)
    {
        var from = agreement.Status;
        var now = _clock.UtcNow;
        agreement.Status = AgreementStates.TargetOf(action);

        if (action is AgreementAction.Sign or AgreementAction.Activate && from == AgreementStatus.PendingSignature)
        {
            agreement.SignedUtc = now;
        }

        if (agreement.Status == AgreementStatus.Canceled)
        {
            agreement.CanceledUtc = now;
        }

        // The times it was suspended are kept, for a billing feature to leave out.
        agreement.Suspensions ??= [];

        if (from == AgreementStatus.Paused && agreement.Suspensions.LastOrDefault(suspension => suspension.ToUtc is null) is { } open)
        {
            open.ToUtc = now;
        }

        if (agreement.Status == AgreementStatus.Paused)
        {
            agreement.Suspensions.Add(new AgreementSuspension { FromUtc = now });
        }

        return from;
    }

    private async Task SaveMoveAsync(Agreement agreement, AgreementStatus from, CancellationToken cancellationToken)
    {
        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.StatusChanged, AgreementId = agreement.ItemId, From = from, To = agreement.Status }, cancellationToken);
    }

    // The renewals of an agreement, one after another, that haven't started. Each is locked, then read again.
    private async Task<List<Agreement>> LockUnstartedRenewalsAsync(Agreement agreement, List<ILocker> held, CancellationToken cancellationToken)
    {
        var renewals = new List<Agreement>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { agreement.ItemId, agreement.ParentAgreementId ?? string.Empty };

        for (var id = agreement.RenewedById; !string.IsNullOrEmpty(id) && seen.Add(id); id = renewals[^1].RenewedById)
        {
            held.Add(await AgreementLock.AcquireAsync(_locks, id));
            await _store.ForgetAsync(id, cancellationToken);

            if (await _agreements.FindByIdAsync(id, cancellationToken) is not { } renewal || !AgreementStates.IsCanceledWithItsParent(renewal, _clock.UtcNow))
            {
                break;
            }

            renewals.Add(renewal);
        }

        return renewals;
    }

    /// <inheritdoc/>
    public Task<AgreementCommandResult> RenewAsync(string agreementId, decimal? upliftPercent = null, CancellationToken cancellationToken = default)
        => RunAsync(agreementId, async (agreement, result) =>
        {
            if (!CanRenew(agreement, upliftPercent, result))
            {
                return;
            }

            var renewal = await NewRenewalAsync(agreement, agreement.EndDate.Value, UpliftOf(agreement, upliftPercent), cancellationToken);
            await RenewAsync(agreement, renewal, result, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> PrepareRenewalAsync(string agreementId, decimal? upliftPercent = null, CancellationToken cancellationToken = default)
    {
        var result = new AgreementCommandResult();

        if (string.IsNullOrEmpty(agreementId) || await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return result.Fail("The agreement doesn't exist.");
        }

        result.Agreement = agreement;

        if (CanRenew(agreement, upliftPercent, result))
        {
            result.Created = await NewRenewalAsync(agreement, agreement.EndDate.Value, UpliftOf(agreement, upliftPercent), cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<AgreementCommandResult> RenewWithAsync(string agreementId, Agreement renewal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(renewal);
        ArgumentException.ThrowIfNullOrEmpty(renewal.ItemId);

        return RunAsync(agreementId, async (agreement, result) =>
        {
            // Asked again, as after a crash: the renewal is there, or was. One that staff canceled or suspended meanwhile stays
            // that way, although canceling it lets the agreement be renewed again.
            var made = await _agreements.FindByIdAsync(renewal.ItemId, cancellationToken);

            if (made is not null || string.Equals(agreement.RenewedById, renewal.ItemId, StringComparison.Ordinal))
            {
                result.Created = made;

                return;
            }

            if (!CanRenew(agreement, null, result))
            {
                return;
            }

            if (!string.Equals(agreement.AccountId, renewal.AccountId, StringComparison.Ordinal))
            {
                result.Fail("A renewal is for the account of the agreement it renews.");

                return;
            }

            renewal.ParentAgreementId = agreement.ItemId;
            renewal.VersionNumber = agreement.VersionNumber + 1;
            renewal.Status = AgreementStatus.Active;
            await RenewAsync(agreement, renewal, result, cancellationToken);
        }, cancellationToken);
    }

    // Whether an agreement can be renewed now. What is in the way is on the result.
    private static bool CanRenew(Agreement agreement, decimal? upliftPercent, AgreementCommandResult result)
    {
        if (!AgreementStates.Moves.CanMove(agreement.Status, AgreementStatus.Renewed))
        {
            result.Fail($"An agreement that is {agreement.Status} can't be renewed.");
        }
        else if (agreement.EndDate is null)
        {
            result.Fail("An agreement without an end date runs on; it can't be renewed.");
        }
        else if (!string.IsNullOrEmpty(agreement.RenewedById))
        {
            result.Fail("The agreement was renewed already.");
        }
        else if (upliftPercent is { } asked && Math.Abs(asked) > AgreementsConstants.MaxUpliftPercent)
        {
            result.Fail($"The uplift is between -{AgreementsConstants.MaxUpliftPercent}% and {AgreementsConstants.MaxUpliftPercent}%.");
        }

        return result.Succeeded;
    }

    private static decimal UpliftOf(Agreement agreement, decimal? upliftPercent)
        => upliftPercent ?? agreement.RenewalPolicy?.UpliftPercent ?? 0;

    // Saves the renewal and links the agreement to it, under the agreement's lock.
    private async Task RenewAsync(Agreement agreement, Agreement renewal, AgreementCommandResult result, CancellationToken cancellationToken)
    {
        if (!await ValidateAsync(renewal, result, cancellationToken))
        {
            return;
        }

        await _agreements.CreateAsync(renewal, cancellationToken);

        // Renewed before its end, the agreement stays in force until then: the lifecycle marks it Renewed the day after
        // its end, when the renewal starts, so the account is never without an agreement in between.
        var from = agreement.Status;

        if (from != AgreementStatus.Active || AgreementPeriods.DayOf(agreement, _clock.UtcNow) > agreement.EndDate)
        {
            agreement.Status = AgreementStatus.Renewed;
            await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.StatusChanged, AgreementId = agreement.ItemId, From = from, To = agreement.Status }, cancellationToken);
        }

        agreement.RenewedById = renewal.ItemId;
        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.Renewed, AgreementId = agreement.ItemId, RelatedId = renewal.ItemId }, cancellationToken);

        result.Created = renewal;
    }

    /// <inheritdoc/>
    public async Task<int> RenewDueAsync(CancellationToken cancellationToken = default)
    {
        var expired = nameof(AgreementStatus.Expired);
        var active = nameof(AgreementStatus.Active);
        var ids = (await _session.QueryIndex<AgreementIndex>(index => index.Status == expired || index.Status == active, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();
        var renewed = 0;

        foreach (var id in ids)
        {
            if (await _agreements.FindByIdAsync(id, cancellationToken) is not { RenewalPolicy.AutoRenew: true, EndDate: { } end } agreement
                || !string.IsNullOrEmpty(agreement.RenewedById)
                || AgreementPeriods.DayOf(agreement, _clock.UtcNow) <= end)
            {
                continue;
            }

            // What was agreed before is carried out, by whoever may run this. One that expired wasn't to be renewed then: that
            // takes someone who may.
            using var asSite = agreement.Status == AgreementStatus.Active ? _changes.ActAsSite() : null;

            if ((await RenewAsync(id, cancellationToken: cancellationToken)).Succeeded)
            {
                renewed++;
            }
        }

        return renewed;
    }

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> AmendAsync(string agreementId, Action<Agreement> change, string reason, DateOnly? effectiveDate = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        return await RunAsync(agreementId, async (agreement, result) =>
        {
            if (agreement.Status is not (AgreementStatus.Active or AgreementStatus.Paused or AgreementStatus.Expired))
            {
                result.Fail($"An agreement that is {agreement.Status} can't be amended.");

                return;
            }

            change(agreement);

            // The save writes the amendment, as it does for a change made in any other way.
            _changes.State(reason?.Trim(), effectiveDate);

            if (!await ValidateAsync(agreement, result, cancellationToken))
            {
                _changes.Unstate();

                return;
            }

            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AgreementAmendment>> ListAsync(string agreementId, CancellationToken cancellationToken = default)
        => [.. (await _session.Query<AgreementAmendment, AgreementAmendmentIndex>(index => index.AgreementId == agreementId, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .OrderByDescending(amendment => amendment.Sequence)];

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> DescribeAsync(AgreementAmendment amendment, bool includeMoney, CancellationToken cancellationToken = default)
        => _changes.DescribeAsync(amendment, includeMoney, cancellationToken);

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> TopUpAsync(string agreementId, string entitlementId, string requestId, decimal? amount = null, int? validMonths = null, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(requestId)
            ? new AgreementCommandResult().Fail("A top-up needs an id of its request, so that it is bought once.")
            : await RunAsync(agreementId, (agreement, result) => TopUpAsync(agreement, result, entitlementId, requestId.Trim(), amount, validMonths, null, cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public async Task<int> TopUpDueAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Status != AgreementStatus.Active || agreement.Entitlements?.Any(entitlement => entitlement.TopUp is not null) != true)
        {
            return 0;
        }

        // Found without the lock, then bought one at a time: each purchase reads the agreement again and checks its key.
        var due = new List<(string EntitlementId, string Key)>();

        foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, cancellationToken: cancellationToken))
        {
            if (balance.Entitlement.TopUp is not { } topUp || balance.Current is not { } period || period.Allowance is not { } allowance || allowance + period.CarriedIn <= 0)
            {
                continue;
            }

            var share = (period.FromCarried + period.FromAllowance + period.Overage) / (allowance + period.CarriedIn) * 100;

            // The purchase's id is made of it, and is what a charger charges once: entitlements of different agreements can
            // have the same id, as a renewal's have.
            var key = $"{agreement.ItemId}:{balance.Entitlement.Id}:{topUp.ThresholdPercent}:{period.Start:yyyy-MM-dd}";

            if (share >= topUp.ThresholdPercent && !WasTried(agreement, balance.Entitlement, key))
            {
                due.Add((balance.Entitlement.Id, key));
            }
        }

        var bought = 0;

        foreach (var (entitlementId, key) in due)
        {
            var result = await RunAsync(agreement.ItemId, (current, result) => TopUpAsync(current, result, entitlementId, AgreementLineIds.Of(key), null, null, key, cancellationToken), cancellationToken);
            bought += result.Succeeded ? 1 : 0;
        }

        return bought;
    }

    private async Task TopUpAsync(Agreement agreement, AgreementCommandResult result, string entitlementId, string purchaseId, decimal? amount, int? validMonths, string key, CancellationToken cancellationToken)
    {
        // A request made again, as when its answer was lost, finds what it bought and buys nothing more.
        if (key is null && agreement.Entitlements?.Find(candidate => candidate.Purchases?.Exists(purchase => string.Equals(purchase.Id, purchaseId, StringComparison.Ordinal)) == true) is { } bought)
        {
            if (!string.Equals(bought.Id, entitlementId, StringComparison.Ordinal))
            {
                result.Fail("This request already topped up another entitlement.");
            }

            return;
        }

        if (agreement.Status != AgreementStatus.Active)
        {
            result.Fail("Only an active agreement can be topped up.");

            return;
        }

        if (agreement.Entitlements?.FirstOrDefault(entitlement => string.Equals(entitlement.Id, entitlementId, StringComparison.Ordinal)) is not { } entitlement
            || entitlement.Kind == EntitlementKind.Unlimited)
        {
            result.Fail("The entitlement doesn't exist or can't be topped up.");

            return;
        }

        if (key is not null && WasTried(agreement, entitlement, key))
        {
            result.Fail("The top-up of this period was bought or tried already.");

            return;
        }

        var buy = amount ?? entitlement.TopUp?.Amount ?? 0;
        var months = validMonths ?? entitlement.TopUp?.ValidMonths ?? 1;

        if (buy <= 0 || months < 1)
        {
            result.Fail("A top-up needs an amount and at least one month.");

            return;
        }

        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);
        var purchase = new EntitlementPurchase
        {
            // The same id each time it is tried, so what it is charged as is found again.
            Id = purchaseId,
            Amount = buy,
            From = today,
            To = today.AddMonths(months).AddDays(-1),
            TopUpKey = key,
            Note = key is null ? "Top-up" : "Automatic top-up",
            CreatedUtc = _clock.UtcNow,
        };

        // Charged before it is granted: a top-up that couldn't be charged gives nothing.
        if (await ChargeAsync(agreement, entitlement, purchase, entitlement.TopUp?.Price ?? 0, cancellationToken) is { } failure)
        {
            // An automatic top-up that failed is not tried again in the same period: finance follows the failure.
            if (key is not null)
            {
                var attempts = agreement.TryGet<AgreementTopUpState>(out var found) ? found : new AgreementTopUpState();
                attempts.FailedKeys ??= [];
                attempts.FailedKeys.Add(key);
                agreement.Put(attempts);
                await _agreements.UpdateAsync(agreement, null, cancellationToken);
            }

            await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.TopUpFailed, AgreementId = agreement.ItemId, Entitlement = entitlement, Purchase = purchase, Reason = failure }, cancellationToken);
            result.Fail("The top-up couldn't be charged, so it wasn't added: " + failure);

            // The failure is kept though the top-up isn't.
            await _session.SaveChangesAsync(cancellationToken);

            return;
        }

        entitlement.Purchases ??= [];
        entitlement.Purchases.Add(purchase);
        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.ToppedUp, AgreementId = agreement.ItemId, Entitlement = entitlement, Purchase = purchase }, cancellationToken);
    }

    private static bool WasTried(Agreement agreement, AgreementEntitlement entitlement, string key)
        => (entitlement.Purchases ?? []).Any(purchase => string.Equals(purchase.TopUpKey, key, StringComparison.Ordinal))
            || agreement.TryGet<AgreementTopUpState>(out var attempts) && attempts.FailedKeys?.Contains(key, StringComparer.Ordinal) == true;

    // Charges a top-up with every charger. Returns why it failed, or null.
    private async Task<string> ChargeAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, decimal price, CancellationToken cancellationToken)
    {
        var charged = false;

        foreach (var charger in _chargers)
        {
            try
            {
                if (await charger.ChargeAsync(agreement, entitlement, purchase, price, cancellationToken) is { } failure)
                {
                    return failure;
                }

                charged = true;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The top-up of the agreement {AgreementId} couldn't be charged.", agreement.ItemId);

                return exception.Message;
            }
        }

        // Never given for free: what has a price waits for a feature that bills it.
        return charged || price <= 0 ? null : "No billing feature is on to charge its price.";
    }

    // The renewal: a new version of the agreement starting the day after its end, as long as it was, with what still runs.
    private async Task<Agreement> NewRenewalAsync(Agreement agreement, DateOnly end, decimal uplift, CancellationToken cancellationToken)
    {
        var renewal = await _agreements.NewAsync(cancellationToken: cancellationToken);
        var copy = JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(agreement, _json), _json);

        renewal.Name = agreement.Name;
        renewal.AccountId = agreement.AccountId;
        renewal.TimeZoneId = agreement.TimeZoneId;
        renewal.Kind = agreement.Kind;
        renewal.TypeId = agreement.TypeId;
        renewal.Currency = agreement.Currency;
        renewal.Hours = copy.Hours;
        renewal.HoursWarnings = new AgreementHoursWarnings();
        renewal.ExpiringNoticeDays = agreement.ExpiringNoticeDays;
        renewal.Notes = agreement.Notes;
        renewal.CoverageRules = copy.CoverageRules ?? [];
        renewal.IsAccountDefault = agreement.IsAccountDefault;
        renewal.RenewalPolicy = copy.RenewalPolicy;
        renewal.Entitlements = [.. (copy.Entitlements ?? []).Select(entitlement =>
        {
            entitlement.From = null;
            entitlement.Purchases = [];

            return entitlement;
        })];

        // A line whose last day came isn't renewed; one agreed to start or end later keeps those days.
        renewal.Additions = [.. (copy.Additions ?? []).Where(addition => addition.End is null || addition.End > end).Select(addition =>
        {
            addition.UnitPrice = CurrencyScale.Round(addition.UnitPrice * (1 + (uplift / 100m)), agreement.Currency);
            addition.Start = addition.Start > end ? addition.Start : null;

            return addition;
        })];
        renewal.Properties = copy.Properties;
        renewal.Properties?.Remove(nameof(AgreementTopUpState));
        renewal.StartDate = end.AddDays(1);

        // Suspended over its end, it is renewed late: the days it was off after its end were days off all the same.
        renewal.Suspensions = [.. (copy.Suspensions ?? []).Where(suspension => suspension.ToUtc is { } to && AgreementPeriods.DayOf(agreement, to) > renewal.StartDate)];

        // Whole months renew to as many months, whatever their days: a year to a year, through a leap one too.
        renewal.EndDate = (agreement.RenewalPolicy?.TermMonths ?? AgreementPeriods.WholeMonths(agreement.StartDate, end)) is { } months
            ? renewal.StartDate.AddMonths(months).AddDays(-1)
            : renewal.StartDate.AddDays(end.DayNumber - agreement.StartDate.DayNumber);
        renewal.VersionNumber = agreement.VersionNumber + 1;
        renewal.ParentAgreementId = agreement.ItemId;
        renewal.Status = AgreementStatus.Active;

        return renewal;
    }

    /// <inheritdoc/>
    public Task<AgreementCommandResult> MarkAsync(string agreementId, string milestoneId, MilestoneStatus status, string billableItemId = null, CancellationToken cancellationToken = default)
        => RunAsync(agreementId, async (agreement, result) =>
        {
            if (agreement.Milestones?.Find(milestone => string.Equals(milestone.Id, milestoneId, StringComparison.Ordinal)) is not { } milestone)
            {
                result.Fail("The agreement has no such milestone.");

                return;
            }

            if (milestone.Status >= status)
            {
                return;
            }

            milestone.Status = status;
            milestone.BillableItemId = billableItemId ?? milestone.BillableItemId;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);

            if (status == MilestoneStatus.Billable)
            {
                await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.MilestoneBillable, AgreementId = agreement.ItemId, RelatedId = milestone.Id }, cancellationToken);
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<AgreementCommandResult> ReleaseAsync(string agreementId, string milestoneId, string billableItemId, CancellationToken cancellationToken = default)
        => RunAsync(agreementId, async (agreement, result) =>
        {
            if (agreement.Milestones?.Find(milestone => string.Equals(milestone.Id, milestoneId, StringComparison.Ordinal)) is not { } milestone)
            {
                result.Fail("The agreement has no such milestone.");

                return;
            }

            if (milestone.Status != MilestoneStatus.Billed || !string.Equals(milestone.BillableItemId, billableItemId, StringComparison.Ordinal))
            {
                return;
            }

            milestone.Status = MilestoneStatus.Billable;
            milestone.BillableItemId = null;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<AgreementCommandResult> ReopenAsync(string agreementId, string milestoneId, CancellationToken cancellationToken = default)
        => RunAsync(agreementId, async (agreement, result) =>
        {
            if (agreement.Milestones?.Find(milestone => string.Equals(milestone.Id, milestoneId, StringComparison.Ordinal)) is not { } milestone)
            {
                result.Fail("The agreement has no such milestone.");

                return;
            }

            if (milestone.Status != MilestoneStatus.Billable)
            {
                return;
            }

            milestone.Status = MilestoneStatus.Pending;
            milestone.BillableItemId = null;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }, cancellationToken);

    private async Task<bool> ValidateAsync(Agreement agreement, AgreementCommandResult result, CancellationToken cancellationToken)
    {
        var validation = await _agreements.ValidateAsync(agreement, cancellationToken);

        foreach (var error in validation.Errors)
        {
            result.Fail(error.ErrorMessage);
        }

        return validation.Succeeded;
    }

    // The other locks are the ones the command takes. They are freed with the agreement's, before the observers are told.
    private async Task<AgreementCommandResult> RunAsync(string agreementId, Func<Agreement, AgreementCommandResult, Task> command, CancellationToken cancellationToken, List<ILocker> otherLocks = null)
    {
        var result = new AgreementCommandResult();

        try
        {
            await using var held = await AgreementLock.AcquireAsync(_locks, agreementId);

            try
            {
                // Read once the lock is held: this session may have read the agreement before another command changed it.
                await _store.ForgetAsync(agreementId, cancellationToken);

                if (string.IsNullOrEmpty(agreementId) || await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
                {
                    return result.Fail("The agreement doesn't exist.");
                }

                await command(agreement, result);

                if (result.Succeeded)
                {
                    await _session.SaveChangesAsync(cancellationToken);
                    result.Agreement = agreement;
                }
                else
                {
                    // What the command changed before it failed is on this instance only: whoever asks next reads the
                    // stored one.
                    await _store.ForgetAsync(agreementId, cancellationToken);
                    result.Agreement = await _agreements.FindByIdAsync(agreementId, cancellationToken);
                }
            }
            catch (ConcurrencyException)
            {
                await _session.CancelAsync();
                _notices.Drop();

                result.CanRetry = true;
                result.NoLongerRenews = null;

                return result.Fail(ChangedMeanwhile);
            }
        }
        finally
        {
            foreach (var locker in otherLocks ?? [])
            {
                await locker.DisposeAsync();
            }
        }

        await _notices.TellPendingAsync(cancellationToken);

        return result;
    }
}

/// <summary>
/// The lock of one agreement, which every change made on its own or by a command holds.
/// </summary>
internal static class AgreementLock
{
    /// <summary>
    /// Acquires the lock.
    /// </summary>
    /// <param name="locks">The locks.</param>
    /// <param name="agreementId">The agreement.</param>
    /// <returns>The lock, held until it is disposed.</returns>
    public static Task<ILocker> AcquireAsync(IDistributedLock locks, string agreementId)
        => locks.AcquireLockAsync("Agreements.Agreement." + agreementId, TimeSpan.FromMinutes(5));
}
