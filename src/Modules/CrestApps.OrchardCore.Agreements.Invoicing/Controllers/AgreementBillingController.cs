using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Controllers;

/// <summary>
/// Bills an agreement from its editor.
/// </summary>
[Admin]
public sealed class AgreementBillingController : Controller
{
    private readonly IAgreementBillingService _billing;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingController"/> class.
    /// </summary>
    /// <param name="billing">The billing of agreements.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The localizer.</param>
    public AgreementBillingController(
        IAgreementBillingService billing,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<AgreementBillingController> htmlLocalizer)
    {
        _billing = billing;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Bills what an agreement has due now, rather than on the next hourly run.
    /// </summary>
    /// <param name="id">The agreement.</param>
    /// <returns>Back to the agreement.</returns>
    [HttpPost]
    [Admin("agreements/bill/{id}", "AgreementsBill")]
    public async Task<IActionResult> Run(string id)
        => await MayBillAsync() ? await ShowAsync(id, await _billing.SyncAsync(id, HttpContext.RequestAborted)) : Forbid();

    /// <summary>
    /// Bills again what a void invoice of an agreement asked for.
    /// </summary>
    /// <param name="id">The agreement.</param>
    /// <param name="invoiceId">The void invoice.</param>
    /// <returns>Back to the agreement.</returns>
    [HttpPost]
    [Admin("agreements/bill/{id}/again/{invoiceId}", "AgreementsBillAgain")]
    public async Task<IActionResult> BillAgain(string id, string invoiceId)
        => await MayBillAsync() ? await ShowAsync(id, await _billing.BillAgainAsync(id, invoiceId, HttpContext.RequestAborted)) : Forbid();

    private async Task<bool> MayBillAsync()
        => await _authorizationService.AuthorizeAsync(User, AgreementsPermissions.ManageAgreements)
            && await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.IssueInvoices);

    private async Task<IActionResult> ShowAsync(string id, AgreementBillingResult result)
    {
        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["{0}", string.Join(" ", result.Errors)]);
        }
        else if (result.InvoiceIds.Count == 0)
        {
            await _notifier.InformationAsync(H["Nothing new is due, so no invoice was made."]);
        }
        else
        {
            await _notifier.SuccessAsync(H.Plural(result.InvoiceIds.Count, "1 invoice was made.", "{0} invoices were made."));
        }

        return RedirectToAction("Edit", "Agreements", new { area = AgreementsConstants.Features.Agreements, id });
    }
}
