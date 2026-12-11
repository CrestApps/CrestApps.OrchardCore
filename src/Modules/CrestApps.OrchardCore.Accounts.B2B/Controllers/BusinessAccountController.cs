using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Accounts.B2B.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Accounts.B2B.Controllers;

/// <summary>
/// The Business account page of a buyer's storefront account: the account they buy for, its terms and locations, and its orders.
/// An admin sees every buyer's orders; a buyer sees their own.
/// </summary>
[Authorize]
public sealed class BusinessAccountController : Controller
{
    private readonly BusinessAccountPage _page;
    private readonly INotifier _notifier;
    private readonly IShapeFactory _shapeFactory;

    internal readonly IHtmlLocalizer H;

    public BusinessAccountController(
        BusinessAccountPage page,
        INotifier notifier,
        IShapeFactory shapeFactory,
        IHtmlLocalizer<BusinessAccountController> htmlLocalizer)
    {
        _page = page;
        _notifier = notifier;
        _shapeFactory = shapeFactory;
        H = htmlLocalizer;
    }

    [HttpGet("account/business", Name = "BusinessAccount")]
    public async Task<IActionResult> Index()
    {
        var page = await _page.BuildAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);

        if (page is null)
        {
            return NotFound();
        }

        return View(await _shapeFactory.CreateAsync<BusinessAccountViewModel>("BusinessAccount", model =>
        {
            model.Account = page.Account;
            model.Buyer = page.Buyer;
            model.Orders = page.Orders;
            model.Owed = page.Owed;
            model.Currency = page.Currency;
            model.Approvals = page.Approvals;
            model.SpentThisMonth = page.SpentThisMonth;
        }));
    }

    [HttpPost("account/business/approvals/{orderId}", Name = "BusinessAccountDecide")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(string orderId, bool approve, string note)
    {
        var (result, order) = await _page.DecideAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), orderId, approve, note, HttpContext.RequestAborted);

        if (result is BusinessOrderDecisionResult.NotAnAdmin or BusinessOrderDecisionResult.NotFound)
        {
            return NotFound();
        }

        if (result == BusinessOrderDecisionResult.Decided)
        {
            await _notifier.SuccessAsync(approve ? H["You approved order {0}. The buyer can pay it now.", order.OrderNumber] : H["You rejected order {0}.", order.OrderNumber]);
        }

        return RedirectToRoute("BusinessAccount");
    }
}
