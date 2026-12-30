using CrestApps.OrchardCore.Calendars;
using System.Globalization;
using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Fundraising.Services;
using CrestApps.OrchardCore.Fundraising.ViewModels;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Fundraising.Drivers;

/// <summary>
/// The Fundraising campaign part: its goal and amounts in the editor; on its page, progress toward the goal and the
/// donate form, whose fields post with Add to cart.
/// </summary>
internal sealed class FundraisingCampaignPartDisplayDriver : ContentPartDisplayDriver<FundraisingCampaignPart>
{
    private const string ProductActionDisplayType = "ProductAction";

    private readonly DonationService _donations;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly IShopperCurrency _shopperCurrency;

    internal readonly IStringLocalizer S;

    public FundraisingCampaignPartDisplayDriver(
        DonationService donations,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<FundraisingCampaignPartDisplayDriver> stringLocalizer,
        IClock clock,
        ILocalClock localClock,
        IShopperCurrency shopperCurrency)
    {
        _donations = donations;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
        _localClock = localClock;
        _shopperCurrency = shopperCurrency;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(FundraisingCampaignPart part, BuildPartDisplayContext context)
    {
        var progress = Initialize<CampaignProgressViewModel>("CampaignProgress", async model =>
        {
            model.Progress = await _donations.GetProgressAsync(part.ContentItem);
            model.Ended = part.EndsUtc < _clock.UtcNow;
        });

        if (context.DisplayType == ProductActionDisplayType)
        {
            // The form is on the campaign's own page.
            if (_httpContextAccessor.HttpContext?.Request.RouteValues["contentItemId"] is not string shown || shown != part.ContentItem.ContentItemId)
            {
                return null;
            }

            return Combine(
                progress.Location(ProductActionDisplayType, "Actions:3"),
                Initialize<DonateFormViewModel>("DonateForm", async model => await BuildFormAsync(part, model)).Location(ProductActionDisplayType, "Actions:4"));
        }

        return progress.Location("Summary", "Meta:5");
    }

    public override IDisplayResult Edit(FundraisingCampaignPart part, BuildPartEditorContext context)
        => Initialize<FundraisingCampaignPartViewModel>(GetEditorShapeType(context), async model =>
        {
            model.Goal = part.Goal == 0m ? null : part.Goal;
            model.Ends = part.EndsUtc is { } endsUtc
                ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(endsUtc, DateTimeKind.Utc))).DateTime
                : null;
            model.SuggestedAmounts = string.Join(", ", (part.SuggestedAmounts ?? []).Select(amount => amount.ToString(CultureInfo.InvariantCulture)));
            model.MinimumAmount = part.MinimumAmount;
            model.TaxDeductible = part.TaxDeductible;
            model.Currency = part.ContentItem.TryGet<ProductPart>(out var product) ? product.Currency : null;
        });

    public override async Task<IDisplayResult> UpdateAsync(FundraisingCampaignPart part, UpdatePartEditorContext context)
    {
        var model = new FundraisingCampaignPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A goal or least donation that can't be read is a model error from the binder, which keeps the part from being saved.
        var goal = model.Goal ?? 0m;
        var minimum = model.MinimumAmount ?? 0m;

        if (goal < 0m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Goal), S["Enter the goal as a number, such as 10000, or leave it empty for none."]);
        }

        if (minimum < 0m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MinimumAmount), S["Enter the least a donor can give, such as 5."]);
        }

        var amounts = new List<decimal>();

        foreach (var text in (model.SuggestedAmounts ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParse(text, out var amount) || amount <= 0m)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.SuggestedAmounts), S["Enter the suggested amounts as numbers separated by commas, such as 25, 50, 100."]);

                break;
            }

            amounts.Add(amount);
        }

        part.Goal = goal;
        part.MinimumAmount = Math.Max(0.01m, minimum == 0m ? 1m : minimum);
        part.SuggestedAmounts = [.. amounts.Distinct().Order().Take(6)];
        // Entered in the site's time zone.
        part.EndsUtc = model.Ends is { } ends ? await _localClock.ToUtcLenientAsync(ends) : null;
        part.TaxDeductible = model.TaxDeductible;

        return Edit(part, context);
    }

    private async ValueTask BuildFormAsync(FundraisingCampaignPart part, DonateFormViewModel model)
    {
        var item = part.ContentItem;
        var currency = item.TryGet<ProductPart>(out var product) ? product.Currency : null;
        var shown = (await _shopperCurrency.GetCurrencyAsync()) ?? currency;
        var amounts = new List<(decimal Amount, string Label)>();

        // The amounts are offered in the shopper's currency, rounded to whole units.
        foreach (var amount in part.SuggestedAmounts ?? [])
        {
            var converted = await _shopperCurrency.ConvertOrKeepAsync(amount, currency, shown, isPrice: false);
            var rounded = Math.Max(1m, Math.Round(converted, 0, MidpointRounding.AwayFromZero));

            amounts.Add((rounded, ProductPriceFormatter.Format(rounded, shown)));
        }

        model.FormId = "add-to-cart-" + item.ContentItemId;
        model.Amounts = [.. amounts.DistinctBy(entry => entry.Amount)];
        model.Currency = shown;
        model.Minimum = string.IsNullOrEmpty(currency)
            ? part.MinimumAmount
            : Money.Round(await _shopperCurrency.ConvertOrKeepAsync(part.MinimumAmount, currency, shown, isPrice: false), shown);
        model.TaxDeductible = part.TaxDeductible;
        model.Ended = part.EndsUtc < _clock.UtcNow;
    }

    private static bool TryParse(string value, out decimal amount)
    {
        amount = 0m;

        return string.IsNullOrWhiteSpace(value) || decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }
}

/// <summary>
/// Settings › Commerce › Fundraising: who receipts are from, and what they say.
/// </summary>
internal sealed class FundraisingSettingsDisplayDriver : SiteDisplayDriver<FundraisingSettings>
{
    private static readonly LocalizationSource _organizationSource = LocalizationSource.Create<FundraisingSettingsDisplayDriver>("Organization");
    private static readonly LocalizationSource _receiptsSource = LocalizationSource.Create<FundraisingSettingsDisplayDriver>("Receipts");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public FundraisingSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<FundraisingSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => FundraisingConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, FundraisingSettings settings, BuildEditorContext context)
    {
        return Combine(
            Initialize<FundraisingSettingsViewModel>("FundraisingSettings_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "1").Card(_organizationSource, "10"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, FundraisingPermissions.ManageFundraising))
                .OnGroup(SettingsGroupId),
            Initialize<FundraisingSettingsViewModel>("FundraisingSettingsReceipts_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "2").Card(_receiptsSource, "20"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, FundraisingPermissions.ManageFundraising))
                .OnGroup(SettingsGroupId));
    }

    private static void Fill(FundraisingSettingsViewModel model, FundraisingSettings settings)
    {
        model.OrganizationName = settings.OrganizationName;
        model.TaxId = settings.TaxId;
        model.ReceiptStatement = settings.ReceiptStatement;
        model.EmailReceipts = settings.EmailReceipts;
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, FundraisingSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, FundraisingPermissions.ManageFundraising))
        {
            return null;
        }

        var model = new FundraisingSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.OrganizationName = string.IsNullOrWhiteSpace(model.OrganizationName) ? null : model.OrganizationName.Trim();
        settings.TaxId = string.IsNullOrWhiteSpace(model.TaxId) ? null : model.TaxId.Trim();

        // Kept as an empty text: a null is left out when the settings are saved, so the default statement would come back.
        settings.ReceiptStatement = model.ReceiptStatement?.Trim() ?? string.Empty;
        settings.EmailReceipts = model.EmailReceipts;

        return Edit(site, settings, context);
    }
}
