using System.Security.Claims;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Turns the payment of a balance into the bank debit it asks for: which balance, whose bank accounts may pay it, and how a
/// debit that ended is told to Checkout.
/// </summary>
internal sealed class BankDebitPayments
{
    private readonly ITransactionManager _transactions;
    private readonly IPaymentMethodOwnerResolver _owners;
    private readonly PartyPaymentMethodsAccess _access;
    private readonly BankPaymentMethods _methods;
    private readonly IPartyDirectory _parties;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitPayments"/> class.
    /// </summary>
    /// <param name="transactions">Finds the balances that are paid.</param>
    /// <param name="owners">Says whose payment methods pay what a party owes.</param>
    /// <param name="access">Says whose payment methods a person manages.</param>
    /// <param name="methods">The payment methods that stand for bank accounts.</param>
    /// <param name="parties">Names parties.</param>
    public BankDebitPayments(
        ITransactionManager transactions,
        IPaymentMethodOwnerResolver owners,
        PartyPaymentMethodsAccess access,
        BankPaymentMethods methods,
        IPartyDirectory parties)
    {
        _transactions = transactions;
        _owners = owners;
        _access = access;
        _methods = methods;
        _parties = parties;
    }

    /// <summary>
    /// Finds the one balance a checkout pays.
    /// </summary>
    /// <param name="session">The checkout.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The balance, or <see langword="null"/> when the checkout sells something, pays several balances, or pays one a bank debit can't.</returns>
    public async Task<Transaction> FindBalanceAsync(CheckoutSession session, CancellationToken cancellationToken = default)
    {
        // One debit pays one balance, so a return reopens exactly what the debit paid.
        if (session is not { SettlesExistingBalance: true, References.Count: 0 } ||
            !string.Equals(session.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(session.ReferenceId))
        {
            return null;
        }

        var transaction = await _transactions.FindByIdAsync(session.ReferenceId, cancellationToken);

        return transaction is not null
            && !transaction.GetPayer().IsEmpty
            && string.Equals(transaction.Currency, Banking.BankDebits.BankDebitsConstants.Currency, StringComparison.OrdinalIgnoreCase)
                ? transaction
                : null;
    }

    /// <summary>
    /// Lists the parties whose payment methods pay a balance.
    /// </summary>
    /// <param name="transaction">The balance.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The parties.</returns>
    public Task<IReadOnlyList<PartyRef>> GetOwnersAsync(Transaction transaction, CancellationToken cancellationToken = default)
        => TransactionPaymentMethodOwners.GetAsync(transaction, _owners, cancellationToken);

    /// <summary>
    /// Lists the parties whose payment methods pay a balance and that a person manages the payment methods of. Only their
    /// bank accounts are shown to that person or charged at their request.
    /// </summary>
    /// <param name="transaction">The balance.</param>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The parties, or none.</returns>
    public async Task<IReadOnlyList<PartyRef>> GetOwnersForAsync(Transaction transaction, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var owners = new List<PartyRef>();

        foreach (var owner in await GetOwnersAsync(transaction, cancellationToken))
        {
            if (!(await _access.FindAsync(user, owner.Kind, owner.Id, cancellationToken)).IsEmpty)
            {
                owners.Add(owner);
            }
        }

        return owners;
    }

    /// <summary>
    /// Finds a payment method that stands for a bank account of one of the parties.
    /// </summary>
    /// <param name="owners">The parties.</param>
    /// <param name="matches">Says which payment method is meant.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The payment method, or <see langword="null"/>.</returns>
    public async Task<CustomerPaymentMethod> FindMethodAsync(IReadOnlyList<PartyRef> owners, Func<CustomerPaymentMethod, bool> matches, CancellationToken cancellationToken = default)
    {
        foreach (var owner in owners)
        {
            if ((await _methods.ListAsync(owner, cancellationToken)).FirstOrDefault(matches) is { } method)
            {
                return method;
            }
        }

        return null;
    }

    /// <summary>
    /// Describes the debit that pays a balance.
    /// </summary>
    /// <param name="transaction">The balance.</param>
    /// <param name="method">The payment method that stands for the bank account.</param>
    /// <param name="owners">The parties whose accounts pay the balance.</param>
    /// <param name="amount">What is taken.</param>
    /// <param name="idempotencyKey">Names the debit, so asking twice makes it once.</param>
    /// <param name="createdBy">The user name of who asked for it, or <see langword="null"/> when nobody did, as for an automatic payment.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The request.</returns>
    public async Task<BankDebitRequest> DescribeAsync(
        Transaction transaction,
        CustomerPaymentMethod method,
        IReadOnlyList<PartyRef> owners,
        decimal amount,
        string idempotencyKey,
        string createdBy,
        CancellationToken cancellationToken = default)
    {
        var payer = transaction.GetPayer();
        var source = new RecordRef(TransactionsConstants.RecordKind, transaction.ItemId);
        var coveredBy = new List<RecordRef> { source };

        // An authorization can name the balance or what it bills, such as the invoice.
        if (!string.IsNullOrEmpty(transaction.ReferenceType) && !string.IsNullOrEmpty(transaction.ReferenceId))
        {
            coveredBy.Add(new RecordRef(transaction.ReferenceType, transaction.ReferenceId));
        }

        if (!string.IsNullOrEmpty(transaction.ParentReferenceType) && !string.IsNullOrEmpty(transaction.ParentReferenceId))
        {
            coveredBy.Add(new RecordRef(transaction.ParentReferenceType, transaction.ParentReferenceId));
        }

        return new BankDebitRequest
        {
            IdempotencyKey = idempotencyKey,
            Payer = payer,
            PayerName = await _parties.GetNameAsync(payer, cancellationToken),
            AccountOwners = owners,
            Amount = amount,
            Currency = transaction.Currency,
            BankAccountId = method.PaymentMethod.PaymentMethodReference,
            MethodReference = method.ItemId,
            Source = source,
            CoveredBy = coveredBy,
            Description = transaction.Title,
            StatementReference = transaction.InvoiceNumber,
            CreatedBy = createdBy,
        };
    }

    /// <summary>
    /// Says what a debit that ended means for what comes next.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <returns>One of the <see cref="PaymentFailureKinds"/>.</returns>
    public static string KindOf(BankDebit debit)
        => debit.Failure != BankDebitFailure.NoLongerOwed
            ? KindOf(debit.Failure)
            : debit.Presentments.Any(presentment => !string.IsNullOrEmpty(presentment.ReturnCode))

                // The bank returned it before, and presenting it again for another amount is not the same debit.
                ? PaymentFailureKinds.NotRepeatable
                : PaymentFailureKinds.AmountChanged;

    /// <summary>
    /// Says what a failed debit means for what comes next. Apart from a missing authorization, the payment method is not
    /// charged again by itself: the bank already got every presentment the rules allow.
    /// </summary>
    /// <param name="failure">Why the debit ended.</param>
    /// <returns>One of the <see cref="PaymentFailureKinds"/>.</returns>
    public static string KindOf(BankDebitFailure failure)
        => failure is BankDebitFailure.AuthorizationRevoked or BankDebitFailure.AuthorizationMismatch ? PaymentFailureKinds.AuthorizationRevoked : PaymentFailureKinds.MethodInvalid;
}
