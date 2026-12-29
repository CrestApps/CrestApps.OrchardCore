using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// The arithmetic of expense items (plan M14 D): mileage and per-diem pricing, conversion to the report's currency,
/// the report's period and the duplicate check. Pure, so tests run it without a database.
/// </summary>
public static class ExpenseCalculator
{
    /// <summary>
    /// Prices a mileage or per-diem item from its quantity: distance times the rate in effect on its day, in the rate's
    /// currency, or days times the category's daily allowance, in the base currency. A standard item keeps its amount and
    /// currency.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="category">Its category.</param>
    /// <param name="mileageRate">The mileage rate on its day, for a mileage item.</param>
    /// <param name="baseCurrency">The currency daily allowances are in.</param>
    /// <returns>Whether the item could be priced.</returns>
    public static bool Price(ExpenseItem item, ExpenseCategory category, MileageRate mileageRate, string baseCurrency)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(category);

        switch (category.Kind)
        {
            case ExpenseCategoryKind.Mileage:
                if (mileageRate is null || item.Quantity is not > 0)
                {
                    return false;
                }

                item.Currency = mileageRate.Currency;
                item.Amount = Round(item.Quantity.Value * mileageRate.RatePerUnit, item.Currency);

                return true;

            case ExpenseCategoryKind.PerDiem:
                if (category.DailyAllowance is not > 0 || item.Quantity is not > 0)
                {
                    return false;
                }

                item.Currency = string.IsNullOrWhiteSpace(baseCurrency) ? item.Currency : baseCurrency;
                item.Amount = Round(item.Quantity.Value * category.DailyAllowance.Value, item.Currency);

                return true;

            default:
                return true;
        }
    }

    /// <summary>
    /// Converts an item to the report's currency at a rate.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="rate">What one unit of the item's currency is worth in the report's.</param>
    /// <param name="reportCurrency">The report's currency, whose minor unit the converted amount is rounded to.</param>
    public static void Convert(ExpenseItem item, decimal rate, string reportCurrency)
    {
        ArgumentNullException.ThrowIfNull(item);

        item.ExchangeRate = rate;
        item.ConvertedAmount = Round(item.Amount * rate, reportCurrency);
    }

    /// <summary>
    /// Sets a report's period to the first and last day of its items.
    /// </summary>
    /// <param name="report">The report.</param>
    public static void SetPeriod(ExpenseReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (report.Items is not { Count: > 0 })
        {
            report.PeriodStart = null;
            report.PeriodEnd = null;

            return;
        }

        report.PeriodStart = report.Items.Min(item => item.Date);
        report.PeriodEnd = report.Items.Max(item => item.Date);
    }

    /// <summary>
    /// Finds an earlier expense the item may repeat: the same person, a day within the window, the same amount and
    /// currency, and the same merchant when both name one.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="reportId">The report the item is on.</param>
    /// <param name="sameReport">The other items of its report.</param>
    /// <param name="others">The person's items on other reports near the day.</param>
    /// <param name="windowDays">How many days apart still count.</param>
    /// <returns>The report and item it may repeat, as <c>reportId:itemId</c>, or <see langword="null"/>.</returns>
    public static string FindDuplicate(ExpenseItem item, string reportId, IEnumerable<ExpenseItem> sameReport, IEnumerable<ExpenseItemIndex> others, int windowDays)
    {
        ArgumentNullException.ThrowIfNull(item);

        var window = Math.Max(0, windowDays);
        var merchant = Normalize(item.Merchant);

        foreach (var other in sameReport ?? [])
        {
            if (!string.Equals(other.Id, item.Id, StringComparison.Ordinal)
                && Math.Abs(other.Date.DayNumber - item.Date.DayNumber) <= window
                && other.Amount == item.Amount
                && string.Equals(other.Currency, item.Currency, StringComparison.OrdinalIgnoreCase)
                && SameMerchant(merchant, Normalize(other.Merchant)))
            {
                return $"{reportId}:{other.Id}";
            }
        }

        foreach (var other in others ?? [])
        {
            if (string.Equals(other.ReportId, reportId, StringComparison.Ordinal))
            {
                continue;
            }

            if (Math.Abs(DateOnly.FromDateTime(other.Date).DayNumber - item.Date.DayNumber) <= window
                && other.Amount == item.Amount
                && string.Equals(other.Currency, item.Currency, StringComparison.OrdinalIgnoreCase)
                && SameMerchant(merchant, other.Merchant))
            {
                return $"{other.ReportId}:{other.ItemId}";
            }
        }

        return null;
    }

    /// <summary>
    /// Rounds an amount to the minor unit of its currency (none for yen, three decimals for dinars), half away from zero.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <param name="currency">The amount's ISO-4217 currency.</param>
    /// <returns>The rounded amount.</returns>
    public static decimal Round(decimal amount, string currency)
        => CurrencyScale.Round(amount, currency);

    private static string Normalize(string merchant)
        => string.IsNullOrWhiteSpace(merchant) ? null : merchant.Trim().ToUpperInvariant();

    private static bool SameMerchant(string first, string second)
        => first is null || second is null || string.Equals(first, second, StringComparison.Ordinal);
}
