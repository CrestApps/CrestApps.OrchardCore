using System.Globalization;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Delivers payment reminders. An authenticated owner is reached through the notification system so the
/// reminder honors the owner's channel preference; a guest owner (who has no user account) is reached by email
/// using the contact captured at purchase time, when the email feature is available. A message that asks for a payment
/// another party owes, such as an account, goes to that party's billing contacts instead, when it has any.
/// </summary>
public sealed class DefaultTransactionReminderService : ITransactionReminderService
{
    private readonly ICustomerOwnerNotifier _ownerNotifier;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultTransactionReminderService"/> class.
    /// </summary>
    /// <param name="ownerNotifier">The notifier that reaches the owner: a user through their notifications, a guest by email.</param>
    /// <param name="serviceProvider">The service provider the optional invoice and pay-link services are resolved from.</param>
    /// <param name="clock">The clock used to stamp the reminder.</param>
    /// <param name="localClock">The clock that turns the stored UTC due date into the site's time zone.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultTransactionReminderService(
        ICustomerOwnerNotifier ownerNotifier,
        IServiceProvider serviceProvider,
        IClock clock,
        ILocalClock localClock,
        ILogger<DefaultTransactionReminderService> logger,
        IStringLocalizer<DefaultTransactionReminderService> stringLocalizer)
    {
        _ownerNotifier = ownerNotifier;
        _serviceProvider = serviceProvider;
        _clock = clock;
        _localClock = localClock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<bool> SendReminderAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        if (string.IsNullOrEmpty(transaction.OwnerId) || transaction.OutstandingAmount <= 0m)
        {
            return false;
        }

        var amount = CurrencyFormat.WithCode(transaction.OutstandingAmount, transaction.Currency);
        var title = GetTitle(transaction);
        var payers = await GetPayersAsync(transaction, cancellationToken);
        var invoice = await PrepareInvoiceAsync(transaction, payers, cancellationToken);

        // Dates are compared and shown as the owner reads them, in the site's time zone.
        var today = (await DocumentDates.ToSiteTimeAsync(_localClock, _clock.UtcNow)).Date;
        var due = transaction.DueUtc.HasValue
            ? await DocumentDates.ToSiteDueDateAsync(_localClock, transaction.DueUtc.Value)
            : (DateTime?)null;

        // The first notice on the due date is the invoice itself coming due; later ones chase an unpaid balance.
        var dueToday = transaction.ReminderCount == 0 &&
            due.HasValue &&
            due.Value.Date == today;

        string body;

        if (dueToday)
        {
            body = S["A payment of {0} for {1} is due today.", amount, title].Value;
        }
        else if (due.HasValue && due.Value.Date > today)
        {
            // Sent by hand before the due date.
            body = S["This is a reminder that a payment of {0} for {1} is due on {2:d}.", amount, title, due.Value].Value;
        }
        else if (due.HasValue)
        {
            body = S["This is a reminder that you have an outstanding balance of {0} for {1}, which was due on {2:d}.", amount, title, due.Value].Value;
        }
        else
        {
            body = S["This is a reminder that you have an outstanding balance of {0} for {1}.", amount, title].Value;
        }

        var reminder = new Reminder
        {
            Values = BuildValues(transaction, amount, due, invoice),
            Subject = dueToday
                ? S["Payment due today: {0}", amount].Value
                : S["Payment reminder: {0} outstanding", amount].Value,
            Summary = dueToday
                ? S["A payment of {0} for {1} is due today.", amount, title].Value
                : S["You have an outstanding balance of {0} for {1}.", amount, title].Value,
            Body = body + invoice.Instructions,
            ActionUrl = invoice.PayUrl,
            ActionText = S["Pay {0}", amount].Value,
            InvoiceUrl = invoice.InvoiceUrl,
            InvoiceText = S["View your invoice"].Value,
        };

        if (!await DeliverAsync(transaction, payers, reminder, cancellationToken))
        {
            await KeepIssuedInvoiceNumberAsync(transaction, invoice, cancellationToken);
            await ReportUnreachablePayerAsync(transaction, cancellationToken);

            return false;
        }

        var now = _clock.UtcNow;

        transaction.ReminderCount++;
        transaction.LastReminderSentUtc = now;
        transaction.UpdatedUtc = now;
        transaction.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.ReminderSent,
            Message = S["A payment reminder for {0} was sent.", amount].Value,
        });

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> SendUpcomingReminderAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        if (string.IsNullOrEmpty(transaction.OwnerId) || transaction.OutstandingAmount <= 0m || !transaction.DueUtc.HasValue)
        {
            return false;
        }

        var amount = CurrencyFormat.WithCode(transaction.OutstandingAmount, transaction.Currency);
        var title = GetTitle(transaction);
        var due = await DocumentDates.ToSiteDueDateAsync(_localClock, transaction.DueUtc.Value);

        // Charged to whichever payment method is the payer's default on the day, the notice names the one it is now.
        var paymentMethod = await ScheduledChargePaymentMethod.DescribeAsync(_serviceProvider, transaction, cancellationToken);
        var nothingToCharge = transaction.AutoCharge is { ChargesDefaultPaymentMethod: true } && string.IsNullOrEmpty(paymentMethod);
        var payers = await GetPayersAsync(transaction, cancellationToken);
        var delivered = false;
        var invoice = default(InvoiceDetails);

        // A payment that will be taken automatically needs no action, only notice: the owner should know which
        // card is charged and when, so a charge is never a surprise and a card that will not work can be
        // replaced in time. A payment the owner makes themselves needs a call to action instead.
        if (transaction.AutoCollection is not null && !nothingToCharge)
        {
            // Both the buyer, who knows what it is for, and whoever manages the payer's billing are told.
            foreach (var recipient in WithBuyer(transaction, payers))
            {
                var mayName = await ScheduledChargePaymentMethod.MayBeNamedToAsync(_serviceProvider, transaction, recipient.Owner, cancellationToken);

                delivered |= await DeliverAsync(transaction, [recipient], BuildAutomaticCharge(transaction, amount, title, due, mayName, paymentMethod), cancellationToken);
            }
        }
        else if (transaction.AutoCollection is not null)
        {
            // Someone has to act: whoever owes it, not the buyer who ordered for them.
            foreach (var recipient in payers)
            {
                delivered |= await DeliverAsync(transaction, [recipient], BuildNothingToCharge(transaction, amount, title, due, recipient), cancellationToken);
            }
        }
        else
        {
            // A payment the owner makes themselves: the reminder is their invoice, with a link that pays it.
            invoice = await PrepareInvoiceAsync(transaction, payers, cancellationToken);
            delivered = await DeliverAsync(transaction, payers, new Reminder
            {
                Values = BuildValues(transaction, amount, due, invoice),
                Subject = S["Payment due on {1:d}: {0}", amount, due].Value,
                Summary = S["A payment of {0} for {1} is due on {2:d}.", amount, title, due].Value,
                Body = S["This is a reminder that a payment of {0} for {1} is due on {2:d}.", amount, title, due].Value + invoice.Instructions,
                ActionUrl = invoice.PayUrl,
                ActionText = S["Pay {0}", amount].Value,
                InvoiceUrl = invoice.InvoiceUrl,
                InvoiceText = S["View your invoice"].Value,
            }, cancellationToken);
        }

        if (!delivered)
        {
            await KeepIssuedInvoiceNumberAsync(transaction, invoice, cancellationToken);
            await ReportUnreachablePayerAsync(transaction, cancellationToken);

            return false;
        }

        var now = _clock.UtcNow;

        transaction.UpcomingReminderSentUtc = now;
        transaction.UpdatedUtc = now;
        transaction.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.ReminderSent,
            Message = S["A reminder that {0} is due on {1:d} was sent.", amount, due].Value,
        });

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> SendInvoiceAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        if (string.IsNullOrEmpty(transaction.OwnerId) || transaction.OutstandingAmount <= 0m || transaction.AutoCollection is not null)
        {
            return false;
        }

        var amount = CurrencyFormat.WithCode(transaction.OutstandingAmount, transaction.Currency);
        var title = GetTitle(transaction);
        var payers = await GetPayersAsync(transaction, cancellationToken);
        var invoice = await PrepareInvoiceAsync(transaction, payers, cancellationToken);
        var numbered = !string.IsNullOrEmpty(transaction.InvoiceNumber);

        // The invoice itself, not a reminder: it asks for the payment for the first time.
        var due = transaction.DueUtc.HasValue
            ? await DocumentDates.ToSiteDueDateAsync(_localClock, transaction.DueUtc.Value)
            : (DateTime?)null;

        var body = due.HasValue
            ? S["Here is your invoice for {0}: {1}, due on {2:d}.", title, amount, due.Value].Value
            : S["Here is your invoice for {0}: {1}.", title, amount].Value;

        var reminder = new Reminder
        {
            Kind = TransactionEmailKinds.PaymentRequest,
            Values = BuildValues(transaction, amount, due, invoice),
            Subject = numbered
                ? S["Invoice {0}", transaction.InvoiceNumber].Value
                : S["Invoice for {0}", title].Value,
            Summary = S["Your invoice for {0}: {1}.", title, amount].Value,
            Body = body + invoice.Instructions,
            ActionUrl = invoice.PayUrl,
            ActionText = S["Pay {0}", amount].Value,
        };

        if (!await DeliverAsync(transaction, payers, reminder, cancellationToken))
        {
            await KeepIssuedInvoiceNumberAsync(transaction, invoice, cancellationToken);
            await ReportUnreachablePayerAsync(transaction, cancellationToken);

            return false;
        }

        var now = _clock.UtcNow;

        // It counts as the first notice, so the reminder sweep waits the reminder interval before it chases the owner.
        transaction.ReminderCount++;
        transaction.LastReminderSentUtc = now;
        transaction.UpdatedUtc = now;
        transaction.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.InvoiceSent,
            Message = numbered
                ? S["Invoice {0} for {1} was sent.", transaction.InvoiceNumber, amount].Value
                : S["The invoice for {0} was sent.", amount].Value,
        });

        return true;
    }

    private Reminder BuildAutomaticCharge(Transaction transaction, string amount, string title, DateTime due, bool mayNamePaymentMethod, string paymentMethod)
    {
        var values = BuildValues(transaction, amount, due, default);
        var subject = S["Upcoming payment: {0} on {1:d}", amount, due].Value;

        if (!mayNamePaymentMethod)
        {
            // Such as the buyer who ordered for an account, who isn't told what the account pays with.
            return new Reminder
            {
                Values = values,
                Subject = subject,
                Summary = S["{0} for {1} will be charged automatically on {2:d}.", amount, title, due].Value,
                Body = S["This is a reminder that the scheduled payment of {0} for {1} will be charged automatically on {2:d}. You do not need to do anything.", amount, title, due].Value,
            };
        }

        return new Reminder
        {
            Values = values,
            Subject = subject,
            Summary = string.IsNullOrEmpty(paymentMethod)
                ? S["{0} for {1} will be charged to your payment method on file on {2:d}.", amount, title, due].Value
                : S["{0} for {1} will be charged to {2} on {3:d}.", amount, title, paymentMethod, due].Value,
            Body = string.IsNullOrEmpty(paymentMethod)
                ? S["This is a reminder that your scheduled payment of {0} for {1} will be charged to your payment method on file on {2:d}. You do not need to do anything. If that payment method has changed, please contact us before then.", amount, title, due].Value
                : S["This is a reminder that your scheduled payment of {0} for {1} will be charged to {2} on {3:d}. You do not need to do anything. If that payment method has changed, please contact us before then.", amount, title, paymentMethod, due].Value,
        };
    }

    private Reminder BuildNothingToCharge(Transaction transaction, string amount, string title, DateTime due, TransactionBillingContact recipient)
        => new()
        {
            Values = BuildValues(transaction, amount, due, default),
            Subject = S["Upcoming payment: {0} on {1:d}", amount, due].Value,
            Summary = S["{0} for {1} is due on {2:d}, but there is no payment method on file to charge.", amount, title, due].Value,

            // Someone reached by e-mail alone has no account to add a payment method in.
            Body = recipient.Owner.Kind == CustomerOwnerKind.Guest
                ? S["This is a reminder that the scheduled payment of {0} for {1} is due on {2:d}. There is no payment method on file to charge anymore, so we will ask you to pay it then.", amount, title, due].Value
                : S["This is a reminder that your scheduled payment of {0} for {1} is due on {2:d}. There is no payment method on file to charge anymore. Add one before then, or we will ask you to pay it yourself.", amount, title, due].Value,
        };

    private static IEnumerable<TransactionBillingContact> WithBuyer(Transaction transaction, IReadOnlyList<TransactionBillingContact> payers)
        => payers.Any(payer => payer.Owner.Equals(transaction.GetOwner()))
            ? payers
            : GetBuyer(transaction).Concat(payers);

    // Who is asked to pay: the billing contacts of whoever owes it, or the buyer when they owe it themselves or it has none.
    private async Task<IReadOnlyList<TransactionBillingContact>> GetPayersAsync(Transaction transaction, CancellationToken cancellationToken)
        => await TransactionBillingContacts.GetAsync(
            transaction,
            _serviceProvider.GetService<IPartyMembershipService>(),
            _serviceProvider.GetService<IPartyBillingProfileService>(),
            cancellationToken) is { Count: > 0 } contacts
                ? contacts
                : GetBuyer(transaction);

    private static IReadOnlyList<TransactionBillingContact> GetBuyer(Transaction transaction)
        => [new TransactionBillingContact(transaction.GetOwner(), transaction.GetGuestContact())];

    // Numbers the invoice the first time the owner is told about it, and creates the link that pays it without signing
    // in. Both services are optional, so a site without them still sends a plain reminder.
    private async Task<InvoiceDetails> PrepareInvoiceAsync(Transaction transaction, IReadOnlyList<TransactionBillingContact> recipients, CancellationToken cancellationToken)
    {
        // A guest, or a payer reached by its billing e-mail address alone, has no account to sign in with.
        var canSignIn = recipients.Any(recipient => recipient.Owner.Kind != CustomerOwnerKind.Guest);

        var issued = _serviceProvider.GetService<ITransactionInvoiceService>() is { } invoices &&
            await invoices.EnsureInvoiceNumberAsync(transaction, cancellationToken);

        var payUrl = _serviceProvider.GetService<ITransactionPayLinkService>() is { } payLinks
            ? await payLinks.CreatePayUrlAsync(transaction, cancellationToken)
            : null;

        var instructions = string.Empty;

        if (!string.IsNullOrEmpty(transaction.InvoiceNumber))
        {
            instructions += " " + S["Invoice {0}.", transaction.InvoiceNumber].Value;
        }

        if (!string.IsNullOrEmpty(payUrl))
        {
            instructions += " " + S["Pay it online, no sign-in needed: {0}", payUrl].Value;
        }
        else if (canSignIn)
        {
            instructions += " " + S["Please sign in to pay it."].Value;
        }

        var invoiceUrl = canSignIn ? await GetInvoiceUrlAsync(transaction, cancellationToken) : null;

        if (!string.IsNullOrEmpty(invoiceUrl))
        {
            instructions += " " + S["View your invoice: {0}", invoiceUrl].Value;
        }

        return new InvoiceDetails(issued, payUrl, invoiceUrl, instructions);
    }

    // A signed-up owner can open their invoice page, in the admin or in the site theme as the site chose. A guest has no
    // account to sign in with, so their pay link is the only link they get. The invoice page needs the Receipts module.
    private async Task<string> GetInvoiceUrlAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(transaction.InvoiceNumber) ||
            _serviceProvider.GetService<ITransactionInvoiceBuilder>() is null ||
            _serviceProvider.GetService<ITransactionCustomerLinkService>() is not { } links)
        {
            return null;
        }

        return await links.GetInvoiceUrlAsync(transaction, cancellationToken);
    }

    // An invoice number is issued once. When the notice that carried it could not be delivered, the number is kept on
    // the transaction anyway, so the next attempt sends the same number instead of using up another.
    private async Task KeepIssuedInvoiceNumberAsync(Transaction transaction, InvoiceDetails invoice, CancellationToken cancellationToken)
    {
        if (invoice.Issued && _serviceProvider.GetService<ITransactionManager>() is { } manager)
        {
            await manager.UpdateAsync(transaction, data: null, cancellationToken);
        }
    }

    // An account nobody can be told for is a person's to put right.
    private async Task ReportUnreachablePayerAsync(Transaction transaction, CancellationToken cancellationToken)
    {
        if (_serviceProvider.GetService<IUnreachablePayerReporter>() is { } reporter)
        {
            await reporter.ReportAsync(transaction, cancellationToken);
        }
    }

    // The same text with the pay link as a button and the invoice as a link, for channels that show HTML.
    private static string BuildHtmlBody(Reminder reminder)
    {
        if (string.IsNullOrEmpty(reminder.ActionUrl) && string.IsNullOrEmpty(reminder.InvoiceUrl))
        {
            return null;
        }

        var encoder = HtmlEncoder.Default;
        var html = $"<p>{encoder.Encode(reminder.Body)}</p>";

        if (!string.IsNullOrEmpty(reminder.ActionUrl))
        {
            html += $"<p><a href=\"{encoder.Encode(reminder.ActionUrl)}\" style=\"display:inline-block;padding:10px 18px;background:#0d6efd;color:#ffffff;text-decoration:none;border-radius:6px;\">{encoder.Encode(reminder.ActionText)}</a></p>";
        }

        if (!string.IsNullOrEmpty(reminder.InvoiceUrl))
        {
            html += $"<p><a href=\"{encoder.Encode(reminder.InvoiceUrl)}\">{encoder.Encode(reminder.InvoiceText)}</a></p>";
        }

        return html;
    }

    // What the store's template of the message can use besides the transaction itself: the links, the number, what is
    // owed and when, already formatted for the payer.
    private static Dictionary<string, string> BuildValues(Transaction transaction, string amount, DateTime? due, InvoiceDetails invoice)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TransactionEmailKinds.AmountDueValueName] = amount,
        };

        if (!string.IsNullOrEmpty(invoice.PayUrl))
        {
            values[TransactionEmailKinds.PayUrlValueName] = invoice.PayUrl;
        }

        if (!string.IsNullOrEmpty(invoice.InvoiceUrl))
        {
            values[TransactionEmailKinds.DocumentUrlValueName] = invoice.InvoiceUrl;
        }

        if (!string.IsNullOrEmpty(transaction.InvoiceNumber))
        {
            values[TransactionEmailKinds.DocumentNumberValueName] = transaction.InvoiceNumber;
        }

        if (due.HasValue)
        {
            values[TransactionEmailKinds.DueDateValueName] = due.Value.ToString("d", CultureInfo.CurrentCulture);
        }

        return values;
    }

    private string GetTitle(Transaction transaction)
        => string.IsNullOrEmpty(transaction.Title)
            ? S["your recent purchase"].Value
            : transaction.Title;

    // Delivered once it reached one of them.
    private async Task<bool> DeliverAsync(Transaction transaction, IReadOnlyList<TransactionBillingContact> recipients, Reminder reminder, CancellationToken cancellationToken)
    {
        var message = new CustomerOwnerMessage
        {
            Kind = reminder.Kind,
            Models = new Dictionary<string, object>(StringComparer.Ordinal) { [TransactionEmailKinds.TransactionModelName] = transaction },
            Values = reminder.Values ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Subject = reminder.Subject,
            Summary = reminder.Summary,
            TextBody = reminder.Body,
            HtmlBody = BuildHtmlBody(reminder),
        };

        var delivered = false;

        foreach (var recipient in recipients)
        {
            delivered |= await _ownerNotifier.NotifyAsync(recipient.Owner, recipient.Contact, message, cancellationToken);
        }

        return delivered;
    }

    private sealed class Reminder
    {
        public string Kind { get; init; } = TransactionEmailKinds.PaymentReminder;

        public IReadOnlyDictionary<string, string> Values { get; init; }

        public string Subject { get; init; }

        public string Summary { get; init; }

        public string Body { get; init; }

        public string ActionUrl { get; init; }

        public string ActionText { get; init; }

        public string InvoiceUrl { get; init; }

        public string InvoiceText { get; init; }
    }

    private readonly record struct InvoiceDetails(bool Issued, string PayUrl, string InvoiceUrl, string Instructions);
}
