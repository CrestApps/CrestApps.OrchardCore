using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.Core.Services;

/// <summary>
/// The default <see cref="IUnreachablePayerReporter"/>. The payment issues belong to Checkout, so without it the note on
/// the transaction is all there is.
/// </summary>
public sealed class DefaultUnreachablePayerReporter : IUnreachablePayerReporter
{
    private readonly ITransactionManager _transactionManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultUnreachablePayerReporter"/> class.
    /// </summary>
    /// <param name="transactionManager">The transaction manager.</param>
    /// <param name="serviceProvider">The service provider the optional payment issue, membership and contact services are resolved from.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultUnreachablePayerReporter(
        ITransactionManager transactionManager,
        IServiceProvider serviceProvider,
        IClock clock,
        IStringLocalizer<DefaultUnreachablePayerReporter> stringLocalizer)
    {
        _transactionManager = transactionManager;
        _serviceProvider = serviceProvider;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<bool> ReportAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        if (transaction.PayerNotToldUtc.HasValue ||
            !string.Equals(transaction.GetPayer().Kind, PartyKinds.Account, StringComparison.OrdinalIgnoreCase) ||
            await CanReachSomeoneAsync(transaction, cancellationToken))
        {
            return false;
        }

        var now = _clock.UtcNow;
        var title = string.IsNullOrEmpty(transaction.Title) ? transaction.InvoiceNumber ?? transaction.ItemId : transaction.Title;

        // One that could not be recorded is tried again at the next notice.
        if (_serviceProvider.GetService<IPaymentIssueRecorder>() is { } recorder &&
            !await recorder.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.PayerNotTold,
                Message = S["Nobody was told about {0}: the account has no billing contact. Give the account a billing contact, and tell them about this payment yourself.", title].Value,
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transaction.ItemId,
                Amount = transaction.OutstandingAmount > 0m ? transaction.OutstandingAmount : null,
                Currency = transaction.Currency,
                CreatedUtc = now,
            }, cancellationToken))
        {
            return false;
        }

        transaction.PayerNotToldUtc = now;
        transaction.UpdatedUtc = now;
        transaction.Events.Add(new TransactionEvent
        {
            Id = IdGenerator.GenerateId(),
            CreatedUtc = now,
            Type = TransactionEventType.Note,
            Message = S["Nobody was told: the account has no billing contact."].Value,
        });

        await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);

        return true;
    }

    private async Task<bool> CanReachSomeoneAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        var contacts = await TransactionBillingContacts.GetAsync(
            transaction,
            _serviceProvider.GetService<IPartyMembershipService>(),
            _serviceProvider.GetService<IPartyBillingProfileService>(),
            cancellationToken);

        if (contacts.Count > 0)
        {
            return true;
        }

        var owner = transaction.GetOwner();
        ICustomerContact contact = transaction.GetGuestContact();

        if (_serviceProvider.GetService<ICustomerContactResolver>() is { } resolver)
        {
            contact = await resolver.ResolveAsync(owner, contact, cancellationToken);
        }
        else if (owner.Kind != CustomerOwnerKind.Guest)
        {
            return true;
        }

        // A buyer with a user account is reached by their notifications, a guest by e-mail alone.
        return owner.Kind == CustomerOwnerKind.Guest
            ? !string.IsNullOrWhiteSpace(contact?.Email)
            : contact is not null;
    }
}
