using System.Security.Claims;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Drivers;

/// <summary>
/// Shows the bank accounts a payer can choose in the payment step. It shows nobody the accounts of a party they don't pay for.
/// </summary>
internal sealed class BankDebitPaymentMethodDisplayDriver : DisplayDriver<CheckoutFlowPaymentMethod>
{
    private readonly BankDebitPayments _payments;
    private readonly BankPaymentMethods _methods;
    private readonly IBankDebitService _debits;
    private readonly BankAuthorizationIssues _authorizationIssues;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _links;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitPaymentMethodDisplayDriver"/> class.
    /// </summary>
    /// <param name="payments">Says whose bank accounts pay the balance.</param>
    /// <param name="methods">The payment methods that stand for bank accounts.</param>
    /// <param name="debits">Says whether an account can be debited.</param>
    /// <param name="authorizationIssues">Tells staff about an authorization to correct.</param>
    /// <param name="httpContextAccessor">Says who pays.</param>
    /// <param name="links">Makes the addresses of the bank account pages.</param>
    public BankDebitPaymentMethodDisplayDriver(
        BankDebitPayments payments,
        BankPaymentMethods methods,
        IBankDebitService debits,
        BankAuthorizationIssues authorizationIssues,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator links)
    {
        _payments = payments;
        _methods = methods;
        _debits = debits;
        _authorizationIssues = authorizationIssues;
        _httpContextAccessor = httpContextAccessor;
        _links = links;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(CheckoutFlowPaymentMethod method, BuildEditorContext context)
        => Initialize<BankDebitPaymentMethodViewModel>("BankDebitPaymentMethod", model => PopulateAsync(model, method.Flow?.Session as CheckoutSession))
            .Location("Content")
            .OnGroup(CheckoutBankDebitsConstants.ProviderKey);

    private async ValueTask PopulateAsync(BankDebitPaymentMethodViewModel model, CheckoutSession session)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        model.IsSignedIn = httpContext?.User.Identity?.IsAuthenticated == true;

        if (!model.IsSignedIn ||
            await _payments.FindBalanceAsync(session, httpContext.RequestAborted) is not { } transaction ||
            await _payments.GetOwnersForAsync(transaction, httpContext.User, httpContext.RequestAborted) is not { Count: > 0 } owners)
        {
            return;
        }

        model.CanPay = true;
        model.ManageUrl = _links.GetPathByName(httpContext, CheckoutBankDebitsConstants.RouteNames.BankAccounts, new { kind = owners[0].Kind, id = owners[0].Id });

        var amount = session.TryGet<CheckoutInvoice>(out var invoice) ? invoice.InitialPaymentAmount ?? invoice.AmountDue : transaction.OutstandingAmount;
        var allOwners = await _payments.GetOwnersAsync(transaction, httpContext.RequestAborted);
        var accounts = new List<BankPaymentOption>();

        foreach (var owner in owners)
        {
            foreach (var method in await _methods.ListAsync(owner, httpContext.RequestAborted))
            {
                var request = await _payments.DescribeAsync(
                    transaction,
                    method,
                    allOwners,
                    amount,
                    "check:" + session.SessionId,
                    httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier),
                    httpContext.RequestAborted);
                var check = await _debits.CheckAsync(request, httpContext.RequestAborted);
                var problem = check.Errors.Count == 0 ? null : string.Join(' ', check.Errors);

                // The account can't be chosen, so this is the only moment staff can hear of it.
                await _authorizationIssues.ReportAsync(request, check, httpContext.RequestAborted);

                accounts.Add(new BankPaymentOption(
                    method.ItemId,
                    method.PaymentMethod.Describe(),
                    problem,
                    problem is null || check.Failure != BankDebitFailure.AuthorizationRevoked
                        ? null
                        : _links.GetPathByName(httpContext, CheckoutBankDebitsConstants.RouteNames.Authorize, new
                        {
                            kind = owner.Kind,
                            id = owner.Id,
                            accountId = method.PaymentMethod.PaymentMethodReference,
                            transactionId = transaction.ItemId,
                        })));
            }
        }

        model.Accounts = accounts;
    }
}
