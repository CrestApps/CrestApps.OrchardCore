using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Pays a balance from a bank account. The payment stays processing until the bank had time to return it, and every answer is
/// read from the bank debit, which exists once per payment attempt.
/// </summary>
internal sealed class BankDebitPaymentProvider :
    ICheckoutPaymentProvider,
    ICheckoutPaymentProviderAvailability,
    ICheckoutPaymentProviderDescription,
    ICheckoutPaymentMethodSetupProvider,
    ICheckoutPaymentRefundProvider
{
    private readonly IBankDebitService _debits;
    private readonly BankDebitPayments _payments;
    private readonly BankDebitRefunds _refunds;
    private readonly BankAuthorizationIssues _authorizationIssues;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _links;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitPaymentProvider"/> class.
    /// </summary>
    /// <param name="debits">Makes the bank debits.</param>
    /// <param name="payments">Turns a payment into the debit it asks for.</param>
    /// <param name="refunds">Sends money back.</param>
    /// <param name="authorizationIssues">Tells staff about an authorization to correct.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="httpContextAccessor">Says who pays.</param>
    /// <param name="links">Makes the address of the page that adds a bank account.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public BankDebitPaymentProvider(
        IBankDebitService debits,
        BankDebitPayments payments,
        BankDebitRefunds refunds,
        BankAuthorizationIssues authorizationIssues,
        IBankAccountManager bankAccounts,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator links,
        IClock clock,
        IStringLocalizer<BankDebitPaymentProvider> stringLocalizer)
    {
        _debits = debits;
        _payments = payments;
        _refunds = refunds;
        _authorizationIssues = authorizationIssues;
        _bankAccounts = bankAccounts;
        _httpContextAccessor = httpContextAccessor;
        _links = links;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Key => CheckoutBankDebitsConstants.ProviderKey;

    /// <inheritdoc />
    public string DisplayName => S["Bank account"];

    /// <inheritdoc />
    public string Description => S["Pay from a bank account you added. The payment takes several banking days to complete."];

    /// <inheritdoc />
    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        SupportsOneTimePayments = true,
        SupportsRefunds = true,
    };

    /// <inheritdoc />
    public async Task<bool> IsAvailableAsync(ICheckoutFlowSession session, CancellationToken cancellationToken = default)
        => session is CheckoutSession { SavePaymentMethod: false } checkout && await _payments.FindBalanceAsync(checkout, cancellationToken) is not null;

    /// <inheritdoc />
    public async Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;
        var isOffSession = CheckoutPaymentDataKeys.IsSet(context.ProviderData, CheckoutPaymentDataKeys.OffSession);

        // The debit of an earlier call that was not answered: it is this payment, whatever the call asks for now.
        if (await _debits.FindByKeyAsync(attempt.IdempotencyKey, cancellationToken) is { } earlier)
        {
            return Begun(context, earlier, isOffSession);
        }

        if (await _payments.FindBalanceAsync(context.Session, cancellationToken) is not { } transaction)
        {
            return Refuse(S["This can't be paid from a bank account."], isOffSession, PaymentFailureKinds.MethodInvalid);
        }

        var user = isOffSession ? null : _httpContextAccessor.HttpContext?.User;
        var owners = await _payments.GetOwnersAsync(transaction, cancellationToken);

        // A person pays only from the accounts of the parties they pay for. A charge without anyone there names a payment
        // method the server picked, and it still has to belong to who pays.
        var allowed = isOffSession ? owners : await _payments.GetOwnersForAsync(transaction, user, cancellationToken);
        var named = CheckoutPaymentDataKeys.GetValue(context.ProviderData, isOffSession ? CheckoutPaymentDataKeys.SavedPaymentMethodReference : CheckoutBankDebitsConstants.PaymentMethodDataKey);
        var method = named is null
            ? null
            : await _payments.FindMethodAsync(
                allowed,
                candidate => string.Equals(isOffSession ? candidate.PaymentMethod.PaymentMethodReference : candidate.ItemId, named, StringComparison.Ordinal),
                cancellationToken);

        if (method is null)
        {
            return Refuse(named is null ? S["Choose the bank account to pay from."] : S["That bank account can't be used for this payment."], isOffSession, PaymentFailureKinds.MethodInvalid);
        }

        // No final no, also without anyone there: the same account can be charged again once it is checked. The account itself
        // says so, because it can have changed while this feature was off.
        if (BankPaymentMethods.IsBeingChecked(await _bankAccounts.FindByIdAsync(method.PaymentMethod.PaymentMethodReference, cancellationToken)))
        {
            return PaymentBeginResult.Failure(S["The bank account is being checked again. It can be used once it is verified."]);
        }

        var request = await _payments.DescribeAsync(
            transaction,
            method,
            owners,
            attempt.ExpectedAmount + attempt.ExpectedTaxAmount,
            attempt.IdempotencyKey,
            user?.Identity?.Name,
            cancellationToken);
        var result = await _debits.CreateAsync(request, cancellationToken);

        if (result.Succeeded)
        {
            return Begun(context, result.Debit, isOffSession);
        }

        await _authorizationIssues.ReportAsync(request, result, cancellationToken);

        var error = result.Errors.Count > 0 ? string.Join(' ', result.Errors) : S["The bank payment could not be made."].Value;

        // Another call holds the same payment right now and may be making the debit.
        return result.IsBusy
            ? PaymentBeginResult.Unresolved(error)
            : Refuse(error, isOffSession, BankDebitPayments.KindOf(result.Failure));
    }

    /// <inheritdoc />
    public async Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        var attempt = context.Attempt;

        // No debit says nothing for sure: another server may be about to save it. The charge is repeated with the same key.
        if (await _debits.FindByKeyAsync(attempt.IdempotencyKey, cancellationToken) is not { } debit)
        {
            return new PaymentVerificationResult { Status = PaymentStatus.Unknown };
        }

        return debit.Status switch
        {
            BankDebitStatus.Cleared => new PaymentVerificationResult
            {
                Status = PaymentStatus.Succeeded,
                ReportsAuthoritativeAmount = true,
                TransactionId = debit.ItemId,
                Amount = debit.Amount - attempt.ExpectedTaxAmount,
                TaxAmount = attempt.ExpectedTaxAmount,
                TaxSnapshot = attempt.TaxSnapshot,
                Currency = debit.Currency,
                GatewayMode = GatewayMode.Live,
            },
            BankDebitStatus.Returned or BankDebitStatus.Canceled => new PaymentVerificationResult
            {
                Status = PaymentStatus.Failed,
                TransactionId = debit.ItemId,
                Currency = debit.Currency,
                GatewayMode = GatewayMode.Live,
                FailureKind = BankDebitPayments.KindOf(debit),
                FailureReason = ReasonOf(debit),
            },
            _ => new PaymentVerificationResult
            {
                Status = PaymentStatus.Processing,
                Currency = debit.Currency,
                GatewayMode = GatewayMode.Live,
            },
        };
    }

    /// <inheritdoc />
    public async Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Attempt);

        if (await _debits.FindByKeyAsync(context.Attempt.IdempotencyKey, cancellationToken) is not { } debit)
        {
            // A charge that was sent and not answered may be saving its debit right now.
            return context.Attempt.IsUnanswered ? PaymentCancelResult.Pending() : PaymentCancelResult.Success();
        }

        // Only a debit in no bank file surely takes nothing. This holds for every cancellation, VoidOnly or not.
        if (debit.Status == BankDebitStatus.Created && await _debits.CancelAsync(debit.ItemId, context.Reason ?? S["The payment was canceled."].Value, cancellationToken))
        {
            return PaymentCancelResult.Success();
        }

        debit = await _debits.FindByKeyAsync(context.Attempt.IdempotencyKey, cancellationToken);

        return debit?.Status is BankDebitStatus.Canceled or BankDebitStatus.Returned ? PaymentCancelResult.Success() : PaymentCancelResult.Pending();
    }

    /// <inheritdoc />
    public Task<PaymentRefundResult> RefundAsync(RefundPaymentContext context, CancellationToken cancellationToken = default)
        => _refunds.RefundAsync(context, cancellationToken);

    /// <inheritdoc />
    public Task<PaymentMethodSetupResult> BeginSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // An account is checked for days before it can pay, so it is added on its own page and becomes a payment method then.
        var httpContext = _httpContextAccessor.HttpContext;
        var url = httpContext is null || context.Owner.IsEmpty
            ? null
            : _links.GetPathByName(httpContext, CheckoutBankDebitsConstants.RouteNames.BankAccounts, new { kind = context.Owner.Kind, id = context.Owner.Id });

        return Task.FromResult(string.IsNullOrEmpty(url)
            ? PaymentMethodSetupResult.Failure(S["A bank account can't be added here."])
            : PaymentMethodSetupResult.Redirect(url));
    }

    /// <inheritdoc />
    public Task<PaymentMethodSetupResult> CompleteSetupAsync(PaymentMethodSetupContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(PaymentMethodSetupResult.Failure(S["A bank account becomes a payment method once it is verified; there is no setup to finish."]));

    private PaymentBeginResult Begun(BeginPaymentContext context, BankDebit debit, bool isOffSession)
    {
        if (debit.Status is BankDebitStatus.Returned or BankDebitStatus.Canceled)
        {
            var ended = PaymentBeginResult.Decline(ReasonOf(debit), debit.ItemId);

            ended.FailureKind = BankDebitPayments.KindOf(debit);

            return ended;
        }

        // From here on nobody has to do anything, and nothing else may charge the balance until the bank is done with it.
        context.Attempt.SettlingUtc ??= _clock.UtcNow;

        var result = PaymentBeginResult.Success(debit.ItemId);

        if (!isOffSession)
        {
            // The confirmation page belongs to a completed checkout, and this one completes days from now. The page the payer
            // came from shows the payment as processing.
            result.RedirectUrl = ReturnUrlOf(context);
        }

        return result;
    }

    // The checkout page opens it as it is, so an application path is made a real one here.
    private string ReturnUrlOf(BeginPaymentContext context)
    {
        var url = CheckoutReturnInfo.GetFrom(context.Session)?.ReturnUrl;

        return url?.StartsWith("~/", StringComparison.Ordinal) is true
            ? $"{_httpContextAccessor.HttpContext?.Request.PathBase}{url[1..]}"
            : url;
    }

    // What was refused before a debit was made took no money for sure. Without anyone there it is a final answer, so the
    // balance goes to the payer; a person can choose another account and try the same payment again.
    private static PaymentBeginResult Refuse(string error, bool isOffSession, string failureKind)
    {
        var result = isOffSession ? PaymentBeginResult.Decline(error) : PaymentBeginResult.Failure(error);

        result.FailureKind = failureKind;

        return result;
    }

    private string ReasonOf(BankDebit debit)
        => string.IsNullOrWhiteSpace(debit.FailureReason) ? S["The bank payment was not made."].Value : debit.FailureReason;
}
