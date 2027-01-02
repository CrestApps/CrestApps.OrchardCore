using System.Globalization;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.TimeTracker.Core.Services;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// Money the Professional Services modules compute is rounded to the minor unit of its currency (<c>CurrencyScale</c>, AGENTS.md), not to two
/// decimals: none for yen, three decimals for dinars. Each case runs the calculator the product uses.
/// </summary>
public sealed class ProfessionalServicesMoneyRoundingTests
{
    [Theory]
    [InlineData("JPY", "1235")]
    [InlineData("KWD", "1234.568")]
    [InlineData("BHD", "1234.568")]
    [InlineData("USD", "1234.57")]
    public void AgreementLine_ChargeAndCost_RoundToTheAgreementCurrency(string currency, string expected)
    {
        // Arrange: one line of 1,234.5678 a month, costing the same.
        var agreement = new Agreement { ItemId = "msp", Currency = currency, StartDate = new DateOnly(2026, 1, 1) };
        var line = new AgreementAddition { Id = "srv", Quantity = 1, UnitPrice = 1234.5678m, UnitCost = 1234.5678m };

        // Act
        var charge = AgreementAdditionCalculator.Charge(agreement, line, new DateOnly(2026, 12, 1), 1);

        // Assert
        Assert.Equal((decimal.Parse(expected, CultureInfo.InvariantCulture), decimal.Parse(expected, CultureInfo.InvariantCulture)), (charge.Amount, charge.Cost));
    }

    [Theory]
    [InlineData("JPY", "1235")]
    [InlineData("KWD", "1234.568")]
    [InlineData("USD", "1234.57")]
    public void AgreementProfitability_RoundsToTheAgreementCurrency(string currency, string expected)
    {
        // Arrange: revenue of 1,234.5678 and 30 minutes of time at a cost of 100.1 an hour.
        var input = new AgreementProfitabilityInput
        {
            Currency = currency,
            PeriodStart = new DateOnly(2026, 12, 1),
            PeriodEnd = new DateOnly(2026, 12, 31),
            Revenue = [new ProfitabilityRevenue("Recurring", new DateOnly(2026, 12, 1), 1234.5678m, currency, true)],
            Time = [new ProfitabilityTime(new DateOnly(2026, 12, 2), 30, 100.1m, currency)],
        };

        // Act
        var result = AgreementProfitabilityCalculator.Calculate(input);

        // Assert: the time costs 50.05, which yen rounds to 50.
        Assert.Null(result.Error);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Revenue);
        Assert.Equal(currency == "JPY" ? 50m : 50.05m, result.TimeCost);
    }

    [Theory]
    [InlineData("JPY", "1235", "3705")]
    [InlineData("KWD", "1234.568", "3703.704")]
    [InlineData("USD", "1234.57", "3703.71")]
    public void BillableItem_PriceAndAmount_RoundToTheItemCurrency(string currency, string unitPrice, string amount)
    {
        // Arrange: a cost of 1,028.8065 with a 20% markup is 1,234.5678 each, three of them.
        var item = new BillableItem { Currency = currency, Quantity = 3m, UnitCost = 1028.8065m, MarkupPercent = 20m };

        // Act and assert
        Assert.Equal((decimal.Parse(unitPrice, CultureInfo.InvariantCulture), decimal.Parse(amount, CultureInfo.InvariantCulture)), (item.UnitPrice, item.Amount));
    }

    [Theory]
    [InlineData("JPY", "10")]
    [InlineData("KWD", "10.123")]
    [InlineData("USD", "10.12")]
    public void KpiUnbilledWork_RoundsToTheReportingCurrency(string currency, string expected)
    {
        // Arrange: one approved item of 10.1234 not on an invoice.
        var data = new ProfessionalServicesKpiData { Currency = currency };
        data.BillableItems.Add(new KpiBillableItem("b1", null, "acc", 10.1234m, new DateOnly(2026, 12, 1), null));
        var calculator = new ProfessionalServicesKpiCalculator(data, TimeZoneInfo.Utc);

        // Act
        var result = calculator.UnbilledWip(new DateOnly(2026, 12, 10));

        // Assert
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Total);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Buckets.Single(bucket => bucket.Amount != 0).Amount);
    }

    [Theory]
    [InlineData("JPY", "617")]
    [InlineData("KWD", "617.25")]
    [InlineData(null, "617.25")]
    public void TimePosting_AmountRoundsToTheRateCurrency(string currency, string expected)
    {
        // Arrange: 30 minutes at 1,234.5 an hour.
        var entries = new[] { new TimePostingEntry("e1", new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc), 30, true, null, false, 1234.5m, currency) };

        // Act
        var result = TimeEntryPostingCalculator.Calculate(entries, null);

        // Assert
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Assert.Single(result.Items).Amount);
    }
}
