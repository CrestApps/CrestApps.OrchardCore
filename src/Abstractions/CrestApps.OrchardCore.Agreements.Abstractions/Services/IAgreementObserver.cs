using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Hears about agreements: when one is about to end, and when one passes a share of its hours.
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
    /// Called after an agreement moves to another state.
    /// </summary>
    /// <param name="agreement">The agreement, in its new state.</param>
    /// <param name="from">The state it left.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, CancellationToken cancellationToken = default)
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
