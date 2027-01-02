using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Follows how the invoices of an agreement are paid: whether its account can be charged, what is charged or no longer is, and what is overdue.
/// </summary>
internal sealed class AgreementBillingPayments
{
    // How long after a try that failed an invoice is sent again. After the last one it is left to people, who find why in
    // the log.
    private static readonly TimeSpan[] _sendPauses = [TimeSpan.FromHours(1), TimeSpan.FromHours(4), TimeSpan.FromHours(12), TimeSpan.FromHours(24), TimeSpan.FromHours(48)];

    private readonly AgreementBillingWork _work;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public AgreementBillingPayments(
        AgreementBillingWork work,
        ILogger<AgreementBillingPayments> logger,
        IStringLocalizer<AgreementBillingPayments> stringLocalizer)
    {
        _work = work;
        _logger = logger;
        S = stringLocalizer;
    }

    // Has the automatic charge of each open invoice follow the agreement: taken off while the agreement is collected by
    // hand, the invoice bills another account than it now has, or days on it are to be credited; put back after; and made
    // once a payment method is there again, or its reminders are resumed. A charge someone else took off stays off. Then
    // keeps whether the account can be charged.
    public async Task FollowChargesAsync(string agreementId, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        var (isAutomatic, isNeeded, canCharge, wasMissing) = (false, false, false, false);
        List<string> open = [];

        await AdoptRevisionsAsync(agreementId, cancellationToken);
        await _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);

            isAutomatic = record.CollectionMode == AgreementCollectionMode.AutoPay;
            isNeeded = isAutomatic && (agreement.Status is AgreementStatus.Active or AgreementStatus.Paused || record.Invoices.Exists(invoice => !invoice.IsClosed));
            canCharge = isNeeded && await services.GetRequiredService<AgreementPaymentSetup>().CanChargeAsync(agreement, cancellationToken);
            wasMissing = record.PaymentSetupMissingSinceUtc is not null;
            open = [.. record.Invoices.Where(invoice => isAutomatic && !invoice.IsClosed).Select(invoice => invoice.InvoiceId)];
        });

        foreach (var invoiceId in open)
        {
            await FollowChargeAsync(agreementId, invoiceId, canCharge, isBack: wasMissing && canCharge, result, cancellationToken);
        }

        var isMissing = isNeeded && !canCharge;

        // Saved after the charges: a stop in between makes them again, of what is still owed.
        if (isMissing != wasMissing)
        {
            await _work.RunAsync(async services =>
            {
                var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

                if (isMissing)
                {
                    record.PaymentSetupMissingSinceUtc = services.GetRequiredService<IClock>().UtcNow;
                    AddNotice(record, AgreementBillingNoticeKind.PaymentSetupMissing, AgreementBillingNoticeKind.PaymentSetupCompleted, null);
                }
                else
                {
                    record.PaymentSetupMissingSinceUtc = null;

                    if (isNeeded)
                    {
                        AddNotice(record, AgreementBillingNoticeKind.PaymentSetupCompleted, AgreementBillingNoticeKind.PaymentSetupMissing, null);
                    }
                    else
                    {
                        // Nothing was set up: it is no longer needed, so nobody is told of it, nor that it is missing.
                        record.Notices.RemoveAll(notice => notice.Kind == AgreementBillingNoticeKind.PaymentSetupMissing);
                    }
                }

                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            });
        }
    }

    // While an agreement is collected by hand, or is gone, nothing of it is charged: neither what was scheduled before, nor
    // a draft or an invoice waiting for approval once it is issued, nor a part of a payment schedule. Run each time, so what
    // couldn't be stopped is tried until it is.
    public async Task StopAutomaticChargesAsync(string agreementId, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        List<string> open = [];

        await AdoptRevisionsAsync(agreementId, cancellationToken);
        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var isGone = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken) is null;

            if (record is not null && (isGone || record.CollectionMode == AgreementCollectionMode.Manual))
            {
                open = [.. record.Invoices.Where(invoice => !invoice.IsClosed).Select(invoice => invoice.InvoiceId)];
            }
        });

        foreach (var invoiceId in open)
        {
            await FollowChargeAsync(agreementId, invoiceId, canCharge: false, isBack: false, result, cancellationToken);
        }
    }

    // Writes down the revisions people drafted, which the record doesn't know yet, while nothing of the agreement may be
    // charged, or not all of it: one drafted then has its charge taken off, and gets it back once that is over. So does one
    // of an account the agreement had before: issuing it asks no handler, so it is seen to while it is a draft. The charge
    // that a draft copied from an invoice that lost its own since is taken off for good.
    private Task AdoptRevisionsAsync(string agreementId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken);

            if (record is null)
            {
                return;
            }

            var isAutomatic = agreement is not null && record.CollectionMode == AgreementCollectionMode.AutoPay;
            var mayHold = isAutomatic
                && (agreement.Status == AgreementStatus.Paused
                    || record.Charges.Exists(charge => charge.IsDrafted)
                    || record.Invoices.Exists(invoice => !invoice.IsClosed && (invoice.AwaitsCredit || invoice.ChargeState == AgreementInvoiceChargeState.Held)));
            var account = new PartyRef(PartyKinds.Account, record.AccountId);
            var others = new HashSet<PartyRef>();

            foreach (var entry in record.Invoices.Where(entry => !entry.IsClosed))
            {
                if (await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(entry.InvoiceId, cancellationToken) is { BillTo.Party: { IsEmpty: false } payer } && payer != account)
                {
                    others.Add(payer);
                }
            }

            if (isAutomatic && !mayHold && others.Count == 0 && !record.Invoices.Exists(entry => entry is { IsClosed: false, ChargeState: AgreementInvoiceChargeState.Left }))
            {
                return;
            }

            var changed = false;

            foreach (var invoice in await ListUnissuedAsync(services, agreementId, [account, .. others], cancellationToken))
            {
                var known = record.Invoices.Find(entry => entry.InvoiceId == invoice.ItemId);

                if (await AgreementRevisionCharge.IsLostAsync(services, record, invoice, cancellationToken))
                {
                    if (invoice.AutoCharge)
                    {
                        invoice.AutoCharge = false;
                        await services.GetRequiredService<IInvoiceStore>().UpdateAsync(invoice, cancellationToken);
                        changed = true;
                    }

                    if (known is null)
                    {
                        known = new AgreementBillingInvoice { InvoiceId = invoice.ItemId, IsHandled = true, CreatedUtc = services.GetRequiredService<IClock>().UtcNow };
                        record.Invoices.Add(known);
                    }

                    changed |= known.ChargeState != AgreementInvoiceChargeState.Left;
                    known.ChargeState = AgreementInvoiceChargeState.Left;

                    continue;
                }

                var isByHand = !isAutomatic || AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement);

                if (!isByHand && !mayHold || known is not null)
                {
                    continue;
                }

                var off = isByHand ? AgreementInvoiceChargeState.Stopped : AgreementInvoiceChargeState.Held;

                // The charge of a revision that asks for days to be credited is taken off as it is drafted
                // (AgreementInvoiceHandler).
                var isOff = record.Invoices.Exists(entry => entry.InvoiceId == invoice.RevisionOfId && entry.ChargeState == off)
                    || (isByHand ? invoice.AutoCharge : !invoice.AutoCharge && await IsHeldAsync(services, agreement, record, invoice, cancellationToken));

                record.Invoices.Add(new AgreementBillingInvoice
                {
                    InvoiceId = invoice.ItemId,
                    IsHandled = true,
                    ChargeState = isOff ? off : AgreementInvoiceChargeState.None,
                    CreatedUtc = services.GetRequiredService<IClock>().UtcNow,
                });
                changed = true;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

    // Ends the billing of a deleted agreement. Its invoices stay, to be followed where they are, but nothing charges them.
    public async Task EndAsync(string agreementId, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        List<string> plans = [];

        await _work.RunAsync(async services =>
            plans = [.. (await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken))?.Plans.Values ?? Enumerable.Empty<string>()]);

        foreach (var planId in plans)
        {
            await _work.RunAsync(services => services.GetRequiredService<IRecurringPlanService>().CancelAsync(planId, cancellationToken));
        }

        await StopAutomaticChargesAsync(agreementId, result, cancellationToken);
        await SendDueAsync(agreementId, cancellationToken);

        if (!result.Succeeded)
        {
            return;
        }

        await _work.RunAsync(async services =>
        {
            // One that still has to be sent is looked at until it is.
            if (await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is { IsSettled: false } record
                && record.Invoices.TrueForAll(invoice => invoice.SendOnUtc is null))
            {
                record.IsSettled = true;
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });
    }

    private async Task FollowChargeAsync(string agreementId, string invoiceId, bool canCharge, bool isBack, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        var (isStopped, isWaiting, takesOff) = (false, false, false);

        // Looked at first, in a unit of work that changes nothing on the ledger: taking a charge off commits on its own.
        List<string> scheduled = [];
        List<string> put = [];

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, cancellationToken);
            var invoices = services.GetRequiredService<IInvoiceStore>();

            if (record.Invoices.Find(item => item.InvoiceId == invoiceId) is not { } entry || await invoices.FindByIdAsync(invoiceId, cancellationToken) is not { } invoice)
            {
                return;
            }

            // Automatically was chosen for the account the agreement has now, not for the one before.
            var isByHand = agreement is null || record.CollectionMode == AgreementCollectionMode.Manual || AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement);
            var isHeld = !isByHand && await IsHeldAsync(services, agreement, record, invoice, cancellationToken);
            var before = entry.ChargeState;
            var sending = (entry.SendOnUtc, entry.SendTries);

            takesOff = entry.TakesChargeOff && invoice is { Status: InvoiceStatus.Open, AmountDue: > 0 };
            isStopped = isByHand || isHeld;

            var off = isByHand ? AgreementInvoiceChargeState.Stopped : AgreementInvoiceChargeState.Held;

            if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.PendingApproval)
            {
                var isCharged = invoice.AutoCharge;

                if (isStopped && invoice.AutoCharge)
                {
                    invoice.AutoCharge = false;
                    entry.ChargeState = off;
                }
                else if (!isStopped && entry.ChargeState is AgreementInvoiceChargeState.Stopped or AgreementInvoiceChargeState.Held)
                {
                    invoice.AutoCharge = true;
                    entry.ChargeState = AgreementInvoiceChargeState.None;
                }

                // A revision that was just found is written down as stopped before it is, so the state alone doesn't tell.
                if (entry.ChargeState != before || invoice.AutoCharge != isCharged)
                {
                    await invoices.UpdateAsync(invoice, cancellationToken);
                    await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
                }

                return;
            }

            if (invoice is not { Status: InvoiceStatus.Open, AmountDue: > 0 })
            {
                return;
            }

            var transactions = services.GetRequiredService<ITransactionManager>();

            foreach (var id in TransactionsOf(invoice))
            {
                if (await transactions.FindByIdAsync(id, cancellationToken) is { AutoCharge: not null } transaction)
                {
                    scheduled.Add(id);

                    // It was due, and waits for its reminders to be resumed (AgreementChargeHold).
                    isWaiting |= !isStopped && transaction.AutoCharge.HeldSinceUtc is not null && await AgreementChargeHold.IsPausedAsync(services, invoice, transaction, cancellationToken);
                }
            }

            if (takesOff)
            {
                return;
            }

            var isUnseen = entry.ChargeState == AgreementInvoiceChargeState.None && invoice.AutoCharge && invoice.Schedule is not { Count: > 0 };

            if (isStopped)
            {
                if (scheduled.Count > 0 || isUnseen || entry.ChargeState is AgreementInvoiceChargeState.Awaiting or AgreementInvoiceChargeState.Held)
                {
                    entry.ChargeState = off;
                    entry.StoppedTransactionIds = [.. entry.StoppedTransactionIds.Union(scheduled, StringComparer.Ordinal)];

                    if (isHeld)
                    {
                        // It asks for days that are to be credited.
                        KeepUnsent(entry);
                    }
                    else if (entry.SendOnUtc is null && invoice.SentUtc is null && (await AgreementBillingWork.SettingsAsync(services)).SendInvoices)
                    {
                        AskToSend(entry, services);
                    }
                }
                else if (entry.ChargeState == AgreementInvoiceChargeState.Scheduled)
                {
                    entry.ChargeState = AgreementInvoiceChargeState.Left;
                }
            }
            else
            {
                // One that was issued while its charge failed to be scheduled is charged like one whose payment method is back.
                var isPutBack = entry.ChargeState is AgreementInvoiceChargeState.Stopped or AgreementInvoiceChargeState.Held
                    || entry.ChargeState == AgreementInvoiceChargeState.Awaiting && (isBack || entry.RetriesCharge)
                    || isUnseen && scheduled.Count == 0;

                if (isPutBack)
                {
                    put = entry.StoppedTransactionIds.Count > 0 ? [.. entry.StoppedTransactionIds.Except(scheduled, StringComparer.Ordinal)]
                        : scheduled.Count == 0 ? [.. TransactionsOf(invoice)] : [];
                }

                if (put.Count > 0)
                {
                    // Kept until each is scheduled, so a stop in between tries it again.
                    if (!canCharge)
                    {
                        entry.ChargeState = AgreementInvoiceChargeState.Awaiting;
                        put = [];
                    }
                }
                else if (scheduled.Count > 0)
                {
                    entry.ChargeState = AgreementInvoiceChargeState.Scheduled;
                    entry.StoppedTransactionIds = [];
                }
                else if (entry.ChargeState == AgreementInvoiceChargeState.Scheduled)
                {
                    // It was taken off, and not by this: someone wants it paid by hand.
                    entry.ChargeState = AgreementInvoiceChargeState.Left;
                }

                if (isWaiting)
                {
                    AskToSendOnce(entry, invoice, services);
                }
                else if (scheduled.Count > 0 && put.Count == 0)
                {
                    KeepUnsent(entry);
                }
            }

            if (entry.ChargeState != before || sending != (entry.SendOnUtc, entry.SendTries) || scheduled.Count > 0 && isStopped)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

        if (isStopped || takesOff)
        {
            var isOff = true;

            foreach (var transactionId in scheduled)
            {
                await _work.RunAsync(async services =>
                {
                    if (services.GetService<ISavedPaymentMethodChargeService>() is not { } charges)
                    {
                        return;
                    }

                    var canceled = await charges.CancelAsync(transactionId, cancellationToken);

                    if (!canceled.Succeeded)
                    {
                        isOff = false;
                        result.Fail(S["An automatic charge couldn't be stopped, and is tried again on the next run: {0}", string.Join(" ", canceled.Errors)]);
                    }
                });
            }

            if (takesOff && isOff)
            {
                await _work.RunAsync(async services =>
                {
                    var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

                    // From now on, a charge on it is one that a person asked for.
                    if (record?.Invoices.Find(item => item.InvoiceId == invoiceId) is { TakesChargeOff: true } entry)
                    {
                        entry.TakesChargeOff = false;
                        await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
                    }
                });
            }

            return;
        }

        if (put.Count > 0)
        {
            await PutBackAsync(agreementId, invoiceId, put, isWaiting, cancellationToken);
        }
    }

    /// <summary>
    /// Has an invoice that isn't charged automatically now sent to the customer (<see cref="SendDueAsync"/>), once the record is
    /// saved.
    /// </summary>
    /// <param name="entry">The invoice, on the record.</param>
    /// <param name="services">The services.</param>
    internal static void AskToSend(AgreementBillingInvoice entry, IServiceProvider services)
        => (entry.SendOnUtc, entry.SendTries) = (services.GetRequiredService<IClock>().UtcNow, 0);

    // For as long as it waits: one that was given up isn't begun again on each run.
    private static void AskToSendOnce(AgreementBillingInvoice entry, Invoice invoice, IServiceProvider services)
    {
        if (invoice.SentUtc is null && entry is { SendOnUtc: null, SendTries: 0 })
        {
            AskToSend(entry, services);
        }
    }

    // It is charged after all, or asks for too much.
    private static void KeepUnsent(AgreementBillingInvoice entry)
        => (entry.SendOnUtc, entry.SendTries) = (null, 0);

    /// <summary>
    /// Sends the invoices that aren't charged automatically now and the customer doesn't have yet. One whose payment is in
    /// flight waits for how that ends. One that couldn't be sent is tried again a few times, ever later; without an address
    /// it is tried once, which tells staff.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task SendDueAsync(string agreementId, CancellationToken cancellationToken)
    {
        List<(string InvoiceId, bool IsLast)> due = [];

        // Written down before it is sent: a stop in between costs a try, and never has it sent on every run.
        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var now = services.GetRequiredService<IClock>().UtcNow;
            var changed = false;

            foreach (var entry in record?.Invoices.Where(entry => entry.SendOnUtc <= now) ?? [])
            {
                var invoice = await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(entry.InvoiceId, cancellationToken);

                if (invoice is not { Status: InvoiceStatus.Open, AmountDue: > 0, SentUtc: null })
                {
                    KeepUnsent(entry);
                    changed = true;

                    continue;
                }

                if (await IsBeingPaidAsync(services, entry, invoice, cancellationToken))
                {
                    continue;
                }

                var hasAddress = !string.IsNullOrEmpty(invoice.BillTo?.Contact?.Email);

                entry.SendOnUtc = hasAddress && entry.SendTries < _sendPauses.Length ? now.Add(_sendPauses[entry.SendTries]) : null;
                entry.SendTries++;
                due.Add((entry.InvoiceId, entry.SendOnUtc is null));
                changed = true;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

        foreach (var (invoiceId, isLast) in due)
        {
            try
            {
                await _work.RunAsync(async services =>
                {
                    if (services.GetService<IInvoiceSender>() is { } sender
                        && await sender.SendAsync(new InvoiceSendRequest { InvoiceId = invoiceId }, cancellationToken) is { Succeeded: false } sent
                        && _logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("The invoice {InvoiceId} isn't charged automatically and couldn't be sent. It is tried again: {IsTriedAgain}. {Errors}", invoiceId.SanitizeLogValue(), !isLast, string.Join(" ", sent.Errors).SanitizeLogValue());
                    }
                });
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The others were counted as tried too, so they are.
                _logger.LogError(exception, "Sending the invoice {InvoiceId} failed. It is tried again: {IsTriedAgain}.", invoiceId.SanitizeLogValue(), !isLast);
            }
        }
    }

    // Whether money for an invoice is on its way, in whole or for a part of it, or may still be taken because its charge
    // couldn't be taken off yet: the customer would pay twice.
    private static async Task<bool> IsBeingPaidAsync(IServiceProvider services, AgreementBillingInvoice entry, Invoice invoice, CancellationToken cancellationToken)
    {
        if (await IsInFlightAsync(services, invoice, cancellationToken))
        {
            return true;
        }

        if (entry.ChargeState != AgreementInvoiceChargeState.Stopped)
        {
            return false;
        }

        var transactions = services.GetRequiredService<ITransactionManager>();

        foreach (var id in TransactionsOf(invoice))
        {
            if (await transactions.FindByIdAsync(id, cancellationToken) is { AutoCharge: not null })
            {
                return true;
            }
        }

        return false;
    }

    // Whether money for an invoice, in whole or for a part of it, is on its way: a bank takes days to settle a debit.
    private static async Task<bool> IsInFlightAsync(IServiceProvider services, Invoice invoice, CancellationToken cancellationToken)
    {
        if (services.GetService<IPaymentsInFlight>() is not { } payments)
        {
            return false;
        }

        foreach (var id in TransactionsOf(invoice))
        {
            if (await payments.FindAsync(id, cancellationToken) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether an invoice of an agreement is overdue: what the agreement's page, its record and its workflows go by. A payment
    /// on its way keeps an invoice from falling overdue, as the ledger has it, but doesn't settle one that already is: only
    /// the money does, and the payment can still be returned.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="entry">What the agreement keeps about the invoice.</param>
    /// <param name="invoice">The invoice, or <see langword="null"/> when it was deleted.</param>
    /// <param name="today">The day it is where the site is.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is overdue.</returns>
    internal static async Task<bool> IsOverdueAsync(IServiceProvider services, AgreementBillingInvoice entry, Invoice invoice, DateOnly today, CancellationToken cancellationToken)
        => invoice is { Status: InvoiceStatus.Open, AmountDue: > 0m }
            && InvoiceLifecycle.IsOverdue(invoice, today)
            && (entry.IsOverdue || !await IsRestInFlightAsync(services, invoice, cancellationToken, dueBefore: today));

    // Whether everything still owed on an invoice has a payment on its way. As on the ledger, a transaction with a payment
    // in flight isn't late, whatever the amount: no other payment is taken meanwhile, and what is left is late once it
    // clears. Each part of a payment schedule is a transaction of its own.
    // With a day, only the parts due before it count: one due later isn't paid yet, and isn't late.
    internal static async Task<bool> IsRestInFlightAsync(IServiceProvider services, Invoice invoice, CancellationToken cancellationToken, DateOnly? dueBefore = null)
    {
        if (services.GetService<IPaymentsInFlight>() is not { } payments)
        {
            return false;
        }

        var transactions = services.GetRequiredService<ITransactionManager>();
        var isInFlight = false;
        var later = (invoice.Schedule ?? []).Where(part => part.DueDate >= dueBefore).Select(part => part.TransactionId).ToHashSet(StringComparer.Ordinal);

        foreach (var id in TransactionsOf(invoice).Where(id => !later.Contains(id)))
        {
            if (await payments.FindAsync(id, cancellationToken) is not null)
            {
                isInFlight = true;
            }
            else if (await transactions.FindByIdAsync(id, cancellationToken) is { OutstandingAmount: > 0m })
            {
                return false;
            }
        }

        return isInFlight;
    }

    // Schedules charges again. Each has its own lock and unit of work, and asks only for what is still owed, so doing it
    // again after a stop in between takes nothing twice.
    private async Task PutBackAsync(string agreementId, string invoiceId, List<string> transactionIds, bool isWaiting, CancellationToken cancellationToken)
    {
        var isScheduled = true;
        List<string> due = [];
        List<string> paused = [];

        foreach (var transactionId in transactionIds)
        {
            await _work.RunAsync(async services =>
            {
                var invoice = await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(invoiceId, cancellationToken);
                var transaction = await services.GetRequiredService<ITransactionManager>().FindByIdAsync(transactionId, cancellationToken);

                if (transaction is null or { OutstandingAmount: <= 0 })
                {
                    return;
                }

                // Looked at again on each run. One that is scheduled already waits too (AgreementChargeHold).
                if (await AgreementChargeHold.IsPausedAsync(services, invoice, transaction, cancellationToken))
                {
                    paused.Add(transactionId);

                    return;
                }

                if (services.GetService<ISavedPaymentMethodChargeService>() is not { } charges)
                {
                    isScheduled = false;

                    return;
                }

                var part = invoice.Schedule?.FirstOrDefault(part => part.TransactionId == transactionId);
                var dueDate = part?.DueDate ?? invoice.DueDate;
                var clock = services.GetRequiredService<IClock>();
                var isDue = dueDate is not { } day || day <= await AgreementBillingWork.TodayAsync(services);
                var chargeOn = isDue ? clock.UtcNow : await SiteDates.ToUtcAsync(services.GetRequiredService<ISiteService>(), clock, dueDate.Value);
                var scheduled = await charges.ScheduleAsync(transactionId, savedPaymentMethodId: null, chargeOn, cancellationToken);

                if (!scheduled.Succeeded)
                {
                    isScheduled = false;

                    if (_logger.IsEnabled(LogLevel.Warning))
                    {
                        _logger.LogWarning("The invoice {InvoiceId} couldn't be charged again: {Errors}", invoiceId.SanitizeLogValue(), string.Join(" ", scheduled.Errors).SanitizeLogValue());
                    }
                }
                else if (isDue)
                {
                    due.Add(transactionId);
                }
            });
        }

        await _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);

            if (record.Invoices.Find(item => item.InvoiceId == invoiceId) is { } entry)
            {
                // The ledger was busy, say, or reminders are paused. A charge that is given up for want of a payment method isn't
                // retried.
                var left = isScheduled ? paused : transactionIds;
                var state = left.Count == 0 ? AgreementInvoiceChargeState.Scheduled : AgreementInvoiceChargeState.Awaiting;
                var sending = (entry.SendOnUtc, entry.SendTries);

                // The customer gets the invoice instead of the charge.
                if (paused.Count > 0 && await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(invoiceId, cancellationToken) is { } invoice)
                {
                    AskToSendOnce(entry, invoice, services);
                }
                else if (left.Count == 0 && !isWaiting)
                {
                    KeepUnsent(entry);
                }

                if (entry.ChargeState != state || sending != (entry.SendOnUtc, entry.SendTries) || entry.RetriesCharge != left.Count > 0 || !entry.StoppedTransactionIds.SequenceEqual(left, StringComparer.Ordinal))
                {
                    entry.ChargeState = state;
                    entry.StoppedTransactionIds = left;
                    entry.RetriesCharge = left.Count > 0;
                    await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
                }
            }
        });

        // Charged last: one that is declined for good is noted on the record (AgreementChargesHandler).
        foreach (var transactionId in due)
        {
            await _work.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(transactionId, cancellationToken));
        }
    }

    /// <summary>
    /// Gives what an invoice asks for on the ledger: the whole, or each part of its payment schedule.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <returns>The ids.</returns>
    internal static IEnumerable<string> TransactionsOf(Invoice invoice)
        => (invoice.Schedule is { Count: > 0 } parts ? parts.Select(part => part.TransactionId) : [invoice.TransactionId]).Where(id => !string.IsNullOrEmpty(id));

    // Whether days on an invoice are to be given back, so charging it whole would take too much: they are on a draft credit
    // note, they wait for one, or the agreement is suspended and they are credited once it is resumed or canceled. A
    // revision that isn't issued yet asks for the same as the invoice it is to replace.
    internal static async Task<bool> IsHeldAsync(IServiceProvider services, Agreement agreement, AgreementBillingRecord record, Invoice invoice, CancellationToken cancellationToken)
    {
        string[] ids = invoice.Status is InvoiceStatus.Draft or InvoiceStatus.PendingApproval && !string.IsNullOrEmpty(invoice.RevisionOfId) ? [invoice.ItemId, invoice.RevisionOfId] : [invoice.ItemId];

        if (record.Invoices.Exists(entry => entry.AwaitsCredit && ids.Contains(entry.InvoiceId, StringComparer.Ordinal))
            || await IsForAsync(record.Charges.Where(charge => charge.IsDrafted)))
        {
            return true;
        }

        if (agreement.Status != AgreementStatus.Paused
            || agreement.Suspensions?.LastOrDefault(suspension => suspension.ToUtc is null) is not { } suspended
            || !(await AgreementBillingWork.SettingsAsync(services)).CreditUnusedDays)
        {
            return false;
        }

        var firstDay = AgreementPeriods.DayOf(agreement, suspended.FromUtc);

        return await IsForAsync(record.Charges.Where(charge => charge is { Kind: AgreementBillingChargeKind.RecurringLine, IsWhole: false, Amount: > 0, InvoiceId: not null } && charge.ServiceEnd >= firstDay));

        // Whether the invoice, or the one it was a revision of, is one these are on.
        async Task<bool> IsForAsync(IEnumerable<AgreementBillingCharge> charges)
        {
            foreach (var invoiceId in charges.Select(charge => charge.InvoiceId).Distinct(StringComparer.Ordinal))
            {
                if (ids.Contains(invoiceId, StringComparer.Ordinal) || (await AgreementBillingWork.StandingInvoiceAsync(services, invoiceId, cancellationToken))?.ItemId is { } standing && ids.Contains(standing, StringComparer.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }

    // The invoices of an agreement nobody issued yet: drafts, those sent back by their approver, those waiting for approval
    // and revisions.
    private static async Task<List<Invoice>> ListUnissuedAsync(IServiceProvider services, string agreementId, IReadOnlyList<PartyRef> payers, CancellationToken cancellationToken)
    {
        const int PageSize = 100;

        var found = new List<Invoice>();

        foreach (var status in new[] { InvoiceStatus.Draft, InvoiceStatus.PendingApproval })
        {
            for (var page = 1; ; page++)
            {
                var query = new InvoiceQuery { Status = status, BillTo = [.. payers] };
                var entries = (await services.GetRequiredService<IInvoiceManager>().PageAsync(page, PageSize, query, cancellationToken)).Entries.ToList();

                found.AddRange(entries.Where(invoice => AgreementInvoicesObserver.AgreementsOf(invoice).Contains(agreementId, StringComparer.Ordinal)));

                if (entries.Count < PageSize)
                {
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Looks again at an invoice that was paid once its payment is returned, however long after, or that is collected again
    /// after it was written off. It isn't charged by itself again, nor is a revision of it: the bank just took the money back,
    /// so the customer pays it.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task ReopenAsync(string agreementId, string invoiceId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            if (await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken) is { } record
                && await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, cancellationToken) is { } invoice)
            {
                await ReopenAsync(services, record, [invoice], cancellationToken);
            }
        });

    /// <summary>
    /// Finds the closed invoices that are owed again and that nobody told of, as when the ledger's change was missed. It
    /// asks for what the account owes past its due date, which is short, rather than read every invoice there ever was.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task ReopenOwedAsync(string agreementId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            const int PageSize = 100;

            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);

            if (string.IsNullOrEmpty(agreement.AccountId) || !record.Invoices.Exists(entry => entry.IsClosed))
            {
                return;
            }

            var owed = new List<Invoice>();
            var query = new InvoiceQuery { OverdueOn = await AgreementBillingWork.TodayAsync(services), BillTo = [AgreementInvoiceBuilder.PayerOf(agreement)], OnlyBillTo = true };

            for (var page = 1; ; page++)
            {
                var entries = (await services.GetRequiredService<IInvoiceManager>().PageAsync(page, PageSize, query, cancellationToken)).Entries.ToList();

                owed.AddRange(entries);

                if (entries.Count < PageSize)
                {
                    break;
                }
            }

            await ReopenAsync(services, record, owed, cancellationToken);
        });

    private static async Task ReopenAsync(IServiceProvider services, AgreementBillingRecord record, List<Invoice> invoices, CancellationToken cancellationToken)
    {
        var isChanged = false;
        var isSent = (await AgreementBillingWork.SettingsAsync(services)).SendInvoices;

        foreach (var invoice in invoices.Where(invoice => invoice is { Status: InvoiceStatus.Open, AmountDue: > 0m }))
        {
            var entry = record.Invoices.Find(entry => entry.InvoiceId == invoice.ItemId);

            // Issued before anyone looked at the invoice it revises, whose payment was returned: that one is void by now, so
            // this one is looked at instead.
            if (entry is null && await AgreementRevisionCharge.IsLostAsync(services, record, invoice, cancellationToken))
            {
                entry = new AgreementBillingInvoice { InvoiceId = invoice.ItemId, IsHandled = true, IsClosed = true, CreatedUtc = services.GetRequiredService<IClock>().UtcNow };
                record.Invoices.Add(entry);
            }

            if (entry is not { IsClosed: true })
            {
                continue;
            }

            entry.IsClosed = false;
            entry.ChargeState = AgreementInvoiceChargeState.Left;
            entry.StoppedTransactionIds = [];
            entry.RetriesCharge = false;

            // One paid before its day still has its charge, which FollowChargeAsync takes off.
            entry.TakesChargeOff = true;

            // It was to be charged, so the customer may never have got it.
            if (isSent)
            {
                AskToSendOnce(entry, invoice, services);
            }

            // A revision copies it, and would be charged as it is issued, also where nobody bills agreements any more.
            if (invoice.AutoCharge)
            {
                invoice.AutoCharge = false;
                await services.GetRequiredService<IInvoiceStore>().UpdateAsync(invoice, cancellationToken);
            }

            isChanged = true;
        }

        if (!isChanged)
        {
            return;
        }

        // The agreement may have ended long ago: it is looked at each hour until this is paid.
        record.IsSettled = false;
        await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
    }

    /// <summary>
    /// Whether what an invoice asks for, or a part of it, is charged automatically once nothing holds it: it is scheduled, or
    /// was taken off or failed for a reason that passes.
    /// </summary>
    /// <param name="entry">What the agreement keeps about the invoice.</param>
    /// <param name="invoice">The invoice.</param>
    /// <param name="transaction">What it asks for, or a part of it.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsToBeCharged(AgreementBillingInvoice entry, Invoice invoice, Transaction transaction)
        => !entry.TakesChargeOff
            && (transaction.AutoCharge is not null
                || entry.ChargeState is AgreementInvoiceChargeState.Awaiting or AgreementInvoiceChargeState.Stopped or AgreementInvoiceChargeState.Held
                || entry.ChargeState == AgreementInvoiceChargeState.None && invoice.AutoCharge && invoice.Schedule is not { Count: > 0 });

    // Whether money ended that an invoice is overdue: nothing is due any more, and the last thing that lowered what was due
    // was a payment. What staff took off before that isn't asked of the customer; what they took off after it wasn't paid.
    private static async Task<bool> IsPaidAsync(IServiceProvider services, Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice is not { Status: InvoiceStatus.Open, AmountDue: <= 0m, AmountPaid: > 0m })
        {
            return false;
        }

        var transactions = services.GetRequiredService<ITransactionManager>();
        TransactionEvent last = null;

        foreach (var id in TransactionsOf(invoice))
        {
            var events = (await transactions.FindByIdAsync(id, cancellationToken))?.Events ?? [];

            foreach (var entry in events.Where(entry => entry.Type is TransactionEventType.PaymentRecorded or TransactionEventType.Adjusted))
            {
                if ((last is null || entry.CreatedUtc >= last.CreatedUtc) && !events.Any(other => other.ReversesEventId is { Length: > 0 } reversed && reversed == entry.Id))
                {
                    last = entry;
                }
            }
        }

        return last?.Type == TransactionEventType.PaymentRecorded;
    }

    // Writes down that an issued revision has no automatic charge, when the invoice it revises lost its own. One that was
    // scheduled as it was issued is taken off.
    private static async Task<bool> LoseChargeAsync(IServiceProvider services, AgreementBillingRecord record, AgreementBillingInvoice entry, Invoice revision, CancellationToken cancellationToken)
    {
        if (entry.ChargeState == AgreementInvoiceChargeState.Left || !await AgreementRevisionCharge.IsLostAsync(services, record, revision, cancellationToken))
        {
            return false;
        }

        entry.ChargeState = AgreementInvoiceChargeState.Left;
        entry.TakesChargeOff = true;

        if (revision.AutoCharge && (await AgreementBillingWork.SettingsAsync(services)).SendInvoices)
        {
            AskToSendOnce(entry, revision, services);
        }

        return true;
    }

    // Follows the invoices until nothing more happens to them, and keeps whether one is overdue.
    public Task FollowInvoicesAsync(string agreementId, CancellationToken cancellationToken)
        => _work.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId, cancellationToken);
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var today = await AgreementBillingWork.TodayAsync(services);
            var changed = false;

            // A revision written down as a draft, and issued since: before the invoice it revises is written down as closed.
            foreach (var entry in record.Invoices.Where(entry => !AgreementRevisionCharge.IsSeen(entry)))
            {
                changed |= await invoices.FindByIdAsync(entry.InvoiceId, cancellationToken) is { Number.Length: > 0 } issued
                    && await LoseChargeAsync(services, record, entry, issued, cancellationToken);
            }

            // Of each invoice that stopped being overdue without its money, the one that took its place, if any.
            var unpaid = new List<string>();

            // By index: a revision found on the way is looked at in the same run, so the agreement doesn't count as paid up
            // between the invoice that was revised and the one that took its place.
            for (var i = 0; i < record.Invoices.Count; i++)
            {
                var entry = record.Invoices[i];

                if (entry.IsClosed)
                {
                    continue;
                }

                var invoice = await invoices.FindByIdAsync(entry.InvoiceId, cancellationToken);

                if (invoice is null && string.IsNullOrEmpty(entry.Number))
                {
                    // Deleted meanwhile: what it billed is let go at the start of the next run.
                    continue;
                }

                var isClosed = invoice is null
                    || invoice.Status is InvoiceStatus.Void or InvoiceStatus.Uncollectible
                    || invoice.Status == InvoiceStatus.Open && invoice.AmountDue <= 0;

                var isOverdue = await IsOverdueAsync(services, entry, invoice, today, cancellationToken);

                if (invoice?.ReplacedById is { Length: > 0 } replacement && !record.Invoices.Exists(other => other.InvoiceId == replacement))
                {
                    // The people who revised it issue it. A charge that was taken off the one before is put on this one, unless
                    // it was taken off for good.
                    var added = new AgreementBillingInvoice
                    {
                        InvoiceId = replacement,
                        IsHandled = true,
                        ChargeState = entry.ChargeState is AgreementInvoiceChargeState.Stopped or AgreementInvoiceChargeState.Held ? entry.ChargeState : AgreementInvoiceChargeState.None,
                        CreatedUtc = services.GetRequiredService<IClock>().UtcNow,
                    };
                    record.Invoices.Add(added);

                    if (await invoices.FindByIdAsync(replacement, cancellationToken) is { } revision)
                    {
                        await LoseChargeAsync(services, record, added, revision, cancellationToken);
                    }

                    changed = true;
                }

                var isVoid = invoice is { Status: InvoiceStatus.Void, ReplacedById: null or "" };

                if (entry.IsVoid != isVoid)
                {
                    entry.IsVoid = isVoid;
                    changed = true;
                }

                if (entry.IsOverdue && !isOverdue && !await IsPaidAsync(services, invoice, cancellationToken))
                {
                    unpaid.Add(invoice?.ReplacedById);
                }

                if (entry.IsClosed != isClosed || entry.IsOverdue != isOverdue || entry.Number != (invoice?.Number ?? entry.Number))
                {
                    entry.IsClosed = isClosed;
                    entry.IsOverdue = isOverdue;
                    entry.Number = invoice?.Number ?? entry.Number;
                    changed = true;
                }
            }

            var overdue = record.Invoices.Find(entry => entry.IsOverdue);

            // A revision that is overdue itself asks for the same money, so what becomes of that one counts.
            if (!record.OverdueEndedUnpaid && unpaid.Exists(replacement => !record.Invoices.Exists(entry => entry.IsOverdue && entry.InvoiceId == replacement)))
            {
                record.OverdueEndedUnpaid = true;
                changed = true;
            }

            if (overdue is not null && record.OverdueSinceUtc is null)
            {
                record.OverdueSinceUtc = services.GetRequiredService<IClock>().UtcNow;

                // Nobody was told that it was over yet, so for them it still goes on.
                if (!record.Notices.Exists(notice => notice.Kind == AgreementBillingNoticeKind.PaymentsCurrent))
                {
                    record.OverdueEndedUnpaid = false;
                }

                AddNotice(record, AgreementBillingNoticeKind.Overdue, AgreementBillingNoticeKind.PaymentsCurrent, overdue.InvoiceId);
                changed = true;
            }
            else if (overdue is null && record.OverdueSinceUtc is not null)
            {
                record.OverdueSinceUtc = null;
                AddNotice(record, AgreementBillingNoticeKind.PaymentsCurrent, AgreementBillingNoticeKind.Overdue, null);
                changed = true;
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

    // A notice nobody was told yet is taken back by its opposite.
    private static void AddNotice(AgreementBillingRecord record, AgreementBillingNoticeKind kind, AgreementBillingNoticeKind opposite, string invoiceId)
    {
        if (record.Notices.RemoveAll(notice => notice.Kind == opposite) == 0)
        {
            record.Notices.Add(new AgreementBillingNotice { Id = IdGenerator.GenerateId(), Kind = kind, InvoiceId = invoiceId });
        }
    }
}
