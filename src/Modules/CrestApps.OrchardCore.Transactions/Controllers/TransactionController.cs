using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.Transactions.Controllers;

/// <summary>
/// Provides the customer statement of their own transactions and the online settlement entry point.
/// </summary>
[Admin]
[CustomerAdminPage]
public sealed class TransactionController : Controller
{
    private const string _optionsSearch = "Options.Search";
    private const string _optionsStatus = "Options.Status";

    private readonly ITransactionManager _transactionManager;
    private readonly ITransactionVisibilityService _visibility;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionController"/> class.
    /// </summary>
    /// <param name="transactionManager">The transaction manager.</param>
    /// <param name="visibility">The rule of which transactions a user may see: their own and those of the parties they act for.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier used to surface confirmation messages.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TransactionController(
        ITransactionManager transactionManager,
        ITransactionVisibilityService visibility,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<TransactionController> htmlLocalizer,
        IStringLocalizer<TransactionController> stringLocalizer)
    {
        _transactionManager = transactionManager;
        _visibility = visibility;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Displays the current customer's transactions.
    /// </summary>
    /// <param name="options">The filter options.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("my-transactions", TransactionsConstants.RouteNames.AdminStatement)]
    public async Task<IActionResult> Index(
        MyTransactionsOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TransactionsPermissions.ViewOwnTransactions))
        {
            return Forbid();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);

        // Their own transactions and those owed by the parties they act for, such as their account.
        var query = await _visibility.CreateQueryAsync(userId);
        query.Search = options.Search;

        options.Status.ApplyTo(query);

        var result = await _transactionManager.PageAsync(pager.Page, pager.PageSize, query);

        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeData.Values.TryAdd(_optionsSearch, options.Search);
        }

        if (options.Status != TransactionStatusFilter.All)
        {
            routeData.Values.TryAdd(_optionsStatus, options.Status);
        }

        options.Statuses = TransactionStatusFilterExtensions.BuildFilterItems(options.Status, S);

        // The status filter renders at the end of the list's toolbar.
        var filters = await shapeFactory.CreateAsync("MyTransactionsListFilters", Arguments.From(new
        {
            Options = options,
        }));

        var model = new MyTransactionsViewModel
        {
            Options = options,
            List = new AdminListContext<CustomerTransaction>
            {
                Source = result.Entries.Select(transaction => new CustomerTransaction(transaction)).ToArray(),
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, result.Count, routeData),
            },
        };

        return View(model);
    }

    /// <summary>
    /// Preserves the statement filter when the toolbar is submitted.
    /// </summary>
    /// <param name="options">The filter options.</param>
    /// <param name="pagerParameters">The page size to keep while filtering.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("my-transactions", TransactionsConstants.RouteNames.AdminStatement)]
    public async Task<IActionResult> IndexFilterPost(MyTransactionsOptions options, PagerParameters pagerParameters)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TransactionsPermissions.ViewOwnTransactions))
        {
            return Forbid();
        }

        var routeValues = new RouteValueDictionary();

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeValues.TryAdd(_optionsSearch, options.Search);
        }

        if (options.Status != TransactionStatusFilter.All)
        {
            routeValues.TryAdd(_optionsStatus, options.Status);
        }

        if (pagerParameters.PageSize.HasValue)
        {
            routeValues.TryAdd("pageSize", pagerParameters.PageSize.Value);
        }

        return RedirectToAction(nameof(Index), routeValues);
    }

    /// <summary>
    /// Displays one of the current customer's transactions.
    /// </summary>
    /// <param name="itemId">The transaction identifier.</param>
    public async Task<IActionResult> Detail(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TransactionsPermissions.ViewOwnTransactions))
        {
            return Forbid();
        }

        var transaction = await GetOwnedTransactionAsync(itemId);

        if (transaction is null)
        {
            return NotFound();
        }

        var model = new TransactionDetailViewModel
        {
            Transaction = transaction,
            CanManage = false,
            ShowReceipts = HttpContext.RequestServices.GetService<ITransactionReceiptBuilder>() is not null,
        };

        return View(model);
    }

    /// <summary>
    /// Starts an online settlement checkout for one of the current customer's outstanding transactions.
    /// </summary>
    /// <param name="itemId">The transaction identifier.</param>
    [HttpPost]
    public async Task<IActionResult> Pay(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, TransactionsPermissions.ViewOwnTransactions))
        {
            return Forbid();
        }

        var transaction = await GetOwnedTransactionAsync(itemId);

        if (transaction is null)
        {
            return NotFound();
        }

        if (transaction.OutstandingAmount <= 0m)
        {
            await _notifier.InformationAsync(H["This transaction has already been paid."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        if (!TransactionStateMachine.CanRecordPayment(transaction))
        {
            await _notifier.InformationAsync(H["This transaction can no longer be paid."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        // The Checkout feature is optional, so the engine is resolved rather than injected: a tenant that has
        // not enabled it still gets a working statement, just without the online payment option.
        var engine = HttpContext.RequestServices.GetService<ICheckoutEngine>();

        if (engine is null)
        {
            await _notifier.WarningAsync(H["Online settlement is not available. Enable the 'Checkout' feature and a payment provider to pay online, or contact the site administrator."]);

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        CheckoutSession session;

        try
        {
            session = await engine.StartAsync(new StartCheckoutRequest
            {
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = transaction.ItemId,
            });
        }
        catch (CheckoutRejectedException ex)
        {
            // Such as a payment of the same balance that is still being processed.
            foreach (var error in ex.Errors)
            {
                await _notifier.WarningAsync(new LocalizedHtmlString(error, HtmlEncoder.Default.Encode(error)));
            }

            return RedirectToAction(nameof(Detail), new { itemId });
        }

        // Send the customer straight into the checkout rather than back to the statement. The settlement
        // handler has already contributed the outstanding balance as this checkout's billing item, so the
        // payment step is ready for them.
        return RedirectToRoute(CheckoutConstants.RouteNames.Step, new
        {
            sessionId = session.SessionId,
            step = session.CurrentStep,
        });
    }

    private async Task<Transaction> GetOwnedTransactionAsync(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return null;
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var transaction = await _transactionManager.FindByIdAsync(itemId);

        if (transaction is null || !await _visibility.CanViewAsync(transaction, userId))
        {
            return null;
        }

        return transaction;
    }
}
