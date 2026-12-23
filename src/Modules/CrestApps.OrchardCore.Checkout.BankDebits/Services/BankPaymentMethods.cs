using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// The saved payment methods that stand for bank accounts. One appears once its bank account is verified and its owner wants
/// to pay from it. While the account is only checked again it stays, suspended, so what the owner allowed goes on after.
/// </summary>
internal sealed class BankPaymentMethods
{
    private const string Brand = "Bank account";

    private readonly ISavedPaymentMethodStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankPaymentMethods"/> class.
    /// </summary>
    /// <param name="store">Keeps the payment methods of parties.</param>
    public BankPaymentMethods(ISavedPaymentMethodStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Returns whether a bank account can have a payment method: nothing says that it is of no use any more, and it still
    /// belongs to who pays from it.
    /// </summary>
    /// <param name="account">The bank account, or <see langword="null"/> when it no longer exists.</param>
    /// <param name="owner">The party that pays from it.</param>
    public static bool CanStandFor(BankAccount account, PartyRef owner)
        => account is not null && account.Owner == owner && (account.Status == BankAccountStatus.Verified || IsBeingChecked(account));

    /// <summary>
    /// Returns whether a bank account can't be charged only because it still has to be checked.
    /// </summary>
    /// <param name="account">The bank account, or <see langword="null"/>.</param>
    public static bool IsBeingChecked(BankAccount account)
        => account?.Status is BankAccountStatus.Unverified or BankAccountStatus.VerificationSent;

    /// <summary>
    /// Returns whether the account got other numbers since its payment method got its ID, so that what its owner allowed for
    /// that ID no longer counts.
    /// </summary>
    /// <param name="account">The bank account.</param>
    /// <param name="method">Its payment method.</param>
    /// <param name="keepAfterCorrection">Whether an authorization stays valid after a correction by the bank.</param>
    public static bool HasOtherNumbers(BankAccount account, CustomerPaymentMethod method, bool keepAfterCorrection)
    {
        var sinceUtc = method.RenewedUtc ?? method.CreatedUtc;

        return BankAccountNumberHistory.WasReplacedSince(account, sinceUtc)
            || account.Corrections.Any(correction => correction.NumbersChanged && correction.CorrectedUtc > sinceUtc && !(correction.IsFromBank && keepAfterCorrection));
    }

    /// <summary>
    /// Lists the bank accounts a party pays from.
    /// </summary>
    /// <param name="owner">The party.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The payment methods, never <see langword="null"/>.</returns>
    public async Task<IReadOnlyList<CustomerPaymentMethod>> ListAsync(PartyRef owner, CancellationToken cancellationToken = default)
        => [.. (await _store.ListAsync(owner, cancellationToken)).Where(IsBankAccount)];

    /// <summary>
    /// Finds the payment method of a bank account.
    /// </summary>
    /// <param name="owner">The party that pays from it.</param>
    /// <param name="bankAccountId">The ID of the bank account.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The payment method, or <see langword="null"/>.</returns>
    public async Task<CustomerPaymentMethod> FindAsync(PartyRef owner, string bankAccountId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(bankAccountId)
            ? null
            : (await ListAsync(owner, cancellationToken)).FirstOrDefault(method => string.Equals(method.PaymentMethod.PaymentMethodReference, bankAccountId, StringComparison.Ordinal));

    /// <summary>
    /// Keeps a bank account as a payment method, which can be charged only while the account is verified. The caller saves
    /// the session.
    /// </summary>
    /// <param name="account">The bank account.</param>
    /// <param name="owner">The party that pays from it.</param>
    /// <param name="addedById">The ID of the user who chose it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The payment method.</returns>
    public Task<CustomerPaymentMethod> KeepAsync(BankAccount account, PartyRef owner, string addedById, CancellationToken cancellationToken = default)
        => _store.SaveAsync(owner, new SavedPaymentMethod
        {
            ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
            CustomerReference = owner.ToString(),
            PaymentMethodReference = account.ItemId,
            Brand = Brand,
            Last4 = BankAccountNumbers.LastDigits(account),
            IsSuspended = account.Status != BankAccountStatus.Verified,
        }, addedById: addedById, cancellationToken: cancellationToken);

    /// <summary>
    /// Ends what the owner allowed for the numbers the bank account had before: its payment method gets a new ID, and stays the
    /// default if it was. When a person entered other numbers that nobody checked yet, it is removed until they are, because
    /// they can be another account. The caller saves the session.
    /// </summary>
    /// <param name="account">The bank account.</param>
    /// <param name="owner">The party that pays from it.</param>
    /// <param name="addedById">The ID of the user who chose it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    public async Task RenewAsync(BankAccount account, PartyRef owner, string addedById, CancellationToken cancellationToken = default)
    {
        // Other numbers from a person clear the corrections.
        if (IsBeingChecked(account) && account.Corrections.Count == 0)
        {
            await RemoveAsync(owner, account.ItemId, cancellationToken);

            return;
        }

        if (await FindAsync(owner, account.ItemId, cancellationToken) is { } method)
        {
            await _store.RenewIdAsync(owner, method.ItemId, cancellationToken);
        }

        await KeepAsync(account, owner, addedById, cancellationToken);
    }

    /// <summary>
    /// Stops offering a bank account as a payment method. The caller saves the session.
    /// </summary>
    /// <param name="owner">The party that paid from it.</param>
    /// <param name="bankAccountId">The ID of the bank account.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    public async Task RemoveAsync(PartyRef owner, string bankAccountId, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(owner, bankAccountId, cancellationToken) is { } method)
        {
            await _store.RemoveAsync(owner, method.ItemId, cancellationToken);
        }
    }

    private static bool IsBankAccount(CustomerPaymentMethod method)
        => string.Equals(method.PaymentMethod?.ProviderKey, CheckoutBankDebitsConstants.ProviderKey, StringComparison.OrdinalIgnoreCase);
}
