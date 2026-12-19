using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.StateMachines;
using Microsoft.AspNetCore.Http;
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
/// Moves agreements through their states, renews, amends and tops them up, each under a lock of the agreement and told to
/// the observers after the save (recipe R11).
/// </summary>
public sealed class AgreementCommandService : IAgreementLifecycleService, IAgreementRenewalService, IAgreementAmendmentService, IAgreementTopUpService
{
    private static readonly JsonSerializerOptions _json = new();

    private readonly IAgreementManager _agreements;
    private readonly ICatalogManager<AgreementAmendment> _amendments;
    private readonly ISession _session;
    private readonly IAgreementBalanceService _balances;
    private readonly IEnumerable<IAgreementObserver> _observers;
    private readonly IEnumerable<IAgreementTopUpCharger> _chargers;
    private readonly IDistributedLock _locks;
    private readonly IClock _clock;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementCommandService"/> class.
    /// </summary>
    public AgreementCommandService(
        IAgreementManager agreements,
        ICatalogManager<AgreementAmendment> amendments,
        ISession session,
        IAgreementBalanceService balances,
        IEnumerable<IAgreementObserver> observers,
        IEnumerable<IAgreementTopUpCharger> chargers,
        IDistributedLock locks,
        IClock clock,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AgreementCommandService> logger)
    {
        _agreements = agreements;
        _amendments = amendments;
        _session = session;
        _balances = balances;
        _observers = observers;
        _chargers = chargers;
        _locks = locks;
        _clock = clock;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> ApplyAsync(string agreementId, AgreementAction action, CancellationToken cancellationToken = default)
    {
        var result = new AgreementCommandResult();

        await using var locker = await LockAsync(agreementId);

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return result.Fail("The agreement doesn't exist.");
        }

        result.Agreement = agreement;

        if (!AgreementStates.CanApply(agreement.Status, action))
        {
            return result.Fail($"An agreement that is {agreement.Status} can't be moved by {action}.");
        }

        var from = agreement.Status;
        agreement.Status = AgreementStates.TargetOf(action);

        if (action is AgreementAction.Sign or AgreementAction.Activate && from == AgreementStatus.PendingSignature)
        {
            agreement.SignedUtc = _clock.UtcNow;
        }

        var canceledBefore = agreement.CanceledUtc;

        if (agreement.Status == AgreementStatus.Canceled)
        {
            agreement.CanceledUtc = _clock.UtcNow;
        }

        var validation = await _agreements.ValidateAsync(agreement, cancellationToken);

        if (!validation.Succeeded)
        {
            agreement.Status = from;
            agreement.CanceledUtc = canceledBefore;

            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return result;
        }

        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnStatusChangedAsync(agreement, from, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> RenewAsync(string agreementId, decimal? upliftPercent = null, CancellationToken cancellationToken = default)
    {
        var result = new AgreementCommandResult();

        await using var locker = await LockAsync(agreementId);

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return result.Fail("The agreement doesn't exist.");
        }

        result.Agreement = agreement;

        if (!AgreementStates.Moves.CanMove(agreement.Status, AgreementStatus.Renewed))
        {
            return result.Fail($"An agreement that is {agreement.Status} can't be renewed.");
        }

        if (agreement.EndDate is not { } end)
        {
            return result.Fail("An agreement without an end date runs on; it can't be renewed.");
        }

        if (!string.IsNullOrEmpty(agreement.RenewedById))
        {
            return result.Fail("The agreement was renewed already.");
        }

        var uplift = upliftPercent ?? agreement.RenewalPolicy?.UpliftPercent ?? 0;
        var months = agreement.RenewalPolicy?.TermMonths;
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
            entitlement.Purchases = [];

            return entitlement;
        })];
        renewal.Additions = [.. (copy.Additions ?? []).Select(addition =>
        {
            addition.UnitPrice = CurrencyScale.Round(addition.UnitPrice * (1 + (uplift / 100m)), agreement.Currency);
            addition.Start = null;
            addition.End = null;

            return addition;
        })];
        renewal.Properties = copy.Properties;
        renewal.StartDate = end.AddDays(1);
        renewal.EndDate = months is { } termMonths
            ? renewal.StartDate.AddMonths(termMonths).AddDays(-1)
            : renewal.StartDate.AddDays(end.DayNumber - agreement.StartDate.DayNumber);
        renewal.Version = agreement.Version + 1;
        renewal.ParentAgreementId = agreement.ItemId;
        renewal.Status = AgreementStatus.Active;

        var validation = await _agreements.ValidateAsync(renewal, cancellationToken);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return result;
        }

        await _agreements.CreateAsync(renewal, cancellationToken);

        // Renewed before its end, the agreement stays in force until then: the lifecycle marks it Renewed the day after
        // its end, when the renewal starts, so the account is never without an agreement in between.
        var from = agreement.Status;
        var early = from == AgreementStatus.Active && AgreementPeriods.DayOf(agreement, _clock.UtcNow) <= end;

        if (!early)
        {
            agreement.Status = AgreementStatus.Renewed;
        }

        agreement.RenewedById = renewal.ItemId;
        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        result.Created = renewal;

        foreach (var observer in _observers)
        {
            if (!early)
            {
                await observer.OnStatusChangedAsync(agreement, from, cancellationToken);
            }

            await observer.OnRenewedAsync(agreement, renewal, cancellationToken);
        }

        return result;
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

        var result = new AgreementCommandResult();

        if (string.IsNullOrWhiteSpace(reason))
        {
            return result.Fail("Say why the agreement is amended.");
        }

        await using var locker = await LockAsync(agreementId);

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return result.Fail("The agreement doesn't exist.");
        }

        result.Agreement = agreement;

        if (agreement.Status is AgreementStatus.Canceled or AgreementStatus.Renewed or AgreementStatus.Draft)
        {
            return result.Fail($"An agreement that is {agreement.Status} can't be amended.");
        }

        var before = Terms(agreement);
        change(agreement);
        var after = Terms(agreement);

        var validation = await _agreements.ValidateAsync(agreement, cancellationToken);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return result;
        }

        var amendment = await _amendments.NewAsync(cancellationToken: cancellationToken);
        amendment.AgreementId = agreement.ItemId;
        amendment.AgreementNumber = agreement.Number;
        amendment.Sequence = (await ListAsync(agreement.ItemId, cancellationToken)).Count + 1;
        amendment.EffectiveDate = effectiveDate ?? AgreementPeriods.DayOf(agreement, _clock.UtcNow);
        amendment.Reason = reason.Trim();
        amendment.Changes = Differences(before, after);
        amendment.Before = before.ToJsonString();
        amendment.After = after.ToJsonString();
        amendment.UserId = _httpContextAccessor.HttpContext?.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        amendment.UserName = _httpContextAccessor.HttpContext?.User?.Identity?.Name;
        amendment.CreatedUtc = _clock.UtcNow;

        await _amendments.CreateAsync(amendment, cancellationToken);
        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnAmendedAsync(agreement, amendment, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AgreementAmendment>> ListAsync(string agreementId, CancellationToken cancellationToken = default)
        => [.. (await _session.Query<AgreementAmendment, AgreementAmendmentIndex>(index => index.AgreementId == agreementId, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .OrderByDescending(amendment => amendment.Sequence)];

    /// <inheritdoc/>
    public async Task<AgreementCommandResult> TopUpAsync(string agreementId, string entitlementId, decimal? amount = null, int? validMonths = null, CancellationToken cancellationToken = default)
    {
        await using var locker = await LockAsync(agreementId);

        return await TopUpLockedAsync(agreementId, entitlementId, amount, validMonths, null, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> TopUpDueAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Status != AgreementStatus.Active || agreement.Entitlements?.Any(entitlement => entitlement.TopUp is not null) != true)
        {
            return 0;
        }

        await using var locker = await LockAsync(agreement.ItemId);

        // Re-read inside the lock, from the database: another run may have bought the top-up already.
        _session.Detach(agreement, AgreementsConstants.CollectionName);

        if (await _agreements.FindByIdAsync(agreement.ItemId, cancellationToken) is not { } current)
        {
            return 0;
        }

        var bought = 0;
        var balances = await _balances.GetEntitlementBalancesAsync(current, cancellationToken: cancellationToken);

        foreach (var balance in balances)
        {
            if (balance.Entitlement.TopUp is not { } topUp || balance.Current is not { } period || period.Allowance is not { } allowance || allowance + period.CarriedIn <= 0)
            {
                continue;
            }

            var share = (period.FromCarried + period.FromAllowance + period.Overage) / (allowance + period.CarriedIn) * 100;
            var key = $"{balance.Entitlement.Id}:{topUp.ThresholdPercent}:{period.Start:yyyy-MM-dd}";

            if (share < topUp.ThresholdPercent
                || (balance.Entitlement.Purchases ?? []).Any(purchase => string.Equals(purchase.TopUpKey, key, StringComparison.Ordinal))
                || current.TryGet<AgreementTopUpState>(out var attempts) && attempts.FailedKeys?.Contains(key, StringComparer.Ordinal) == true)
            {
                continue;
            }

            if ((await TopUpLockedAsync(current.ItemId, balance.Entitlement.Id, null, null, key, cancellationToken)).Succeeded)
            {
                bought++;
            }
        }

        return bought;
    }

    private async Task<AgreementCommandResult> TopUpLockedAsync(string agreementId, string entitlementId, decimal? amount, int? validMonths, string key, CancellationToken cancellationToken)
    {
        var result = new AgreementCommandResult();

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return result.Fail("The agreement doesn't exist.");
        }

        result.Agreement = agreement;

        if (agreement.Status != AgreementStatus.Active)
        {
            return result.Fail("Only an active agreement can be topped up.");
        }

        if (agreement.Entitlements?.FirstOrDefault(entitlement => string.Equals(entitlement.Id, entitlementId, StringComparison.Ordinal)) is not { } entitlement
            || entitlement.Kind == EntitlementKind.Unlimited)
        {
            return result.Fail("The entitlement doesn't exist or can't be topped up.");
        }

        var buy = amount ?? entitlement.TopUp?.Amount ?? 0;
        var months = validMonths ?? entitlement.TopUp?.ValidMonths ?? 1;

        if (buy <= 0 || months < 1)
        {
            return result.Fail("A top-up needs an amount and at least one month.");
        }

        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);
        var purchase = new EntitlementPurchase
        {
            Id = Guid.NewGuid().ToString("n")[..12],
            Amount = buy,
            From = today,
            To = today.AddMonths(months).AddDays(-1),
            TopUpKey = key,
            Note = key is null ? "Top-up" : "Automatic top-up",
            CreatedUtc = _clock.UtcNow,
        };

        var price = entitlement.TopUp?.Price ?? 0;

        // Charged before it is granted: a top-up that couldn't be charged gives nothing.
        foreach (var charger in _chargers)
        {
            string failure;

            try
            {
                failure = await charger.ChargeAsync(agreement, entitlement, purchase, price, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The top-up of the agreement {AgreementId} couldn't be charged.", agreement.ItemId);
                failure = exception.Message;
            }

            if (failure is null)
            {
                continue;
            }

            // An automatic top-up that failed is not tried again in the same period: finance follows the failure.
            if (key is not null)
            {
                var attempts = agreement.TryGet<AgreementTopUpState>(out var found) ? found : new AgreementTopUpState();
                attempts.FailedKeys ??= [];
                attempts.FailedKeys.Add(key);
                agreement.Put(attempts);
                await _agreements.UpdateAsync(agreement, null, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);
            }

            foreach (var observer in _observers)
            {
                await observer.OnTopUpFailedAsync(agreement, entitlement, purchase, failure, cancellationToken);
            }

            return result.Fail("The top-up couldn't be charged, so it wasn't added: " + failure);
        }

        entitlement.Purchases ??= [];
        entitlement.Purchases.Add(purchase);
        await _agreements.UpdateAsync(agreement, null, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnToppedUpAsync(agreement, entitlement, purchase, cancellationToken);
        }

        return result;
    }

    private Task<ILocker> LockAsync(string agreementId)
        => _locks.AcquireLockAsync("Agreements.Agreement." + agreementId, TimeSpan.FromMinutes(1));

    // The terms an amendment records: everything but the bookkeeping that changes on its own.
    private static System.Text.Json.Nodes.JsonObject Terms(Agreement agreement)
    {
        var node = JsonSerializer.SerializeToNode(agreement, _json).AsObject();

        foreach (var name in (string[])["ModifiedUtc", "HoursWarnings", "ExpiringNotifiedUtc", "Properties"])
        {
            node.Remove(name);
        }

        return node;
    }

    private static List<string> Differences(System.Text.Json.Nodes.JsonObject before, System.Text.Json.Nodes.JsonObject after)
        => [.. after
            .Where(pair => !System.Text.Json.Nodes.JsonNode.DeepEquals(pair.Value, before[pair.Key]))
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}: {before[pair.Key]?.ToJsonString() ?? "none"} → {pair.Value?.ToJsonString() ?? "none"}"))];
}
