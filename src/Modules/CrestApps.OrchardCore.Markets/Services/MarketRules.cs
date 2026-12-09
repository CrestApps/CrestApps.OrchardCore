using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.ViewModels;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Markets.Services;

/// <summary>
/// The rules of a market that the market editor checks, for the admin page and the AI record tools alike: a name, two-letter
/// countries that no other market has, a three-letter currency, a positive exchange rate and one of the site's languages
/// or none.
/// </summary>
internal sealed class MarketRules
{
    private readonly IMarketStore _markets;
    private readonly ILocalizationService _localizationService;

    internal readonly IStringLocalizer S;

    public MarketRules(
        IMarketStore markets,
        ILocalizationService localizationService,
        IStringLocalizer<MarketRules> stringLocalizer)
    {
        _markets = markets;
        _localizationService = localizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns the two-letter country codes in a list typed by hand, upper-cased and without repeats.
    /// </summary>
    /// <param name="value">The list, separated by commas, semicolons or white space.</param>
    /// <returns>The codes.</returns>
    public static List<string> ParseCountries(string value)
        => [.. (value ?? string.Empty)
            .Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(code => code.ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Checks the values of a market's editor.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="itemId">The market's id, so its own countries are not counted as taken; <see langword="null"/> for a new one.</param>
    /// <returns>The field names and messages of the values that are not valid.</returns>
    public async Task<IReadOnlyList<(string Field, string Message)>> ValidateAsync(MarketEditViewModel model, string itemId)
    {
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string, string)>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            errors.Add((nameof(model.Name), S["Name the market, such as Europe or Germany."]));
        }

        var countries = ParseCountries(model.Countries);

        if (countries.Count == 0 || !countries.All(CountryCodeUtility.IsCountryCode))
        {
            errors.Add((nameof(model.Countries), S["List the market's countries by their two-letter codes, such as DE, AT."]));
        }
        else
        {
            // A country is in one market only, so a shopper's market is never a guess between two.
            var taken = (await _markets.GetAllAsync())
                .Where(other => !string.Equals(other.ItemId, itemId, StringComparison.Ordinal))
                .SelectMany(other => other.Countries.Where(countries.Contains).Select(code => (code, other.Name)))
                .FirstOrDefault();

            if (taken.code is not null)
            {
                errors.Add((nameof(model.Countries), S["{0} is already in the market {1}.", taken.code, taken.Name]));
            }
        }

        if (!CurrencyCodeUtility.IsValid(model.Currency))
        {
            errors.Add((nameof(model.Currency), S["Enter the market's three-letter currency code, such as EUR."]));
        }

        if (model.ExchangeRate <= 0m)
        {
            errors.Add((nameof(model.ExchangeRate), S["Enter how much of the market's currency one unit of the store's currency is worth."]));
        }

        if (!string.IsNullOrWhiteSpace(model.Culture) && !(await _localizationService.GetSupportedCulturesAsync()).Contains(model.Culture.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors.Add((nameof(model.Culture), S["Choose one of the site's languages, or none."]));
        }

        return errors;
    }

    /// <summary>
    /// Copies the values of a market's editor onto the market, trimmed and upper-cased as they are stored.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="market">The market.</param>
    public static void Apply(MarketEditViewModel model, Market market)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(market);

        market.Name = model.Name?.Trim();
        market.Countries = ParseCountries(model.Countries);
        market.Currency = model.Currency?.Trim().ToUpperInvariant();
        market.ExchangeRate = model.ExchangeRate;
        market.Rounding = model.Rounding;
        market.Culture = string.IsNullOrWhiteSpace(model.Culture) ? null : model.Culture.Trim();
        market.PricesIncludeTax = model.PricesIncludeTax;
        market.IsEnabled = model.IsEnabled;
    }
}
