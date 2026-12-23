using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// Creates a quote from an opportunity: a draft estimate billed to the opportunity's account and linked to it, opened in
/// the estimate editor.
/// </summary>
[Admin("opportunities/{opportunityId}/quotes/{action}", "OpportunityQuotes{action}")]
[Feature(OmnichannelConstants.Features.Crm)]
public sealed class OpportunityQuotesController : Controller
{
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpportunityQuotesController"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public OpportunityQuotesController(
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<OpportunityQuotesController> htmlLocalizer)
    {
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Creates the draft quote and opens it.
    /// </summary>
    /// <param name="opportunityId">The opportunity's content item id.</param>
    [HttpPost]
    public async Task<IActionResult> Create(string opportunityId)
    {
        // The quotes of opportunities are there only when Invoicing Estimates is on.
        if (HttpContext.RequestServices.GetService<OpportunityQuoteService>() is not { } quotes)
        {
            return NotFound();
        }

        if (string.IsNullOrEmpty(opportunityId) || await _contentManager.GetAsync(opportunityId, VersionOptions.Latest) is not { } opportunity || !opportunity.Has<OpportunityPart>())
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, InvoicingPermissions.ManageEstimates) ||
            !await _authorizationService.AuthorizeAsync(User, CommonPermissions.EditContent, opportunity))
        {
            return Forbid();
        }

        var estimate = await quotes.CreateQuoteAsync(opportunity, HttpContext.RequestAborted);

        await _notifier.SuccessAsync(H["A draft quote was made for the opportunity. Add its lines and send it."]);

        return RedirectToAction("Edit", "EstimatesAdmin", new { area = InvoicingConstants.Features.Area, itemId = estimate.ItemId });
    }
}
