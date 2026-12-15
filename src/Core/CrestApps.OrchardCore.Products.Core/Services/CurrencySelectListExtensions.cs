using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Products.Core.Services;

/// <summary>
/// Turns the managed currencies into the choices of a currency drop-down, so every editor that asks for a currency
/// (requisitions, purchase orders, projects, rate cards...) offers the same list with the same text, such as
/// "USD (US Dollar)".
/// </summary>
public static class CurrencySelectListExtensions
{
    /// <summary>
    /// Builds the choices of a currency drop-down from the managed currencies.
    /// </summary>
    /// <param name="provider">The managed currencies, or <see langword="null"/> when the Products feature is off.</param>
    /// <param name="selected">The currency chosen now, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The choices, or <see langword="null"/> when there is no managed currency, so the editor can fall back to a text box.
    /// </returns>
    public static async ValueTask<IReadOnlyList<SelectListItem>> GetSelectListAsync(this IProductCurrencyProvider provider, string selected, CancellationToken cancellationToken = default)
        => provider is null ? null : (await provider.GetCurrenciesAsync(cancellationToken)).ToSelectList(selected);

    /// <summary>
    /// Builds the choices of a currency drop-down. A chosen code that is not managed (any more) stays as a choice, so
    /// saving the form never changes the currency by itself.
    /// </summary>
    /// <param name="currencies">The managed currencies.</param>
    /// <param name="selected">The currency chosen now, if any.</param>
    /// <returns>The choices, or <see langword="null"/> when there is no managed currency.</returns>
    public static IReadOnlyList<SelectListItem> ToSelectList(this IEnumerable<CurrencyDefinition> currencies, string selected)
    {
        var items = (currencies ?? [])
            .Where(currency => !string.IsNullOrEmpty(currency?.CurrencyCode))
            .Select(currency => new SelectListItem(
                string.IsNullOrWhiteSpace(currency.DisplayName) ? currency.CurrencyCode : $"{currency.CurrencyCode} ({currency.DisplayName})",
                currency.CurrencyCode,
                string.Equals(currency.CurrencyCode, selected, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (items.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(selected) && !items.Any(item => item.Selected))
        {
            items.Insert(0, new SelectListItem(selected.Trim().ToUpperInvariant(), selected.Trim().ToUpperInvariant(), true));
        }

        return items;
    }
}
