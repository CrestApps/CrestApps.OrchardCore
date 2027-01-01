using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions.ViewModels;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.RateLimits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Transactions.Controllers;

/// <summary>
/// The page a signed pay link opens. It lets the owner of one transaction pay it without signing in, which is what a
/// customer created by an administrator (with no password) or a guest needs to pay an invoice. The link is the only
/// key: it names one transaction, cannot be altered, and expires, and the page shows nothing beyond that transaction.
/// </summary>
public sealed class TransactionPayController : Controller
{
    private readonly ITransactionPayLinkService _payLinks;
    private readonly ITransactionManager _transactionManager;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionPayController"/> class.
    /// </summary>
    /// <param name="payLinks">The service that reads the signed pay links.</param>
    /// <param name="transactionManager">The transaction manager.</param>
    /// <param name="shapeFactory">The shape factory that builds the page a theme can override.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TransactionPayController(
        ITransactionPayLinkService payLinks,
        ITransactionManager transactionManager,
        IShapeFactory shapeFactory,
        IStringLocalizer<TransactionPayController> stringLocalizer)
    {
        _payLinks = payLinks;
        _transactionManager = transactionManager;
        _shapeFactory = shapeFactory;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the transaction a pay link names, with its invoice and a way to pay it.
    /// </summary>
    /// <param name="token">The signed token from the link.</param>
    [HttpGet("transactions/pay/{token}", Name = TransactionsConstants.RouteNames.Pay)]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Checkout)]
    public async Task<IActionResult> Index(string token, bool tooSmall = false)
    {
        var transaction = await FindAsync(token);

        if (transaction is null)
        {
            return View("Invalid", await _shapeFactory.CreateAsync("TransactionPayInvalid"));
        }

        // Paid through a page of its own, such as the checkout of the order an invoice bills: the payer goes there.
        if (IsPayable(transaction) &&
            await TransactionPayUrls.GetOwnPayUrlAsync(HttpContext.RequestServices, transaction, HttpContext.RequestAborted) is { } own)
        {
            return Redirect(own);
        }

        return await PageAsync(token, transaction, model => model.AmountTooSmall = tooSmall);
    }

    /// <summary>
    /// Starts the checkout that pays the transaction a pay link names.
    /// </summary>
    /// <param name="token">The signed token from the link.</param>
    /// <param name="limiter">The attempt limiter.</param>
    /// <param name="amount">The part of the balance to pay, or <see langword="null"/> for all of it.</param>
    [HttpPost("transactions/pay/{token}")]
    [RateLimitGroup(CheckoutConstants.RateLimitGroups.Start)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(string token, [FromServices] IAttemptLimiter limiter, decimal? amount = null)
    {
        var transaction = await FindAsync(token);

        if (transaction is null)
        {
            return View("Invalid", await _shapeFactory.CreateAsync("TransactionPayInvalid"));
        }

        var engine = HttpContext.RequestServices.GetService<ICheckoutEngine>();

        // The page says so when a payment of the same balance is still being processed.
        if (!IsPayable(transaction) || engine is null ||
            await HttpContext.RequestServices.GetRequiredService<IPaymentsInFlight>().FindAsync(transaction.ItemId, HttpContext.RequestAborted) is not null ||
            await TransactionPayUrls.GetOwnPayUrlAsync(HttpContext.RequestServices, transaction, HttpContext.RequestAborted) is not null)
        {
            return RedirectToRoute(TransactionsConstants.RouteNames.Pay, new { token });
        }

        // A part payment below the smallest one accepted goes back to the page, which says what the smallest is.
        if (!TransactionStateMachine.TryGetPaymentAmount(transaction, amount, out var amountToPay))
        {
            return RedirectToRoute(TransactionsConstants.RouteNames.Pay, new { token, tooSmall = true });
        }

        // Every post starts a checkout, so it is held to the store's limit on checkouts started per client.
        if (await limiter.AcquireForShopperAsync(CheckoutConstants.AttemptPolicies.CheckoutStartNetwork, HttpContext, signedInByUser: true, HttpContext.RequestAborted) is { Allowed: false } refused)
        {
            ThrottlingServiceCollectionExtensions.SetTooManyRequests(HttpContext, refused.RetryAfter);

            return await PageAsync(token, transaction, model =>
            {
                model.MinutesToWait = ThrottlingServiceCollectionExtensions.GetMinutesToWait(refused.RetryAfter);
                model.Amount = amount;
            });
        }

        // The checkout belongs to whoever opened the link, a guest browser included; the settlement handler applies
        // what it collects to this transaction, whoever paid.
        var session = await engine.StartAsync(new StartCheckoutRequest
        {
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,

            // Only a part payment names an amount; paying everything charges whatever is owed when the payment begins.
            Amount = amountToPay < transaction.OutstandingAmount ? amountToPay : null,

            // The customer came from this page, so the checkout brings them back to it: after paying, where it
            // shows the payment as received, or when they decide not to pay after all.
            ReturnUrl = Url.RouteUrl(TransactionsConstants.RouteNames.Pay, new { token }),
            ReturnText = S["Back to the payment page"],
            Title = S["Payment received"],
        });

        return RedirectToRoute(CheckoutConstants.RouteNames.Step, new
        {
            sessionId = session.SessionId,
            step = session.CurrentStep,
        });
    }

    private async Task<ViewResult> PageAsync(string token, Transaction transaction, Action<TransactionPayViewModel> configure)
    {
        var invoiceBuilder = HttpContext.RequestServices.GetService<ITransactionInvoiceBuilder>();

        var invoice = invoiceBuilder is null ? null : await invoiceBuilder.BuildAsync(transaction, HttpContext.RequestAborted);
        var canPay = IsPayable(transaction) && HttpContext.RequestServices.GetService<ICheckoutEngine>() is not null;

        // The page's content is the TransactionPay shape, so a theme can override it.
        return View(nameof(Index), await _shapeFactory.CreateAsync<TransactionPayViewModel>("TransactionPay", model =>
        {
            model.Token = token;
            model.Transaction = transaction;
            model.Invoice = invoice;
            model.CanPay = canPay;
            configure(model);
        }));
    }

    private async Task<Transaction> FindAsync(string token)
    {
        var transactionId = _payLinks.GetTransactionId(token);

        return string.IsNullOrEmpty(transactionId) ? null : await _transactionManager.FindByIdAsync(transactionId);
    }

    private static bool IsPayable(Transaction transaction)
        => TransactionStateMachine.CanRecordPayment(transaction);
}
