using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// The <b>Quotes</b> card of an opportunity's editor: its estimates with their status and amounts, the amounts of its
/// primary quote, and <b>Create Quote</b>. Shown to people who may view invoices.
/// </summary>
internal sealed class OpportunityQuotesDisplayDriver : ContentPartDisplayDriver<OpportunityPart>
{
    private static readonly LocalizationSource _quotesSource = LocalizationSource.Create<OpportunityQuotesDisplayDriver>("Quotes");

    private readonly OpportunityQuoteService _quotes;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public OpportunityQuotesDisplayDriver(
        OpportunityQuoteService quotes,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<OpportunityQuotesDisplayDriver> stringLocalizer)
    {
        _quotes = quotes;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(OpportunityPart part, BuildPartEditorContext context)
    {
        if (context.IsNew || string.IsNullOrEmpty(part.ContentItem?.ContentItemId))
        {
            return null;
        }

        return Initialize<OpportunityQuotesViewModel>("OpportunityQuotes_Edit", async model =>
        {
            var user = _httpContextAccessor.HttpContext?.User;

            model.OpportunityId = part.ContentItem.ContentItemId;
            model.Quotes = await _quotes.ListQuotesAsync(part.ContentItem.ContentItemId);
            model.PrimaryQuoteId = part.PrimaryQuoteId;
            model.OneTimeAmount = part.OneTimeAmount;
            model.RecurringAmount = part.RecurringAmount;
            model.Currency = part.QuoteCurrency;
            model.CanCreate = await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates);
        })
        .Location(l => l.Zone("Parts", "20").Card(_quotesSource, "20"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ViewEstimates));
    }
}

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

/// <summary>
/// Links opportunities and estimates when Invoicing Estimates is on (plan M04 item 4).
/// </summary>
[Feature(OmnichannelConstants.Features.Crm)]
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class OpportunityQuotesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<OpportunityQuoteService>();
        services.AddScoped<IEstimateObserver, OpportunityQuoteObserver>();
        services.AddScoped<CrestApps.Core.Services.ICatalogEntryHandler<Estimate>, OpportunityQuoteHandler>();
        services.AddContentPart<OpportunityPart>().UseDisplayDriver<OpportunityQuotesDisplayDriver>();
    }
}
