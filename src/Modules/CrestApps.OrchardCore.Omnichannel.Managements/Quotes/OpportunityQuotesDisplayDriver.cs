using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// The amounts of an opportunity's primary quote in lists, and the <b>Quotes</b> card of its editor: its estimates with
/// their status and amounts, and <b>Create quote</b>. Both are shown to people who may view estimates.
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

    public override IDisplayResult Display(OpportunityPart part, BuildPartDisplayContext context)
    {
        if (part.OneTimeAmount is not > 0m && part.RecurringAmount is not > 0m)
        {
            return null;
        }

        return Initialize<OpportunityQuotesViewModel>("OpportunityQuotes_SummaryAdmin", model =>
        {
            model.OneTimeAmount = part.OneTimeAmount;
            model.RecurringAmount = part.RecurringAmount;
            model.Currency = part.QuoteCurrency;
        })
        .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
        .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:16")
        .RenderWhen(CanViewQuotesAsync);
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

            // Read from the quotes: a draft of the opportunity keeps the amounts it was started with.
            var primary = OpportunityQuoteService.PrimaryOf(model.Quotes);

            model.PrimaryQuoteId = primary?.ItemId;
            model.OneTimeAmount = primary?.Totals?.Total;
            model.RecurringAmount = primary?.MonthlyRecurringTotal;
            model.Currency = primary?.Currency;
            model.CanCreate = await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates);
        })
        .Location(l => l.Zone("Parts", "20").Card(_quotesSource, "20"))
        .RenderWhen(CanViewQuotesAsync);
    }

    private Task<bool> CanViewQuotesAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ViewEstimates);
}
