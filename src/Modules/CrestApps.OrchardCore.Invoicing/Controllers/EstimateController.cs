using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Invoicing.Controllers;

/// <summary>
/// The public page of an estimate, opened by its signed link: the customer reads it, downloads its PDF, and accepts or
/// declines it while it is valid, choosing its optional lines and signing with a typed name. No sign-in is needed. The page
/// is built from <see cref="EstimatePublicCopy"/>, so no cost, margin or staff note reaches it.
/// </summary>
[Feature(InvoicingConstants.Features.Estimates)]
[RateLimitGroup(InvoicingConstants.EstimatePublicRateLimitGroup)]
public sealed class EstimateController : Controller
{
    private readonly EstimateShareLinkService _links;
    private readonly IEstimateStore _estimates;
    private readonly IEstimateCommandService _commands;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public EstimateController(
        EstimateShareLinkService links,
        IEstimateStore estimates,
        IEstimateCommandService commands,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<EstimateController> htmlLocalizer)
    {
        _links = links;
        _estimates = estimates;
        _commands = commands;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the estimate a link names.
    /// </summary>
    public async Task<IActionResult> Show(string token, [FromServices] IInvoiceDocumentBuilder builder)
    {
        var stored = await FindAsync(token);

        if (stored is null)
        {
            return View("Invalid");
        }

        var estimate = EstimatePublicCopy.ForCustomer(stored);
        var today = await GetTodayAsync();
        var expired = estimate.Status == EstimateStatus.Expired || estimate.Status == EstimateStatus.Sent && estimate.ExpiryDate is { } expiry && expiry < today;

        return View(new EstimatePublicViewModel
        {
            Estimate = estimate,
            Document = await builder.BuildAsync(estimate, HttpContext.RequestAborted),
            Token = token,
            PdfUrl = Url.RouteUrl(InvoicingConstants.RouteNames.EstimateView + "Pdf", new { token }),
            CanAnswer = estimate.Status == EstimateStatus.Sent && !expired,
            IsExpired = expired,
        });
    }

    /// <summary>
    /// Downloads the PDF of the estimate a link names.
    /// </summary>
    public async Task<IActionResult> Pdf(string token, [FromServices] IInvoicePdfService pdfService)
    {
        var estimate = await FindAsync(token);

        if (estimate is null)
        {
            return NotFound();
        }

        var pdf = await pdfService.GetAsync(EstimatePublicCopy.ForCustomer(estimate), HttpContext.RequestAborted);

        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>
    /// Records the optional lines and sections the customer chose, and shows the estimate with its totals for them.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Choose(string token, string[] selected)
    {
        var estimate = await FindAsync(token);

        if (estimate is null)
        {
            return NotFound();
        }

        var result = await _commands.ChooseOptionsAsync(estimate.ItemId, selected ?? [], await GetTodayAsync(), HttpContext.RequestAborted);

        await NotifyAsync(result, H["The totals are worked out for the options you chose."]);

        return RedirectToRoute(InvoicingConstants.RouteNames.EstimateView, new { token });
    }

    /// <summary>
    /// Accepts the estimate with the options the customer chose, signed with the name they typed.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Accept(string token, string name, bool agree, string[] selected)
    {
        var estimate = await FindAsync(token);

        if (estimate is null)
        {
            return NotFound();
        }

        if (!agree)
        {
            await _notifier.WarningAsync(H["Tick the box to agree to the estimate and its terms, then accept it."]);

            return RedirectToRoute(InvoicingConstants.RouteNames.EstimateView, new { token });
        }

        // Only an estimate with options sends the customer's choice; one without keeps its lines as they are.
        var hasOptions = estimate.Lines.Any(line => line.EstimateOptions?.Optional == true);
        var result = await _commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Name = name,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null,
            Today = await GetTodayAsync(),
            SelectedOptionIds = hasOptions ? selected ?? [] : null,
        }, HttpContext.RequestAborted);

        // An estimate that stands for something paid through its own checkout, such as an order's quote, is paid there.
        if (result.Succeeded && result.Estimate is { } accepted)
        {
            foreach (var provider in HttpContext.RequestServices.GetServices<IEstimatePayLinkProvider>())
            {
                if (await provider.GetPayUrlAsync(accepted, HttpContext.RequestAborted) is { Length: > 0 } payUrl)
                {
                    return Redirect(payUrl);
                }
            }
        }

        await NotifyAsync(result, H["Thank you: you accepted the estimate. We'll be in touch."]);

        return RedirectToRoute(InvoicingConstants.RouteNames.EstimateView, new { token });
    }

    /// <summary>
    /// Declines the estimate, with the reason the customer gave, if any.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(string token, string reason)
    {
        var estimate = await FindAsync(token);

        if (estimate is null)
        {
            return NotFound();
        }

        var result = await _commands.DeclineAsync(estimate.ItemId, reason, HttpContext.RequestAborted);

        await NotifyAsync(result, H["You declined the estimate. Thank you for letting us know."]);

        return RedirectToRoute(InvoicingConstants.RouteNames.EstimateView, new { token });
    }

    private async Task NotifyAsync(EstimateCommandResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(success);

            return;
        }

        foreach (var error in result.Errors)
        {
            await _notifier.WarningAsync(new LocalizedHtmlString(error, HtmlEncoder.Default.Encode(error)));
        }
    }

    private async Task<Estimate> FindAsync(string token)
    {
        var id = _links.GetEstimateId(token);

        // A draft has no public page.
        return string.IsNullOrEmpty(id) || await _estimates.FindByIdAsync(id, HttpContext.RequestAborted) is not { } estimate || estimate.Status == EstimateStatus.Draft
            ? null
            : estimate;
    }

    private async Task<DateOnly> GetTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}
