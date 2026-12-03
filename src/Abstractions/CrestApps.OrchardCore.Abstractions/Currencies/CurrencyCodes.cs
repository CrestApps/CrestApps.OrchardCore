using System.Globalization;

namespace CrestApps.OrchardCore.Currencies;

/// <summary>
/// The ISO-4217 currencies the runtime knows, with their English names, for currency pickers outside Commerce (which
/// keeps its own managed list). Read once from the specific cultures' regions.
/// </summary>
public static class CurrencyCodes
{
    private static readonly Lazy<IReadOnlyList<CurrencyCode>> _all = new(Load);

    /// <summary>
    /// Gets every known currency, by code. Empty when the runtime has no culture data (invariant globalization).
    /// </summary>
    public static IReadOnlyList<CurrencyCode> All
        => _all.Value;

    /// <summary>
    /// Returns whether a code is a known currency.
    /// </summary>
    /// <param name="code">The three-letter code.</param>
    /// <returns><see langword="true"/> when it is known.</returns>
    public static bool IsKnown(string code)
        => !string.IsNullOrWhiteSpace(code) && All.Any(currency => string.Equals(currency.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    private static List<CurrencyCode> Load()
    {
        var currencies = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            RegionInfo region;

            try
            {
                region = new RegionInfo(culture.Name);
            }
            catch (ArgumentException)
            {
                continue;
            }

            var code = region.ISOCurrencySymbol;

            if (code is { Length: 3 } && code.All(char.IsAsciiLetterUpper) && !currencies.ContainsKey(code))
            {
                currencies[code] = region.CurrencyEnglishName;
            }
        }

        return [.. currencies.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => new CurrencyCode(entry.Key, entry.Value))];
    }
}

/// <summary>
/// A currency's ISO-4217 code and English name.
/// </summary>
/// <param name="Code">The three-letter code, such as USD.</param>
/// <param name="EnglishName">The English name, such as US Dollar.</param>
public sealed record CurrencyCode(string Code, string EnglishName);
