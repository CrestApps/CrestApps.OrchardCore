using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// The currency a new requisition or purchase order costs in: the currency of new documents (Invoicing's settings),
/// else the store's currency (the checkout settings), else the first managed currency. A preferred currency the site no
/// longer manages is skipped.
/// </summary>
internal static class PurchaseCurrencyDefaults
{
    /// <summary>
    /// Gets the currency a new document starts with.
    /// </summary>
    /// <param name="siteService">The site settings.</param>
    /// <param name="currencies">The managed currencies.</param>
    /// <returns>The currency's code, or <see langword="null"/> when the site manages none.</returns>
    public static async Task<string> GetAsync(ISiteService siteService, IReadOnlyList<CurrencyDefinition> currencies)
    {
        ArgumentNullException.ThrowIfNull(siteService);

        if (currencies is null || currencies.Count == 0)
        {
            return null;
        }

        var site = await siteService.GetSiteSettingsAsync();
        var preferred = new[]
        {
            site?.GetOrCreate<InvoicingSettings>()?.DefaultCurrency,
            site?.GetOrCreate<CheckoutSettings>()?.Currency,
        };

        foreach (var code in preferred)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                continue;
            }

            var managed = currencies.FirstOrDefault(currency => string.Equals(currency.CurrencyCode, code.Trim(), StringComparison.OrdinalIgnoreCase));

            if (managed is not null)
            {
                return managed.CurrencyCode;
            }
        }

        return currencies[0].CurrencyCode;
    }
}
