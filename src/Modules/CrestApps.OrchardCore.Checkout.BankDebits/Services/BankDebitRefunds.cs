using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Refunds bank debits. A refund is a credit to the account the money came from, sent with the business's other outgoing
/// payments. It is made only after the debit cleared, and all refunds of a debit together never exceed what it collected.
/// </summary>
internal sealed class BankDebitRefunds
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    // Much longer than a refund takes to be made, so one without a credit by then was never made.
    private static readonly TimeSpan _madeWithin = TimeSpan.FromHours(1);

    private readonly IBankDebitStore _debits;
    private readonly IBankDebitService _debitService;
    private readonly IDisbursementService _disbursements;
    private readonly IDisbursementStore _disbursementStore;
    private readonly IBankAccountManager _bankAccounts;
    private readonly INamedCatalog<AchOriginatorProfile> _originators;
    private readonly IPaymentRefundStore _refunds;
    private readonly ICheckoutRefundReconciliationService _reconciliation;
    private readonly IPaymentIssueRecorder _issues;
    private readonly IDistributedLock _locks;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitRefunds"/> class.
    /// </summary>
    /// <param name="debits">Reads the debits.</param>
    /// <param name="debitService">Tells whether a return of a debit waits for a person.</param>
    /// <param name="disbursements">Sends the money back.</param>
    /// <param name="disbursementStore">Finds the refunds made so far.</param>
    /// <param name="bankAccounts">Finds the account the money goes back to.</param>
    /// <param name="originators">Finds the business's account the money leaves from.</param>
    /// <param name="refunds">The refunds Checkout recorded.</param>
    /// <param name="reconciliation">Tells Checkout how a refund ended.</param>
    /// <param name="issues">Asks a person to look at what can't be undone.</param>
    /// <param name="locks">The distributed lock.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public BankDebitRefunds(
        IBankDebitStore debits,
        IBankDebitService debitService,
        IDisbursementService disbursements,
        IDisbursementStore disbursementStore,
        IBankAccountManager bankAccounts,
        INamedCatalog<AchOriginatorProfile> originators,
        IPaymentRefundStore refunds,
        ICheckoutRefundReconciliationService reconciliation,
        IPaymentIssueRecorder issues,
        IDistributedLock locks,
        IClock clock,
        IStringLocalizer<BankDebitRefunds> stringLocalizer)
    {
        _debits = debits;
        _debitService = debitService;
        _disbursements = disbursements;
        _disbursementStore = disbursementStore;
        _bankAccounts = bankAccounts;
        _originators = originators;
        _refunds = refunds;
        _reconciliation = reconciliation;
        _issues = issues;
        _locks = locks;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sends back a part of what a debit collected, or all of it.
    /// </summary>
    /// <param name="context">What is refunded.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>Pending until the credit settles, or why it was refused.</returns>
    public async Task<PaymentRefundResult> RefundAsync(RefundPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var debitId = string.IsNullOrEmpty(context.OriginalProviderReference) ? context.OriginalTransactionId : context.OriginalProviderReference;

        if (string.IsNullOrEmpty(debitId) || string.IsNullOrEmpty(context.IdempotencyKey))
        {
            return PaymentRefundResult.Failed("not_found", S["The bank debit was not found."]);
        }

        // One refund of a debit at a time, from adding up the earlier ones to saving this one.
        var (locker, locked) = await _locks.TryAcquireLockAsync("BankDebitRefund:" + debitId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return PaymentRefundResult.Failed("busy", S["Another refund of this payment is being made. Try again in a moment."]);
        }

        await using (locker)
        {
            if (await _debits.ReloadAsync(debitId, cancellationToken) is not { } debit)
            {
                return PaymentRefundResult.Failed("not_found", S["The bank debit was not found."]);
            }

            var key = KeyOf(context.IdempotencyKey);
            var earlier = await _disbursementStore.ListBySourceAsync(CheckoutBankDebitsConstants.RefundSourceKind, debit.ItemId, cancellationToken);

            if (earlier.FirstOrDefault(refund => string.Equals(refund.IdempotencyKey, key, StringComparison.Ordinal)) is { } repeated)
            {
                return ResultOf(repeated);
            }

            if (debit.Status != BankDebitStatus.Cleared)
            {
                return PaymentRefundResult.Failed("not_cleared", debit.IsOpen
                    ? S["The bank debit has not cleared yet, so there is nothing to send back. Cancel it, or refund it once it cleared."]
                    : S["The bank debit was not collected, so there is nothing to send back."]);
            }

            // What the bank sent back may be the money itself, and then it would leave twice.
            if (await _debitService.IsHeldAsync(debit, cancellationToken))
            {
                return PaymentRefundResult.Failed("return_waiting", S["The bank sent something back about this payment, and somebody has to look at it first. Handle it under Bank returns, then refund what is left."]);
            }

            var amount = CurrencyScale.Round(context.Amount, debit.Currency);
            var left = debit.Amount - earlier.Where(Counts).Sum(refund => refund.Amount);

            if (!string.Equals(context.Currency, debit.Currency, StringComparison.OrdinalIgnoreCase) || amount <= 0m || amount > left)
            {
                return PaymentRefundResult.Failed("too_much", S["No more than {0} can be refunded.", CurrencyFormat.WithCode(Math.Max(0m, left), debit.Currency)]);
            }

            var account = await _bankAccounts.FindByIdAsync(debit.BankAccountId, cancellationToken);

            if (account is not { Status: BankAccountStatus.Verified })
            {
                return PaymentRefundResult.Failed("account_unusable", S["The bank account the money came from is no longer verified. Send the money back another way."]);
            }

            if (account.NeedsCheckBeforePayout)
            {
                return PaymentRefundResult.Failed("account_unusable", S["The numbers of the bank account come from a correction that was imported by hand. Check the account again first, or send the money back another way."]);
            }

            // Only the account's own bank can say that other numbers are still the account the money came from.
            if (BankAccountNumberHistory.WasReplacedSince(account, debit.Current?.BatchedUtc ?? debit.CreatedUtc))
            {
                return PaymentRefundResult.Failed("account_changed", S["The numbers of the bank account changed after the payment was collected, so the refund could reach somebody else. Send the money back another way, such as by check, and record it."]);
            }

            var originator = string.IsNullOrEmpty(debit.OriginatorId) ? null : await _originators.FindByIdAsync(debit.OriginatorId, cancellationToken);

            var result = await _disbursements.CreateAsync(new DisbursementRequest
            {
                Payee = account.Owner,
                PayeeName = string.IsNullOrWhiteSpace(debit.AccountHolder) ? account.HolderName : debit.AccountHolder,
                IsBusinessPayee = debit.SecCode == "CCD",
                Amount = amount,
                Currency = debit.Currency,
                Method = DisbursementsConstants.Methods.Ach,

                // Back from where the debit was collected into.
                SourceBankAccountId = originator?.BankAccountId,
                DestinationBankAccountId = account.ItemId,
                SourceKind = CheckoutBankDebitsConstants.RefundSourceKind,
                SourceId = debit.ItemId,
                Memo = S["Refund of a payment"],
                IdempotencyKey = key,
            }, cancellationToken);

            return result.Succeeded
                ? ResultOf(result.Disbursement)
                : PaymentRefundResult.Failed("refused", string.Join(' ', result.Errors));
        }
    }

    /// <summary>
    /// Tells Checkout how a refund ended, once its credit settled or failed.
    /// </summary>
    /// <param name="refundId">The ID of Checkout's refund.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns><see langword="true"/> when the refund ended.</returns>
    public async Task<bool> ReconcileAsync(string refundId, CancellationToken cancellationToken = default)
    {
        if (await _refunds.FindByIdAsync(refundId, cancellationToken) is not { Status: RefundStatus.Requested or RefundStatus.Pending, IdempotencyKey: { Length: > 0 } key } refund)
        {
            return false;
        }

        var disbursement = await _disbursementStore.FindByIdempotencyKeyAsync(KeyOf(key), cancellationToken);

        if (disbursement is null && _clock.UtcNow - refund.CreatedUtc < _madeWithin)
        {
            return false;
        }

        var status = disbursement?.Status switch
        {
            null => RefundStatus.Failed,
            DisbursementStatus.Settled => RefundStatus.Succeeded,
            DisbursementStatus.Canceled => RefundStatus.Canceled,
            DisbursementStatus.Returned or DisbursementStatus.Failed or DisbursementStatus.Reversed => RefundStatus.Failed,
            _ => RefundStatus.Pending,
        };

        // One that crashed before the credit's reference was written gets it here.
        if (status == RefundStatus.Pending && !string.IsNullOrEmpty(refund.ProviderRefundReference))
        {
            return false;
        }

        await _reconciliation.ReconcileRemoteRefundAsync(new ReconcileRemoteRefundContext
        {
            OriginalTransactionId = refund.OriginalTransactionId,
            ProviderRefundReference = disbursement?.ItemId,
            ProviderKey = refund.ProviderKey,
            RefundedAmount = disbursement?.Amount ?? refund.RefundGrossAmount,
            Currency = disbursement?.Currency ?? refund.Currency,
            Status = status,
            Reason = disbursement is null ? S["The refund was interrupted before any money was sent. Refund the payment again."].Value : disbursement.FailureReason,
            IdempotencyKey = key,
            GatewayMode = refund.GatewayMode,
        }, cancellationToken);

        return status != RefundStatus.Pending;
    }

    /// <summary>
    /// Cancels the refunds of a debit the bank took back that have not left yet.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    /// <returns>The refunds that could not be stopped, because they are in a bank file or were paid already.</returns>
    public async Task<IReadOnlyList<Disbursement>> StopAsync(BankDebit debit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debit);

        var (locker, locked) = await _locks.TryAcquireLockAsync("BankDebitRefund:" + debit.ItemId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            throw new InvalidOperationException($"A refund of the bank debit '{debit.ItemId}' is being made.");
        }

        await using (locker)
        {
            var ids = (await _disbursementStore.ListBySourceAsync(CheckoutBankDebitsConstants.RefundSourceKind, debit.ItemId, cancellationToken)).Select(refund => refund.ItemId).ToArray();

            foreach (var id in ids)
            {
                // Read again each time: a cancellation can save the session, and what was read before is stale then.
                if (await _disbursementStore.FindByIdAsync(id, cancellationToken) is { Status: DisbursementStatus.Pending } waiting)
                {
                    await _disbursements.CancelAsync(waiting, S["The bank returned the payment."], cancellationToken);
                }
            }

            foreach (var refund in (await _refunds.GetByOriginalTransactionAsync(debit.ItemId, cancellationToken)).Select(refund => refund.ItemId).ToArray())
            {
                await ReconcileAsync(refund, cancellationToken);
            }

            return [.. (await _disbursementStore.ListBySourceAsync(CheckoutBankDebitsConstants.RefundSourceKind, debit.ItemId, cancellationToken)).Where(Counts)];
        }
    }

    /// <summary>
    /// Asks a person to get back money that was refunded although the bank took the payment back.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="refunds">The refunds that were sent.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation.</param>
    public async Task ReportSentAsync(BankDebit debit, IReadOnlyList<Disbursement> refunds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debit);
        ArgumentNullException.ThrowIfNull(refunds);

        foreach (var refund in refunds)
        {
            await _issues.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.PaymentReturned,
                Message = S["The bank returned this payment after a refund of it was sent. The payer has the money twice. Stop the refund if its bank file was not sent yet, or ask for the money back."].Value,
                Error = debit.FailureReason,
                ReferenceType = debit.Source.Kind,
                ReferenceId = debit.Source.Id,
                ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
                ProviderReference = refund.ItemId,
                Amount = refund.Amount,
                Currency = refund.Currency,
            }, cancellationToken);
        }
    }

    // The money of one that was canceled or came back is with the business again.
    private static bool Counts(Disbursement refund)
        => refund.Status is DisbursementStatus.Pending or DisbursementStatus.Batched or DisbursementStatus.Submitted or DisbursementStatus.Settled;

    private static string KeyOf(string refundKey)
        => CheckoutBankDebitsConstants.RefundSourceKind + ":" + refundKey;

    private PaymentRefundResult ResultOf(Disbursement refund)
        => refund.Status switch
        {
            DisbursementStatus.Settled => PaymentRefundResult.Success(refund.ItemId, refund.Amount, refund.Currency, GatewayMode.Live),
            _ when Counts(refund) => PaymentRefundResult.Pending(refund.ItemId, GatewayMode.Live),
            _ => PaymentRefundResult.Failed("not_paid", string.IsNullOrWhiteSpace(refund.FailureReason) ? S["The refund was not paid."] : refund.FailureReason),
        };
}
