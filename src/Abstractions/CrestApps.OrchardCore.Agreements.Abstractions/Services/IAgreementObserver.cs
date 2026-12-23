using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Hears about agreements. Every call comes after the change is saved, in a scope of its own that is saved when the call
/// returns: an observer that fails stops no other and is called again later, with growing delays, until it succeeds or the
/// notice is given up. A call can come twice when the site stops between the observer's save and the notice's, so an
/// observer that must act once keys what it writes, such as by <see cref="AgreementClosedPeriod.Id"/>.
/// </summary>
public interface IAgreementObserver
{
    /// <summary>
    /// Called once, when an agreement is within its notice of its end.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called once a period, when an agreement's used hours pass a share of what the period covers (80% and 100%).
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="percent">The share passed, in percent.</param>
    /// <param name="balance">How the hours stand.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after an agreement is added, by the editor, a recipe, an import or a renewal. One can be added already in
    /// force: read its <see cref="Agreement.Status"/>, for no change of state is told for it.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnCreatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an agreement moves to another state.
    /// </summary>
    /// <param name="agreement">The agreement, as it is now.</param>
    /// <param name="from">The state it left.</param>
    /// <param name="to">The state it moved to, which it may have left again since.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, AgreementStatus to, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an agreement is saved with changes, by the editor, a recipe or a service.
    /// </summary>
    /// <param name="agreement">The agreement, as saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnUpdatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an agreement is renewed.
    /// </summary>
    /// <param name="agreement">The renewed agreement.</param>
    /// <param name="renewal">The new version.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnRenewedAsync(Agreement agreement, Agreement renewal, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when an agreement that renews on its own couldn't be renewed at its end, so it expired, or when the
    /// proposal that renews it couldn't be sent by the site, before its end or after it. Whoever looks after it renews it by
    /// hand, or lets it end.
    /// </summary>
    /// <param name="agreement">The agreement. It may not have ended yet.</param>
    /// <param name="reason">Why it couldn't.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnRenewalFailedAsync(Agreement agreement, string reason, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an agreement is amended.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="amendment">The amendment.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnAmendedAsync(Agreement agreement, AgreementAmendment amendment, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once a period when an entitlement other than the agreement's hours passes 80% or 100% of what it gives.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="entitlement">The entitlement.</param>
    /// <param name="percent">The share passed, in percent.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnThresholdReachedAsync(Agreement agreement, AgreementEntitlement entitlement, int percent, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when a period of an entitlement closes, some days after its end or, for the last one, after the
    /// agreement ended. The period never changes again, so its overage can be billed. Periods that ended before the site
    /// kept the agreement are closed without a call (<see cref="AgreementClosedPeriod.IsHistory"/>).
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="period">The closed period, with its terms and figures.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnPeriodClosedAsync(Agreement agreement, AgreementClosedPeriod period, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called once when usage was logged for a closed period of an agreement that ended, which no renewal goes on to
    /// count. Its overage can be billed; a later entry gets an adjustment and a call of its own.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="adjustment">The late usage, with what was covered and what wasn't.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnLateUsageAsync(Agreement agreement, AgreementLateAdjustment adjustment, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an entitlement is topped up.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="entitlement">The entitlement.</param>
    /// <param name="purchase">The purchase.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnToppedUpAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a top-up couldn't be charged.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="entitlement">The entitlement.</param>
    /// <param name="purchase">The purchase.</param>
    /// <param name="reason">Why it failed.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnTopUpFailedAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, string reason, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a fixed-price milestone becomes billable.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="milestone">The milestone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnMilestoneBillableAsync(Agreement agreement, AgreementMilestone milestone, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
