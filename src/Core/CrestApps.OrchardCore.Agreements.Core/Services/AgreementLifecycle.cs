using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Keeps agreements current: marks Renewed the ones past their end that were renewed early, renews the ones past their
/// end that renew on their own and expires the others; closes the periods that ended and records what is logged late for
/// an agreement that isn't renewed; tells once when one is within its
/// notice of its end, and once a period when its used hours (and each other entitlement) pass 80% and 100% of what the
/// period gives; and buys the automatic top-ups that are due. Each agreement is worked on in a scope of its own, read
/// again under its lock, so a command that changes it at the same time is never undone.
/// </summary>
internal sealed class AgreementLifecycle
{
    private readonly ISession _session;
    private readonly IAgreementManager _agreements;
    private readonly AgreementStore _store;
    private readonly IAgreementBalanceService _balances;
    private readonly AgreementPeriodCloser _closer;
    private readonly AgreementNotices _notices;
    private readonly IDistributedLock _locks;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public AgreementLifecycle(
        ISession session,
        IAgreementManager agreements,
        AgreementStore store,
        IAgreementBalanceService balances,
        AgreementPeriodCloser closer,
        AgreementNotices notices,
        IDistributedLock locks,
        IServiceProvider services,
        IClock clock,
        ILogger<AgreementLifecycle> logger)
    {
        _session = session;
        _agreements = agreements;
        _store = store;
        _balances = balances;
        _closer = closer;
        _notices = notices;
        _locks = locks;
        _services = services;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Runs every agreement in force, and every one that ended with periods still to close.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many agreements changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var active = nameof(AgreementStatus.Active);
        var paused = nameof(AgreementStatus.Paused);
        string[] ended = [nameof(AgreementStatus.Expired), nameof(AgreementStatus.Canceled), nameof(AgreementStatus.Renewed)];
        var ids = (await _session.QueryIndex<AgreementIndex>(collection: AgreementsConstants.CollectionName)
            .Where(index => index.Status == active || index.Status == paused).ListAsync(cancellationToken))
            .Concat(await _session.QueryIndex<AgreementIndex>(collection: AgreementsConstants.CollectionName)
                .Where(index => index.PeriodsSettled == false && (index.Status == ended[0] || index.Status == ended[1] || index.Status == ended[2])).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var changed = 0;

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await AgreementScopes.RunAsync(_services, async services =>
                {
                    if (await services.GetRequiredService<AgreementLifecycle>().RunAsync(id, cancellationToken))
                    {
                        changed++;
                    }
                });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The agreement {AgreementId} couldn't be brought up to date.", id);
            }
        }

        return changed;
    }

    /// <summary>
    /// Runs one agreement.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it changed.</returns>
    public async Task<bool> RunAsync(string agreementId, CancellationToken cancellationToken = default)
    {
        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return false;
        }

        // Nobody is signed in, and the terms it goes by were agreed by whoever was allowed to.
        using var asSite = _services.GetRequiredService<AgreementChanges>().ActAsSite();

        // An agreement that renews on its own becomes Renewed, with its new version active. The renewal takes the lock
        // itself, and does nothing when someone renewed it first. One that can't be renewed expires, and shows as such;
        // one that couldn't be just now stays active, and the next run tries again.
        var renewals = _services.GetService<IAgreementRenewalService>();
        var renewed = renewals is not null
            && agreement is { Status: AgreementStatus.Active, RenewedById: null or "", RenewalPolicy.AutoRenew: true, EndDate: { } end }
            && end < AgreementPeriods.DayOf(agreement, _clock.UtcNow)
                ? await renewals.RenewAsync(agreementId, cancellationToken: cancellationToken)
                : null;
        var changed = renewed is { Succeeded: true };
        var canRenew = renewals is not null && renewed is null or { Succeeded: false, CanRetry: true };
        var refused = renewed is { Succeeded: false } ? string.Join(" ", renewed.Errors) : null;

        await using (await AgreementLock.AcquireAsync(_locks, agreementId))
        {
            try
            {
                await _store.ForgetAsync(agreementId, cancellationToken);

                if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } current)
                {
                    return changed;
                }

                agreement = current;

                if (await BringUpToDateAsync(agreement, canRenew, refused, cancellationToken))
                {
                    await _agreements.UpdateAsync(agreement, null, cancellationToken);
                    changed = true;
                }

                await _session.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                // Someone saved the agreement in the editor meanwhile. The next run works on what they saved.
                await _session.CancelAsync();
                _notices.Drop();

                return changed;
            }
        }

        await _notices.TellPendingAsync(cancellationToken);

        // Top-ups are bought under the agreement's own lock and saved by the top-up service.
        if (agreement.Status == AgreementStatus.Active && _services.GetService<IAgreementTopUpService>() is { } topUps)
        {
            changed |= await topUps.TopUpDueAsync(agreement, cancellationToken) > 0;
        }

        return changed;
    }

    private async Task<bool> BringUpToDateAsync(Agreement agreement, bool canRenew, string refused, CancellationToken cancellationToken)
    {
        var changed = false;
        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        if (agreement.Status == AgreementStatus.Active && agreement.EndDate < today && !(canRenew && agreement is { RenewedById: null or "", RenewalPolicy.AutoRenew: true }))
        {
            // An agreement renewed before its end stayed in force until then; its renewal takes over now.
            agreement.Status = string.IsNullOrEmpty(agreement.RenewedById) ? AgreementStatus.Expired : AgreementStatus.Renewed;
            await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.StatusChanged, AgreementId = agreement.ItemId, From = AgreementStatus.Active, To = agreement.Status }, cancellationToken);
            changed = true;

            if (agreement.Status == AgreementStatus.Expired && !string.IsNullOrEmpty(refused))
            {
                // It was to go on, and nobody would notice that it doesn't until they miss it.
                _logger.LogWarning("The agreement {AgreementId} couldn't be renewed on its own, so it expired: {Reasons}", agreement.ItemId, refused);
                await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.RenewalFailed, AgreementId = agreement.ItemId, Reason = refused }, cancellationToken);
            }
        }

        changed |= await ClosePeriodsAsync(agreement, cancellationToken);

        if (agreement.Status != AgreementStatus.Active)
        {
            return changed;
        }

        // Nobody has to act on the end of an agreement that is renewed already.
        if (agreement.EndDate is { } last && agreement.ExpiringNotifiedUtc is null && string.IsNullOrEmpty(agreement.RenewedById) && today.AddDays(agreement.ExpiringNoticeDays) >= last)
        {
            agreement.ExpiringNotifiedUtc = _clock.UtcNow;
            await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.Expiring, AgreementId = agreement.ItemId }, cancellationToken);
            changed = true;
        }

        if (today < agreement.StartDate)
        {
            return changed;
        }

        changed |= await WarnHoursAsync(agreement, today, cancellationToken);

        if (agreement.Entitlements is { Count: > 0 })
        {
            changed |= await WarnEntitlementsAsync(agreement, today, cancellationToken);
        }

        return changed;
    }

    private async Task<bool> ClosePeriodsAsync(Agreement agreement, CancellationToken cancellationToken)
    {
        var settled = agreement.PeriodsSettled;

        try
        {
            var closed = await _closer.CloseDueAsync(agreement, cancellationToken);
            await _notices.AddClosedAsync(agreement, closed, cancellationToken);

            var until = agreement.LateWorkUntil;
            var late = settled ? await _closer.AdjustLateAsync(agreement, cancellationToken) : [];

            foreach (var adjustment in late)
            {
                await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.LateUsage, AgreementId = agreement.ItemId, LateAdjustment = adjustment }, cancellationToken);
            }

            return closed.Count > 0 || late.Count > 0 || agreement.PeriodsSettled != settled || agreement.LateWorkUntil != until;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not ConcurrencyException)
        {
            // A period isn't closed on part of its usage: it waits for the next run.
            _logger.LogError(exception, "The periods of the agreement {AgreementId} that ended couldn't be closed.", agreement.ItemId);

            return false;
        }
    }

    private async Task<bool> WarnHoursAsync(Agreement agreement, DateOnly today, CancellationToken cancellationToken)
    {
        if (await _balances.GetBalanceAsync(agreement, today, cancellationToken) is not { CoveredMinutes: > 0 } balance)
        {
            return false;
        }

        var changed = false;
        agreement.HoursWarnings ??= new AgreementHoursWarnings();

        // A new period starts its warnings again.
        if (agreement.HoursWarnings.PeriodStart != balance.PeriodStart)
        {
            agreement.HoursWarnings = new AgreementHoursWarnings { PeriodStart = balance.PeriodStart };
            changed = true;
        }

        foreach (var percent in AgreementsConstants.WarningPercents)
        {
            if (balance.UsedShare * 100 >= percent && !agreement.HoursWarnings.Percents.Contains(percent))
            {
                agreement.HoursWarnings.Percents.Add(percent);
                await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.HoursUsed, AgreementId = agreement.ItemId, Percent = percent, Balance = AgreementBalanceSnapshot.Of(balance) }, cancellationToken);
                changed = true;
            }
        }

        return changed;
    }

    // The 80% and 100% notices of each entitlement other than the hours the earlier warnings already cover (the first
    // Hours one), once per period.
    private async Task<bool> WarnEntitlementsAsync(Agreement agreement, DateOnly today, CancellationToken cancellationToken)
    {
        var changed = false;
        var hours = agreement.Entitlements.FirstOrDefault(entitlement => entitlement.Kind == EntitlementKind.Hours);
        agreement.EntitlementWarnings ??= new Dictionary<string, AgreementHoursWarnings>(StringComparer.Ordinal);

        foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, today, cancellationToken))
        {
            if (ReferenceEquals(balance.Entitlement, hours) || balance.Entitlement.Kind == EntitlementKind.Unlimited || balance.Current is not { Available: > 0 } current || string.IsNullOrEmpty(balance.Entitlement.Id))
            {
                continue;
            }

            if (!agreement.EntitlementWarnings.TryGetValue(balance.Entitlement.Id, out var warnings) || warnings.PeriodStart != current.Start)
            {
                warnings = new AgreementHoursWarnings { PeriodStart = current.Start };
                agreement.EntitlementWarnings[balance.Entitlement.Id] = warnings;
                changed = true;
            }

            foreach (var percent in AgreementsConstants.WarningPercents)
            {
                if (current.UsedShare * 100 >= percent && !warnings.Percents.Contains(percent))
                {
                    warnings.Percents.Add(percent);
                    await _notices.AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.ThresholdReached, AgreementId = agreement.ItemId, Entitlement = balance.Entitlement, Percent = percent }, cancellationToken);
                    changed = true;
                }
            }
        }

        return changed;
    }
}
