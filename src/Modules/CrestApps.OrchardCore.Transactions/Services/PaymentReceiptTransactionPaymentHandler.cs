using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Receipts;
using CrestApps.OrchardCore.Transactions.FinancialDocuments;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Sends the customer a receipt for every payment applied to a transaction, however it was paid, and a notice for
/// every refund of one, however the refund finished. A signed-up customer receives them through the notification
/// system, so they honor their channel preference; a guest receives them by email at the address captured when they
/// bought. When an account pays and there is no buyer to reach, its billing contacts receive them.
/// </summary>
public sealed class PaymentReceiptTransactionPaymentHandler : ITransactionPaymentHandler, IPaymentRefundHandler
{
    private readonly ITransactionReceiptBuilder _receiptBuilder;
    private readonly IReceiptHtmlRenderer _htmlRenderer;
    private readonly ITransactionManager _transactionManager;
    private readonly ICustomerOwnerNotifier _ownerNotifier;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentReceiptTransactionPaymentHandler"/> class.
    /// </summary>
    /// <param name="receiptBuilder">The builder for the receipt of one payment.</param>
    /// <param name="htmlRenderer">The renderer for the receipt's email body.</param>
    /// <param name="transactionManager">The transaction manager, used to record that the receipt was sent.</param>
    /// <param name="ownerNotifier">The notifier that reaches the customer: a user through their notifications, a guest by email.</param>
    /// <param name="serviceProvider">The service provider the optional link, numbering and payment attempt services are resolved from.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PaymentReceiptTransactionPaymentHandler(
        ITransactionReceiptBuilder receiptBuilder,
        IReceiptHtmlRenderer htmlRenderer,
        ITransactionManager transactionManager,
        ICustomerOwnerNotifier ownerNotifier,
        IServiceProvider serviceProvider,
        IClock clock,
        ILogger<PaymentReceiptTransactionPaymentHandler> logger,
        IStringLocalizer<PaymentReceiptTransactionPaymentHandler> stringLocalizer)
    {
        _receiptBuilder = receiptBuilder;
        _htmlRenderer = htmlRenderer;
        _transactionManager = transactionManager;
        _ownerNotifier = ownerNotifier;
        _serviceProvider = serviceProvider;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task PaymentRecordedAsync(TransactionPaymentRecordedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var transaction = context.Transaction;

        if (string.IsNullOrEmpty(transaction.OwnerId))
        {
            return;
        }

        // The receipt gets its short number before it is built and sent, and keeps it: every later copy of this
        // receipt shows the number the customer was sent.
        var numbered = await IssueReceiptNumberAsync(context.Payment, cancellationToken);

        var receipt = await _receiptBuilder.BuildAsync(transaction, context.Payment, cancellationToken);

        if (receipt is null)
        {
            if (numbered)
            {
                await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);
            }

            return;
        }

        var amount = $"{transaction.Currency} {CurrencyScale.Format(receipt.Total, transaction.Currency)}";
        var title = string.IsNullOrEmpty(transaction.Title) ? S["your purchase"].Value : transaction.Title;
        var subject = S["Receipt for your payment of {0}", amount].Value;
        var text = S["Thank you. We received your payment of {0} for {1}. Your receipt reference is {2}.", amount, title, receipt.Reference].Value;
        var html = await _htmlRenderer.RenderAsync(receipt, cancellationToken);

        // A signed-up customer can open the receipt online again later, in the admin or in the site theme as the site
        // chose. A guest has no account to sign in with, so their email carries the receipt alone.
        var receiptUrl = await GetReceiptUrlAsync(transaction, context.Payment, cancellationToken);

        if (!string.IsNullOrEmpty(receiptUrl))
        {
            var linkText = S["View your receipt online"].Value;

            text += " " + S["View it online: {0}", receiptUrl].Value;
            html += $"<p><a href=\"{HtmlEncoder.Default.Encode(receiptUrl)}\">{HtmlEncoder.Default.Encode(linkText)}</a></p>";
        }

        var delivered = await NotifyOwnerAsync(TransactionEmailKinds.PaymentReceipt, transaction, subject, text, html, cancellationToken);

        if (!delivered)
        {
            _logger.LogWarning("The receipt for a payment on transaction '{TransactionId}' could not be delivered to its owner.", transaction.ItemId);

            if (numbered)
            {
                await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);
            }

            await ReportUnreachablePayerAsync(transaction, cancellationToken);

            return;
        }

        // The audit trail says the customer was sent proof of payment, which is what support is asked about.
        transaction.Events.Add(new TransactionEvent
        {
            CreatedUtc = _clock.UtcNow,
            Type = TransactionEventType.Note,
            Message = S["A receipt for {0} was sent to the customer.", amount].Value,
        });

        await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);
    }

    private async Task<string> GetReceiptUrlAsync(Transaction transaction, TransactionEvent payment, CancellationToken cancellationToken)
    {
        if (transaction.OwnerKind == CustomerOwnerKind.Guest ||
            _serviceProvider.GetService<ITransactionCustomerLinkService>() is not { } links)
        {
            return null;
        }

        return await links.GetReceiptUrlAsync(transaction, payment, cancellationToken);
    }

    private async Task<bool> IssueReceiptNumberAsync(TransactionEvent payment, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(payment.ReceiptNumber) ||
            payment.Amount is not > 0m ||
            _serviceProvider.GetService<IFinancialDocumentNumberGenerator>() is not { } generator)
        {
            return false;
        }

        var number = await generator.GenerateAsync(new FinancialDocumentNumberRequest(FinancialDocumentKind.Receipt), cancellationToken);

        payment.ReceiptNumber = number.PublicToken;

        return true;
    }

    /// <inheritdoc/>
    public async Task RefundSucceededAsync(PaymentRefund refund, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refund);

        if (string.IsNullOrEmpty(refund.OriginalAttemptId) || _serviceProvider.GetService<IPaymentAttemptStore>() is not { } attemptStore)
        {
            return;
        }

        // The refund names the payment it returns; the payment names the transaction it paid for, and that is where
        // the customer is known.
        var attempt = await attemptStore.FindByIdAsync(refund.OriginalAttemptId, cancellationToken);

        if (attempt is null ||
            !string.Equals(attempt.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // A payment that settled several transactions names none of them: the refund names the one it was started from,
        // and a refund of the whole payment is told against the first, since one customer owes them all.
        var refundedFor = string.Equals(refund.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(refund.ReferenceId)
                ? refund.ReferenceId
                : attempt.ReferenceId;

        var several = string.IsNullOrEmpty(refundedFor);

        if (several)
        {
            var settled = await SharedPaymentAttempts.GetTransactionIdsAsync(_serviceProvider, attempt, cancellationToken);

            refundedFor = settled.Count > 0 ? settled[0] : null;
        }

        if (string.IsNullOrEmpty(refundedFor))
        {
            return;
        }

        var transaction = await _transactionManager.FindByIdAsync(refundedFor, cancellationToken);

        if (transaction is null || string.IsNullOrEmpty(transaction.OwnerId))
        {
            return;
        }

        var amount = $"{refund.Currency} {CurrencyScale.Format(refund.RefundGrossAmount, refund.Currency)}";
        var title = several || string.IsNullOrEmpty(transaction.Title) ? S["your purchase"].Value : transaction.Title;
        var subject = S["Your refund of {0}", amount].Value;
        var text = S["We refunded {0} for {1} to the card or account you paid with. It can take a few business days to appear on your statement.", amount, title].Value;

        var delivered = await NotifyOwnerAsync(TransactionEmailKinds.Refund, transaction, subject, text, html: null, cancellationToken);

        if (!delivered)
        {
            _logger.LogWarning("The notice for refund '{RefundId}' on transaction '{TransactionId}' could not be delivered to its owner.", refund.ItemId, transaction.ItemId);

            await ReportUnreachablePayerAsync(transaction, cancellationToken);

            return;
        }

        transaction.Events.Add(new TransactionEvent
        {
            CreatedUtc = _clock.UtcNow,
            Type = TransactionEventType.Note,
            Message = S["A refund of {0} was made, and the customer was told.", amount].Value,
        });

        await _transactionManager.UpdateAsync(transaction, data: null, cancellationToken);
    }

    // Told to the buyer. A debt an account owes without a buyer, such as its work order's, has nobody at its own address, so
    // the account's billing contacts are told instead.
    private async Task<bool> NotifyOwnerAsync(string kind, Transaction transaction, string subject, string text, string html, CancellationToken cancellationToken)
    {
        var message = new CustomerOwnerMessage
        {
            Kind = kind,
            Models = new Dictionary<string, object>(StringComparer.Ordinal) { [TransactionEmailKinds.TransactionModelName] = transaction },
            Subject = subject,
            Summary = text,
            TextBody = text,
            HtmlBody = html,
        };

        if (await _ownerNotifier.NotifyAsync(transaction.GetOwner(), transaction.GetGuestContact(), message, cancellationToken))
        {
            return true;
        }

        if (transaction.OwnerKind != CustomerOwnerKind.Guest)
        {
            return false;
        }

        var delivered = false;

        foreach (var contact in await TransactionBillingContacts.GetAsync(
            transaction,
            _serviceProvider.GetService<IPartyMembershipService>(),
            _serviceProvider.GetService<IPartyBillingProfileService>(),
            cancellationToken))
        {
            delivered |= await _ownerNotifier.NotifyAsync(contact.Owner, contact.Contact, message, cancellationToken);
        }

        return delivered;
    }

    // An account nobody can be told for is a person's to put right.
    private async Task ReportUnreachablePayerAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IUnreachablePayerReporter>() is { } reporter)
        {
            await reporter.ReportAsync(transaction, cancellationToken);
        }
    }
}
