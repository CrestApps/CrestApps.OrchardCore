using CrestApps.OrchardCore.Checkout.Models;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Finds the checkouts still being paid that one payer began, a signed-in customer or an agent platform's buyer, so the
/// card-testing protection can cancel their payments once it blocks that payer, and tells which checkouts of a list ended.
/// It reads the checkouts' index only, so a checkout handler can depend on it, which it can't on the session store.
/// </summary>
public interface ILiveCheckoutLookup
{
    /// <summary>
    /// Lists the ids of the live checkouts (pending, waiting on the provider or on a payment) whose payment was begun with a
    /// client key, or that belong to a customer, the most recently changed first.
    /// </summary>
    /// <param name="networkKey">The client key (<c>CheckoutClientInfo.NetworkKey</c>), such as an agent buyer's, or
    /// <see langword="null"/>.</param>
    /// <param name="ownerId">The customer's user id, or <see langword="null"/>.</param>
    /// <param name="limit">The most checkouts to list.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<string>> ListLiveSessionIdsAsync(string networkKey, string ownerId, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists which of these checkouts ended without completing: they failed, were canceled or expired. A checkout that
    /// isn't found is left out, as one that may still be paid is.
    /// </summary>
    /// <param name="sessionIds">The checkout session ids.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyCollection<string>> ListEndedSessionIdsAsync(IEnumerable<string> sessionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the payment a hold stands for may still take the money: it is being made, was taken or was begun and
    /// not finished, however long ago, in a checkout that hasn't ended. It changes nothing, where
    /// <see cref="Checkout.Services.ICheckoutPaymentHoldService.IsHeldByAnotherAsync"/> would cancel an old one.
    /// </summary>
    /// <param name="hold">The hold, or <see langword="null"/> when there is none.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> MayStillTakeMoneyAsync(CheckoutPaymentHold hold, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the user id of the customer a checkout belongs to, or <see langword="null"/> for a guest's and for one that is
    /// gone.
    /// </summary>
    /// <param name="sessionId">The checkout session id, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<string> FindOwnerIdAsync(string sessionId, CancellationToken cancellationToken = default);
}
