using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Changes the plan of an agreement. A change that costs more takes effect at once and charges the difference; one that
/// would leave the subscriber with money owed to them waits for the end of the period they paid for.
/// </summary>
/// <remarks>
/// Who may change an agreement is the caller's to check.
/// </remarks>
public interface ISubscriptionPlanChangeService
{
    /// <summary>
    /// Lists what the plan can be changed to.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The plans, or why there are none.</returns>
    Task<SubscriptionPlanOffers> GetOffersAsync(Subscription subscription, CancellationToken cancellationToken = default);

    /// <summary>
    /// Works out what a change costs and does, without making it.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="planId">The content item of the plan.</param>
    /// <param name="priceId">The price, for a plan that lists several.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The quote.</returns>
    Task<SubscriptionPlanChangeQuote> PreviewAsync(Subscription subscription, string planId, string priceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the change that was quoted.
    /// </summary>
    /// <param name="subscriptionId">The agreement.</param>
    /// <param name="token">The <see cref="SubscriptionPlanChangeQuote.Token"/> of the quote.</param>
    /// <param name="requestedBy">The user who asks for it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it.</returns>
    Task<SubscriptionPlanChangeResult> ChangeAsync(string subscriptionId, string token, string requestedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes back a change that waits for the end of the paid period.
    /// </summary>
    /// <param name="subscriptionId">The agreement.</param>
    /// <param name="requestedBy">The user who asks for it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it.</returns>
    Task<SubscriptionPlanChangeResult> KeepCurrentPlanAsync(string subscriptionId, string requestedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Goes on with a change that was interrupted or that is due.
    /// </summary>
    /// <param name="subscriptionId">The agreement.</param>
    /// <param name="confirmedByProvider">What the payment provider keeps with the agreement, when it reported the change itself and so needn't be asked again.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it. <see cref="SubscriptionPlanChangeProblem.InProgress"/> asks to try again later.</returns>
    Task<SubscriptionPlanChangeResult> ContinueAsync(string subscriptionId, string confirmedByProvider = null, CancellationToken cancellationToken = default);
}
