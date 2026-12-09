using System.Globalization;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using CrestApps.OrchardCore.Markets.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Markets.Drivers;

/// <summary>
/// Builds and binds the editor of a market, whose fields are grouped in cards by their placement. The market's rules
/// (<see cref="MarketRules"/>) are checked here, so the admin page and the AI record tools refuse the same values.
/// </summary>
internal sealed class MarketEditDisplayDriver : DisplayDriver<Market>
{
    private readonly MarketRules _rules;
    private readonly IShopperCurrency _shopperCurrency;
    private readonly ILocalizationService _localizationService;

    internal readonly IStringLocalizer S;

    public MarketEditDisplayDriver(
        MarketRules rules,
        IShopperCurrency shopperCurrency,
        ILocalizationService localizationService,
        IStringLocalizer<MarketEditDisplayDriver> stringLocalizer)
    {
        _rules = rules;
        _shopperCurrency = shopperCurrency;
        _localizationService = localizationService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Market market, BuildEditorContext context)
    {
        return Combine(
            Initialize<MarketEditViewModel>("MarketGeneral_Edit", model => PopulateAsync(model, market))
                .Location(l => l.Zone("Content", "1").Card(S["Market"], "10")),
            Initialize<MarketEditViewModel>("MarketPricing_Edit", model => PopulateAsync(model, market))
                .Location(l => l.Zone("Content", "2").Card(S["Pricing"], "20")),
            Initialize<MarketEditViewModel>("MarketLanguage_Edit", model => PopulateAsync(model, market))
                .Location(l => l.Zone("Content", "3").Card(S["Language"], "30")));
    }

    public override async Task<IDisplayResult> UpdateAsync(Market market, UpdateEditorContext context)
    {
        var model = new MarketEditViewModel();

        await context.Updater.TryUpdateModelAsync(
            model,
            Prefix,
            m => m.Name,
            m => m.Countries,
            m => m.Currency,
            m => m.ExchangeRate,
            m => m.Rounding,
            m => m.Culture,
            m => m.PricesIncludeTax,
            m => m.IsEnabled);

        foreach (var (field, message) in await _rules.ValidateAsync(model, market.ItemId))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        MarketRules.Apply(model, market);

        return Edit(market, context);
    }

    // The fields keep the names the page posts.
    protected override void BuildPrefix(Market model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private async ValueTask PopulateAsync(MarketEditViewModel model, Market market)
    {
        model.ItemId = market.ItemId;
        model.Name = market.Name;
        model.Countries = string.Join(", ", market.Countries ?? []);
        model.Currency = market.Currency;
        model.ExchangeRate = market.ExchangeRate;
        model.Rounding = market.Rounding;
        model.Culture = market.Culture;
        model.PricesIncludeTax = market.PricesIncludeTax;
        model.IsEnabled = market.IsEnabled;
        model.StoreCurrency = await _shopperCurrency.GetStoreCurrencyAsync();
        model.Roundings =
        [
            new SelectListItem(S["To the cent (none)"], nameof(MarketPriceRounding.None), market.Rounding == MarketPriceRounding.None),
            new SelectListItem(S["Up to a whole amount, such as 24.00"], nameof(MarketPriceRounding.WholeUnits), market.Rounding == MarketPriceRounding.WholeUnits),
            new SelectListItem(S["Up to .99, such as 23.99"], nameof(MarketPriceRounding.EndIn99), market.Rounding == MarketPriceRounding.EndIn99),
            new SelectListItem(S["Up to .95, such as 23.95"], nameof(MarketPriceRounding.EndIn95), market.Rounding == MarketPriceRounding.EndIn95),
        ];
        model.Cultures =
        [
            new SelectListItem(S["Keep the shopper's language"], string.Empty, string.IsNullOrEmpty(market.Culture)),
            .. (await _localizationService.GetSupportedCulturesAsync())
                .Select(name => new SelectListItem(GetCultureName(name), name, string.Equals(name, market.Culture, StringComparison.OrdinalIgnoreCase))),
        ];
    }

    private static string GetCultureName(string name)
    {
        try
        {
            return $"{CultureInfo.GetCultureInfo(name).DisplayName} ({name})";
        }
        catch (CultureNotFoundException)
        {
            return name;
        }
    }
}
