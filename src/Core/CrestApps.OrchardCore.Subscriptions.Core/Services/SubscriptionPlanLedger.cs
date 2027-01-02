using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Changes what the ledger of this site invoices for an agreement that no payment provider bills. Each cycle is invoiced
/// from the one before it, so the latest transaction says what comes next.
/// </summary>
public sealed class SubscriptionPlanLedger
{
    private readonly ITransactionStore _store;
    private readonly ITransactionManager _transactions;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanLedger"/> class.
    /// </summary>
    /// <param name="store">The transactions.</param>
    /// <param name="transactions">Creates and saves transactions.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionPlanLedger(
        ITransactionStore store,
        ITransactionManager transactions,
        IClock clock,
        IStringLocalizer<SubscriptionPlanLedger> stringLocalizer)
    {
        _store = store;
        _transactions = transactions;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Invoices a new plan: the difference today, and its own amount each cycle from then on.
    /// </summary>
    /// <param name="subscription">The agreement, still on its old plan.</param>
    /// <param name="change">The change.</param>
    /// <param name="inTrial">Whether nothing was billed yet.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when the ledger is changed.</returns>
    public async Task ApplyAsync(Subscription subscription, SubscriptionPlanChange change, bool inTrial, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(change);

        if (await FindLatestAsync(subscription, cancellationToken) is not { } latest)
        {
            return;
        }

        var changesInterval = change.DurationType != latest.Recurrence.DurationType || change.BillingDuration != latest.Recurrence.BillingDuration;

        if (inTrial || change.AtPeriodEnd || !changesInterval)
        {
            SetTerms(latest.Recurrence, change.Amount, change.BillingDuration, change.DurationType, change.Title);
        }
        else
        {
            // A new period starts today, and the transaction that bills it carries the schedule on.
            latest.Recurrence.Canceled = true;
        }

        if (inTrial)
        {
            SetFirstCycle(latest, change);
        }

        await NoteAsync(latest, change.AtPeriodEnd
            ? S["The agreement changes to '{0}' with its next billing period.", change.Title]
            : S["The agreement was changed to '{0}'.", change.Title], cancellationToken);

        if (!inTrial && !change.AtPeriodEnd && (change.DueNow > 0m || changesInterval))
        {
            await InvoiceAsync(latest, change, changesInterval, cancellationToken);
        }
    }

    /// <summary>
    /// Invoices an agreement as before, after a change that waited was taken back.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when the ledger is changed.</returns>
    public async Task WithdrawAsync(Subscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        if (await FindLatestAsync(subscription, cancellationToken) is not { } latest)
        {
            return;
        }

        SetTerms(latest.Recurrence, subscription.TotalAmount, subscription.BillingDuration, subscription.DurationType, title: null);
        await NoteAsync(latest, S["The change of plan was taken back; the next billing period is invoiced as before."], cancellationToken);
    }

    private async Task<Transaction> FindLatestAsync(Subscription subscription, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(subscription.CheckoutSessionId)
            ? null
            : (await _store.GetByCheckoutSessionAsync(subscription.CheckoutSessionId, cancellationToken))
                .Where(transaction => transaction.Recurrence is { NextCycleCreated: false, Canceled: false } && SubscriptionTransactionRenewalFilter.Bills(subscription, transaction))
                .MaxBy(transaction => transaction.Recurrence.CycleNumber);

    private static void SetTerms(TransactionRecurrence recurrence, decimal amount, int duration, DurationType type, string title)
    {
        recurrence.CycleAmount = amount;
        recurrence.CycleTaxAmount = 0m;
        recurrence.BillingDuration = duration;
        recurrence.DurationType = type;
        recurrence.NextTitle = title;
    }

    // The first cycle after a trial is in the ledger from the day of the purchase.
    private static void SetFirstCycle(Transaction latest, SubscriptionPlanChange change)
    {
        latest.Recurrence.PeriodEndUtc = latest.Recurrence.Advance(latest.Recurrence.PeriodStartUtc);

        if (latest.Status != TransactionStatus.Outstanding || latest.AmountPaid > 0m)
        {
            return;
        }

        latest.Title = change.Title;
        latest.Recurrence.NextTitle = null;
        latest.Amount = change.Amount;
        latest.TaxAmount = 0m;
        latest.TotalAmount = change.Amount;
    }

    private async Task NoteAsync(Transaction transaction, string message, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        transaction.UpdatedUtc = now;
        transaction.Events.Add(new TransactionEvent { CreatedUtc = now, Type = TransactionEventType.Note, Message = message });

        await _transactions.UpdateAsync(transaction, cancellationToken: cancellationToken);
    }

    private async Task InvoiceAsync(Transaction latest, SubscriptionPlanChange change, bool startsPeriod, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var invoice = await _transactions.NewAsync(cancellationToken: cancellationToken);

        invoice.Title = startsPeriod ? change.Title : S["Change to {0}", change.Title];
        invoice.Source = latest.Source;
        invoice.OwnerId = latest.OwnerId;
        invoice.OwnerKind = latest.OwnerKind;
        invoice.GuestContactName = latest.GuestContactName;
        invoice.GuestContactEmail = latest.GuestContactEmail;
        invoice.ReferenceType = latest.ReferenceType;
        invoice.ReferenceId = change.PlanId;
        invoice.ReferenceVersionId = change.PlanVersionId;
        invoice.CheckoutSessionId = latest.CheckoutSessionId;
        invoice.PayerKind = latest.PayerKind;
        invoice.PayerId = latest.PayerId;
        invoice.PayerContact = latest.PayerContact;
        invoice.ParentReferenceType = latest.ParentReferenceType;
        invoice.ParentReferenceId = latest.ParentReferenceId;
        invoice.ObligationId = startsPeriod
            ? $"{latest.ObligationId}:cycle-{latest.Recurrence.CycleNumber + 1}"
            : $"{latest.ObligationId}:change-{change.Id}";
        invoice.Currency = latest.Currency;
        invoice.Amount = change.DueNow;
        invoice.TotalAmount = change.DueNow;
        invoice.Status = change.DueNow > 0m ? TransactionStatus.Outstanding : TransactionStatus.Paid;
        invoice.CreatedUtc = now;
        invoice.UpdatedUtc = now;

        // Due after as long as the current period was, which follows the payer's terms.
        var terms = latest.DueUtc - latest.Recurrence.PeriodStartUtc;

        invoice.DueUtc = terms > TimeSpan.Zero ? now + terms : now;

        if (startsPeriod)
        {
            invoice.Recurrence = new TransactionRecurrence
            {
                BillingDuration = change.BillingDuration,
                DurationType = change.DurationType,
                PeriodStartUtc = change.ProrationUtc,
                CycleNumber = latest.Recurrence.CycleNumber + 1,
                CycleAmount = change.Amount,
            };
            invoice.Recurrence.PeriodEndUtc = invoice.Recurrence.Advance(change.ProrationUtc);
        }

        invoice.Events.Add(new TransactionEvent
        {
            CreatedUtc = now,
            Type = TransactionEventType.Created,
            Message = S["Recorded for the change to '{0}': {1} for the new plan, less {2} for the time already billed.", change.Title, change.DueNow + change.Credit, change.Credit],
        });

        await _transactions.CreateAsync(invoice, cancellationToken: cancellationToken);
    }
}
