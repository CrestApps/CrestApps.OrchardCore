using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Keeps agreements current: marks Renewed the ones past their end that were renewed early, renews the ones past their
/// end that renew on their own and expires the others, tells
/// observers once when one is within its notice of its end, once a period when its used hours (and each other
/// entitlement) pass 80% and 100% of what the period gives, and buys the automatic top-ups that are due.
/// </summary>
public sealed class AgreementLifecycle
{
    private readonly ISession _session;
    private readonly IAgreementManager _agreements;
    private readonly IAgreementBalanceService _balances;
    private readonly IEnumerable<IAgreementObserver> _observers;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementLifecycle"/> class.
    /// </summary>
    public AgreementLifecycle(
        ISession session,
        IAgreementManager agreements,
        IAgreementBalanceService balances,
        IEnumerable<IAgreementObserver> observers,
        IServiceProvider services,
        IClock clock,
        ILogger<AgreementLifecycle> logger)
    {
        _session = session;
        _agreements = agreements;
        _balances = balances;
        _observers = observers;
        _services = services;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Runs every active agreement.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many agreements changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var active = nameof(AgreementStatus.Active);
        var ids = (await _session.QueryIndex<AgreementIndex>(index => index.Status == active, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();
        var changed = 0;

        foreach (var id in ids)
        {
            if (await _agreements.FindByIdAsync(id, cancellationToken) is not { } agreement)
            {
                continue;
            }

            try
            {
                if (await RunAsync(agreement, cancellationToken))
                {
                    changed++;
                }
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
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it changed.</returns>
    public async Task<bool> RunAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Status != AgreementStatus.Active)
        {
            return false;
        }

        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        if (agreement.EndDate is { } end && end < today)
        {
            // An agreement renewed before its end stayed in force until then; its renewal takes over now.
            if (!string.IsNullOrEmpty(agreement.RenewedById))
            {
                agreement.Status = AgreementStatus.Renewed;
                await _agreements.UpdateAsync(agreement, null, cancellationToken);

                foreach (var observer in _observers)
                {
                    await observer.OnStatusChangedAsync(agreement, AgreementStatus.Active, cancellationToken);
                }

                return true;
            }

            // An agreement that renews on its own becomes Renewed, with its new version active.
            if (agreement.RenewalPolicy?.AutoRenew == true
                && _services.GetService<IAgreementRenewalService>() is { } renewals
                && (await renewals.RenewAsync(agreement.ItemId, cancellationToken: cancellationToken)).Succeeded)
            {
                return true;
            }

            agreement.Status = AgreementStatus.Expired;
            await _agreements.UpdateAsync(agreement, null, cancellationToken);

            foreach (var observer in _observers)
            {
                await observer.OnStatusChangedAsync(agreement, AgreementStatus.Active, cancellationToken);
            }

            return true;
        }

        var changed = false;

        if (agreement.EndDate is { } last && agreement.ExpiringNotifiedUtc is null && today.AddDays(agreement.ExpiringNoticeDays) >= last)
        {
            agreement.ExpiringNotifiedUtc = _clock.UtcNow;
            changed = true;

            foreach (var observer in _observers)
            {
                await observer.OnExpiringAsync(agreement, cancellationToken);
            }
        }

        if (today >= agreement.StartDate && await _balances.GetBalanceAsync(agreement, today, cancellationToken) is { CoveredMinutes: > 0 } balance)
        {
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
                    changed = true;

                    foreach (var observer in _observers)
                    {
                        await observer.OnHoursUsedAsync(agreement, percent, balance, cancellationToken);
                    }
                }
            }
        }

        if (today >= agreement.StartDate && agreement.Entitlements is { Count: > 0 })
        {
            changed |= await WarnEntitlementsAsync(agreement, today, cancellationToken);
        }

        if (changed)
        {
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }

        // Top-ups are bought under the agreement's own lock and saved by the top-up service.
        if (_services.GetService<IAgreementTopUpService>() is { } topUps)
        {
            await _session.SaveChangesAsync(cancellationToken);
            changed |= await topUps.TopUpDueAsync(agreement, cancellationToken) > 0;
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
                    changed = true;

                    foreach (var observer in _observers)
                    {
                        await observer.OnThresholdReachedAsync(agreement, balance.Entitlement, percent, cancellationToken);
                    }
                }
            }
        }

        return changed;
    }
}
