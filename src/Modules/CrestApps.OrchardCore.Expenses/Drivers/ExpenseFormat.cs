using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// Formats amounts for the Expenses pages.
/// </summary>
internal static class ExpenseFormat
{
    public static string Amount(decimal amount, string currency)
        => string.IsNullOrEmpty(currency)
            ? CurrencyScale.FormatForDisplay(amount, null)
            : $"{CurrencyScale.FormatForDisplay(amount, currency)} {currency}";
}
