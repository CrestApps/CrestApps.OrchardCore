using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The payment methods each party kept for charges made without anyone present, whatever provider holds them. A party is
/// of any kind (<see cref="PartyRef"/>): a user who kept a card at checkout, or an account whose billing admins added a
/// payment method for it. A checkout that keeps the method (<see cref="CheckoutSession.SavePaymentMethod"/>), such as an
/// installment plan's first payment or a booking deposit, adds it here when it completes, so a module can later find the
/// party's payment methods and charge one, for example to renew a subscription or to pay an invoice billed to an account.
/// </summary>
/// <remarks>
/// Every lookup that takes an owner only returns that owner's payment methods, so an identifier sent from a browser can
/// never reach someone else's payment method. The store keeps only the provider's references and what describes the
/// method to a person; the card or the bank account itself stays with the provider.
/// </remarks>
public interface ISavedPaymentMethodStore
{
    /// <summary>
    /// Lists the owner's kept payment methods, the default first and then the newest first. Those kept in their provider's
    /// other mode come last.
    /// </summary>
    /// <param name="owner">The party the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<CustomerPaymentMethod>> ListAsync(PartyRef owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a kept payment method by its identifier, whoever it belongs to, or <see langword="null"/> when there is
    /// none. Server code that charges it must check <see cref="CustomerPaymentMethod.Owner"/> itself.
    /// </summary>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<CustomerPaymentMethod> FindByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one of the owner's kept payment methods, or <see langword="null"/> when the owner has none with that
    /// identifier.
    /// </summary>
    /// <param name="owner">The party the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<CustomerPaymentMethod> FindAsync(PartyRef owner, string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the owner's default payment method: the one marked default for the provider's current mode, or else the newest
    /// one that has not expired. One whose mode was never recorded comes after one known to be of the current mode.
    /// One kept in the provider's other mode (a test card on a live site) is never the default. One that is suspended
    /// (<see cref="SavedPaymentMethod.IsSuspended"/>) is returned like any other: a charge waits for it. Returns
    /// <see langword="null"/> when the owner kept none that can still be charged.
    /// </summary>
    /// <param name="owner">The party the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<CustomerPaymentMethod> GetDefaultAsync(PartyRef owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a page of the payment methods kept with a provider, whoever they belong to, the oldest first. A provider uses it
    /// to bring them in line with its own records.
    /// </summary>
    /// <param name="providerKey">The key of the provider.</param>
    /// <param name="page">The page, starting with 1.</param>
    /// <param name="pageSize">How many a page has.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<CustomerPaymentMethod>> ListByProviderAsync(string providerKey, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps a payment method for the owner. A payment method the owner already kept with the same provider and
    /// reference is updated rather than added twice. The owner's first payment method becomes their default, and so does
    /// the first one of each of the provider's modes; the default of the other mode stays the default there. A default kept
    /// before modes were recorded gives way to the first one known to be of the current mode, unless the owner picked it.
    /// </summary>
    /// <param name="owner">The party the payment method belongs to.</param>
    /// <param name="paymentMethod">The payment method as the provider reported it.</param>
    /// <param name="sourceSessionId">The checkout session that kept it, or <see langword="null"/>.</param>
    /// <param name="addedById">The user who added it, or <see langword="null"/> when nobody signed in did. The payment method is the owner's whatever becomes of this user. Whoever added it first stays recorded when it is kept again.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The kept payment method.</returns>
    Task<CustomerPaymentMethod> SaveAsync(PartyRef owner, SavedPaymentMethod paymentMethod, string sourceSessionId = null, string addedById = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes one of the owner's payment methods their default in the provider's current mode; the default of its other mode
    /// stays. Returns <see langword="false"/> when the owner has none with that identifier, or when it can't be charged now:
    /// it was kept in the provider's other mode, or is suspended.
    /// </summary>
    /// <param name="owner">The party the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> SetDefaultAsync(PartyRef owner, string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Waits until nobody else is changing the owner's payment methods, and keeps others from changing them until the changes
    /// of this unit of work are saved. Read what a change depends on after this. The members that change something do it by
    /// themselves.
    /// </summary>
    /// <param name="owner">The party the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task LockAsync(PartyRef owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives one of the owner's payment methods a new identifier. What names the old one, such as a payment authorization, no
    /// longer counts for it. Everything else stays, also whether it is the default. Returns <see langword="false"/> when the
    /// owner has none with that identifier.
    /// </summary>
    /// <param name="owner">The party the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> RenewIdAsync(PartyRef owner, string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a payment method was charged successfully without the owner present.
    /// </summary>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="chargedUtc">When it was charged.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task MarkChargedAsync(string id, DateTime chargedUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets one of the owner's payment methods, so it is no longer offered or charged from this store. When it was
    /// the default, the newest remaining one that can be charged in the same mode becomes the default. The provider is not asked to delete the method, and a
    /// record that keeps its own copy, such as an installment plan, keeps charging it. Returns
    /// <see langword="false"/> when the owner has none with that identifier.
    /// </summary>
    /// <param name="owner">The party the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> RemoveAsync(PartyRef owner, string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets every payment method the owner kept, such as when their personal data is erased. Returns how many were
    /// removed.
    /// </summary>
    /// <param name="owner">The party the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<int> RemoveAllAsync(PartyRef owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a user's kept payment methods. Use <see cref="ListAsync(PartyRef, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<IReadOnlyList<CustomerPaymentMethod>> ListAsync(string ownerId, CancellationToken cancellationToken = default)
        => ListAsync(ForUser(ownerId), cancellationToken);

    /// <summary>
    /// Gets one of a user's kept payment methods. Use <see cref="FindAsync(PartyRef, string, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<CustomerPaymentMethod> FindAsync(string ownerId, string id, CancellationToken cancellationToken = default)
        => FindAsync(ForUser(ownerId), id, cancellationToken);

    /// <summary>
    /// Gets a user's default payment method. Use <see cref="GetDefaultAsync(PartyRef, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<CustomerPaymentMethod> GetDefaultAsync(string ownerId, CancellationToken cancellationToken = default)
        => GetDefaultAsync(ForUser(ownerId), cancellationToken);

    /// <summary>
    /// Keeps a payment method for a user. Use <see cref="SaveAsync(PartyRef, SavedPaymentMethod, string, string, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment method belongs to.</param>
    /// <param name="paymentMethod">The payment method as the provider reported it.</param>
    /// <param name="sourceSessionId">The checkout session that kept it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<CustomerPaymentMethod> SaveAsync(string ownerId, SavedPaymentMethod paymentMethod, string sourceSessionId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerId);

        return SaveAsync(ForUser(ownerId), paymentMethod, sourceSessionId, ownerId, cancellationToken);
    }

    /// <summary>
    /// Makes one of a user's payment methods their default. Use <see cref="SetDefaultAsync(PartyRef, string, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<bool> SetDefaultAsync(string ownerId, string id, CancellationToken cancellationToken = default)
        => SetDefaultAsync(ForUser(ownerId), id, cancellationToken);

    /// <summary>
    /// Forgets one of a user's payment methods. Use <see cref="RemoveAsync(PartyRef, string, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment method belongs to.</param>
    /// <param name="id">The identifier of the kept payment method.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<bool> RemoveAsync(string ownerId, string id, CancellationToken cancellationToken = default)
        => RemoveAsync(ForUser(ownerId), id, cancellationToken);

    /// <summary>
    /// Forgets every payment method a user kept. Use <see cref="RemoveAllAsync(PartyRef, CancellationToken)"/>.
    /// </summary>
    /// <param name="ownerId">The identifier of the user the payment methods belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    [Obsolete("Saved payment methods belong to a party. Pass a PartyRef; a user is PartyRef(PartyKinds.User, userId).")]
    Task<int> RemoveAllAsync(string ownerId, CancellationToken cancellationToken = default)
        => RemoveAllAsync(ForUser(ownerId), cancellationToken);

    private static PartyRef ForUser(string userId)
        => string.IsNullOrEmpty(userId) ? default : new PartyRef(PartyKinds.User, userId);
}
