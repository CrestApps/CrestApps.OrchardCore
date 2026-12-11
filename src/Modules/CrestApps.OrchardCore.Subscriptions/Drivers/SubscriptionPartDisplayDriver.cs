using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Displays and edits subscription pricing and billing settings on content items.
/// </summary>
public sealed class SubscriptionPartDisplayDriver : ContentPartDisplayDriver<SubscriptionPart>
{
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPartDisplayDriver"/> class.
    /// </summary>
    /// <param name="siteService">The site service the store's currency is read from, for a plan that names none.</param>
    /// <param name="clock">The clock used to decide which prices are still on offer.</param>
    /// <param name="stringLocalizer">The localizer used for editor labels and validation messages.</param>
    public SubscriptionPartDisplayDriver(
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<SubscriptionPartDisplayDriver> stringLocalizer)
    {
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Builds the subscription part display shapes for summary and detail views, including signup placement.
    /// </summary>
    /// <param name="part">The subscription part to display.</param>
    /// <param name="context">The content part display build context.</param>
    /// <returns>The display result that renders subscription details and signup content.</returns>
    public override Task<IDisplayResult> DisplayAsync(SubscriptionPart part, BuildPartDisplayContext context)
    {
        return CombineAsync(
            Initialize<DisplaySubscriptionViewModel>(GetDisplayShapeType(context), async model =>
            {
                var price = part.ContentItem.GetOrCreate<ProductPart>();
                var offered = GetOfferedPrices(part);
                var headline = offered.FirstOrDefault(candidate => candidate.IsDefault) ?? offered.FirstOrDefault();

                // The card shows what a visitor would pay if they clicked through without choosing, so a
                // plan that lists prices is summarized by its default rather than by the product part.
                model.Price = headline?.Amount ?? price?.Price ?? 0;
                model.Currency = headline is not null ? headline.Currency : price?.Currency;

                if (string.IsNullOrEmpty(model.Currency))
                {
                    model.Currency = await GetStoreCurrencyAsync();
                }

                model.DurationType = part.DurationType;
                model.BillingDuration = part.BillingDuration;
                model.SubscriptionDayDelay = part.SubscriptionDayDelay;
                model.InitialAmountDescription = part.InitialAmountDescription;
                model.InitialAmount = part.InitialAmount;
                model.BillingCycleLimit = part.BillingCycleLimit;
            }).Location("Summary", "Content")
            .Location("Detail", "Content"),

            Initialize<SubscriptionSignupViewModel>("SubscriptionSignup", async model =>
            {
                var offered = GetOfferedPrices(part);

                model.ContentItemId = part.ContentItem.ContentItemId;
                model.StoreCurrency = await GetStoreCurrencyAsync();
                model.Prices = offered;
                model.DefaultPrice = offered.FirstOrDefault(candidate => candidate.IsDefault) ?? offered.FirstOrDefault();
            })
            .Location("Summary", "Footer")

            // The product listing shows a product's "ProductAction" display on its card and on its page.
            .Location("ProductAction", "Actions")
        );
    }

    // A price without a currency of its own is in the store's currency.
    private async Task<string> GetStoreCurrencyAsync()
        => (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency;

    // Only prices that can be bought right now, so a withdrawn or not-yet-started price is never offered.
    private List<ProductPrice> GetOfferedPrices(SubscriptionPart part)
    {
        if (!part.ContentItem.TryGet<ProductPricePart>(out var pricing) || pricing.Prices is null)
        {
            return [];
        }

        var now = _clock.UtcNow;

        return [.. pricing.Prices.Where(price => price.IsAvailable(now))];
    }

    /// <summary>
    /// Builds the subscription part editor with billing duration, duration type, initial amount, and cycle options.
    /// </summary>
    /// <param name="part">The subscription part being edited.</param>
    /// <param name="context">The content part editor build context.</param>
    /// <returns>The display result that renders the subscription part editor.</returns>
    public override IDisplayResult Edit(SubscriptionPart part, BuildPartEditorContext context)
    {
        return Initialize<SubscriptionPartViewModel>(GetEditorShapeType(context), model =>
        {
            model.InitialAmount = part.InitialAmount;
            model.InitialAmountDescription = part.InitialAmountDescription;
            model.BillingDuration = Math.Max(part.BillingDuration, 1);
            model.DurationType = part.DurationType;
            model.BillingCycleLimit = part.BillingCycleLimit;
            model.SubscriptionDayDelay = part.SubscriptionDayDelay;
            model.TrialDays = part.TrialDays;
            model.DurationTypes =
            [
                new SelectListItem(S["Year"], nameof(DurationType.Year)),
                new SelectListItem(S["Month"], nameof(DurationType.Month)),
                new SelectListItem(S["Week"], nameof(DurationType.Week)),
                new SelectListItem(S["Day"], nameof(DurationType.Day)),
            ];
        });
    }

    /// <summary>
    /// Validates submitted subscription part settings and applies them to the content part.
    /// </summary>
    /// <param name="part">The subscription part being updated.</param>
    /// <param name="context">The content part editor update context.</param>
    /// <returns>The display result that renders the updated subscription part editor.</returns>
    public override async Task<IDisplayResult> UpdateAsync(SubscriptionPart part, UpdatePartEditorContext context)
    {
        var model = new SubscriptionPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        foreach (var (field, message) in SubscriptionBillingEditor.Validate(model, S))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        SubscriptionBillingEditor.Apply(part, model);

        return Edit(part, context);
    }
}
