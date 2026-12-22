using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// The <b>Quotes</b> card of an opportunity's editor: its estimates with their status and amounts, the amounts of its
/// primary quote, and <b>Create quote</b>. Shown to people who may view invoices.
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
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ViewInvoices));
    }
}
