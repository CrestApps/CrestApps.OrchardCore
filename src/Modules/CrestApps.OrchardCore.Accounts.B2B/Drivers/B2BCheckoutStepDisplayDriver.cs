using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Accounts.B2B.Drivers;

/// <summary>
/// The Business account step of the checkout of an account's order: who the order is for, its purchase order number and
/// the approval it needs.
/// </summary>
internal sealed class B2BCheckoutStepDisplayDriver : CheckoutFlowDisplayDriver
{
    private readonly B2BCheckoutStepService _step;
    private readonly ICheckoutPaymentHoldService _holds;

    public B2BCheckoutStepDisplayDriver(B2BCheckoutStepService step, ICheckoutPaymentHoldService holds)
    {
        _step = step;
        _holds = holds;
    }

    protected override string StepKey
        => B2BCheckoutStepService.StepKey;

    protected override async Task<IDisplayResult> EditStepAsync(CheckoutFlow flow, BuildEditorContext context)
    {
        if (await _step.GetB2BAccountAsync(flow.Session) is not { } account)
        {
            return null;
        }

        var (order, reason) = await _step.GetApprovalAsync(flow.Session);

        return Initialize<B2BCheckoutStepViewModel>("B2BCheckoutStep", model =>
        {
            model.AccountName = account.Name;
            model.IsPaidByABuyer = B2BCheckoutStepService.IsPaidByABuyer(account, flow.Session);
            model.IsOwnOrder = B2BCheckoutStepService.IsOwnOrder(order, flow.Session);
            model.IsRequired = model.IsPaidByABuyer && account.Terms?.RequirePurchaseOrder == true;
            model.PurchaseOrderNumber ??= B2BCheckoutStepService.GetPurchaseOrderNumber(flow.Session);
            model.GivenPurchaseOrderNumber = !model.IsPaidByABuyer && B2BCheckoutStepService.IsGivenByBuyer(order, account, flow.Session) ? B2BAccountService.GetPurchaseOrderNumber(order, account) : null;
            model.ApprovalReason = reason;
            model.Approval = B2BAccountService.GetApproval(order, account);
            model.CanceledMessage = reason is not null && order.Status == OrderStatus.Canceled ? _step.DescribeCanceled(order) : null;
        }).Location("Content:5");
    }

    protected override async Task<IDisplayResult> UpdateStepAsync(CheckoutFlow flow, UpdateEditorContext context)
    {
        if (await _step.GetB2BAccountAsync(flow.Session) is null)
        {
            return null;
        }

        var model = new B2BCheckoutStepViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix, value => value.PurchaseOrderNumber, value => value.RequestApproval);

        foreach (var (field, problem) in await _step.SaveAsync(flow.Session, model.PurchaseOrderNumber, model.RequestApproval, _holds))
        {
            context.Updater.ModelState.AddModelError(Prefix, field == "approval" ? nameof(model.RequestApproval) : nameof(model.PurchaseOrderNumber), problem);
        }

        return await EditStepAsync(flow, context);
    }
}

public class B2BCheckoutStepViewModel
{
    public string PurchaseOrderNumber { get; set; }

    public string AccountName { get; set; }

    /// <summary>
    /// Gets or sets whether the payer buys for the account, rather than a guest or someone else with the order's pay link.
    /// </summary>
    public bool IsPaidByABuyer { get; set; }

    /// <summary>
    /// Gets or sets whether the payer placed the order, and so finds it among their orders.
    /// </summary>
    public bool IsOwnOrder { get; set; }

    /// <summary>
    /// Gets or sets the purchase order number the order's buyer gave it, which someone else who pays the order sees and can't
    /// change, or none.
    /// </summary>
    public string GivenPurchaseOrderNumber { get; set; }

    public bool IsRequired { get; set; }

    /// <summary>
    /// Gets or sets whether the buyer asks an account admin to approve the order.
    /// </summary>
    public bool RequestApproval { get; set; }

    /// <summary>
    /// Gets or sets why the order needs approval it doesn't have, or none.
    /// </summary>
    public string ApprovalReason { get; set; }

    public OrderApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets what to tell the payer of an order that was canceled, such as when a newer one replaced it, and that would
    /// need an approval, which nobody can give any more, or none.
    /// </summary>
    public string CanceledMessage { get; set; }
}
