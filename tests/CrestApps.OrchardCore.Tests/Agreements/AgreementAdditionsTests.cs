using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Recurring lines (WP06-T07): a quantity is read from its source on the run day, so later changes don't reach a period
/// already billed (plan M09 D rule 6); a line that starts mid-period is billed by its share of days when it says so.
/// </summary>
public sealed class AgreementAdditionsTests
{
    [Fact]
    public async Task Quantity_ReadAtRunDate()
    {
        // Arrange (the account has 12 contacts on 1 December and 15 from 10 December)
        var source = new DatedSource("Devices", new Dictionary<DateOnly, decimal> { [new DateOnly(2026, 12, 1)] = 12, [new DateOnly(2026, 12, 10)] = 15 });
        var agreement = new Agreement { ItemId = "msp", StartDate = new DateOnly(2026, 1, 1) };
        var addition = new AgreementAddition { Id = "ws", QuantitySource = "Devices", UnitPrice = 75m };
        var fixedLine = new AgreementAddition { Id = "srv", Quantity = 3, UnitPrice = 150m };

        // Act
        var december = await AgreementAdditionCalculator.ReadQuantityAsync(agreement, addition, new DateOnly(2026, 12, 1), [source], TestContext.Current.CancellationToken);
        var later = await AgreementAdditionCalculator.ReadQuantityAsync(agreement, addition, new DateOnly(2026, 12, 12), [source], TestContext.Current.CancellationToken);
        var unknown = await AgreementAdditionCalculator.ReadQuantityAsync(agreement, new AgreementAddition { QuantitySource = "Nothing" }, new DateOnly(2026, 12, 1), [source], TestContext.Current.CancellationToken);
        var fixedQuantity = await AgreementAdditionCalculator.ReadQuantityAsync(agreement, fixedLine, new DateOnly(2026, 12, 1), [source], TestContext.Current.CancellationToken);
        var charge = AgreementAdditionCalculator.Charge(agreement, addition, new DateOnly(2026, 12, 1), december.Value);

        // Assert
        Assert.Equal(12, december);
        Assert.Equal(15, later);
        Assert.Null(unknown);
        Assert.Equal(3, fixedQuantity);
        Assert.Equal((12m, 900.00m), (charge.Quantity, charge.Amount));
    }

    [Fact]
    public void ProRata_MidPeriod()
    {
        // Arrange (a line from 21 November: 10 of November's 30 days)
        var agreement = new Agreement { ItemId = "msp", StartDate = new DateOnly(2026, 1, 1) };
        var daily = new AgreementAddition { Id = "ws", Quantity = 4, UnitPrice = 75m, UnitCost = 30m, ProRata = AdditionProRata.Daily, Start = new DateOnly(2026, 11, 21) };
        var whole = new AgreementAddition { Id = "srv", Quantity = 4, UnitPrice = 75m, ProRata = AdditionProRata.None, Start = new DateOnly(2026, 11, 21) };
        var arrears = new AgreementAddition { Id = "late", Frequency = AdditionFrequency.Quarter, Timing = AdditionTiming.Arrears };

        // Act
        var prorated = AgreementAdditionCalculator.Charge(agreement, daily, new DateOnly(2026, 11, 1), 4);
        var full = AgreementAdditionCalculator.Charge(agreement, whole, new DateOnly(2026, 11, 1), 4);
        var before = AgreementAdditionCalculator.Charge(agreement, daily, new DateOnly(2026, 10, 1), 4);
        var december = AgreementAdditionCalculator.Charge(agreement, daily, new DateOnly(2026, 12, 1), 4);

        // Assert
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (prorated.PeriodStart, prorated.PeriodEnd));
        Assert.Equal(100.00m, prorated.Amount);
        Assert.Equal(40.00m, prorated.Cost);
        Assert.Equal(300.00m, full.Amount);
        Assert.Null(before);
        Assert.Equal(300.00m, december.Amount);
        Assert.Equal(new DateOnly(2026, 12, 31), AgreementAdditionCalculator.BillingDay(arrears, new DateOnly(2026, 11, 5)));
        Assert.Equal(new DateOnly(2026, 11, 1), AgreementAdditionCalculator.BillingDay(daily, new DateOnly(2026, 11, 5)));
    }

    [Theory]
    [InlineData(AdditionProRata.None, false, 310.00)]
    [InlineData(AdditionProRata.None, true, null)]
    [InlineData(AdditionProRata.Daily, false, 140.00)]
    [InlineData(AdditionProRata.Daily, true, 140.00)]
    public void LastPartPeriod_ProRataByDays_OtherwiseWholeUnlessTheRenewalBillsIt(AdditionProRata proRata, bool renewed, double? expected)
    {
        // Arrange (an agreement ending on 14 May: 14 of May's 31 days)
        var agreement = new Agreement { ItemId = "msp", StartDate = new DateOnly(2027, 1, 1), EndDate = new DateOnly(2027, 5, 14), Currency = "USD" };
        var line = new AgreementAddition { Id = "fw", Quantity = 1, UnitPrice = 310m, ProRata = proRata };

        // Act
        var charge = AgreementAdditionCalculator.Charge(agreement, line, new DateOnly(2027, 5, 1), 1, renewed);
        var april = AgreementAdditionCalculator.Charge(agreement, line, new DateOnly(2027, 4, 1), 1, renewed);

        // Assert: April is whole either way.
        Assert.Equal(expected is null ? null : (decimal)expected.Value, charge?.Amount);
        Assert.Equal(310.00m, april.Amount);
    }

    [Theory]
    [InlineData(AdditionProRata.None, 310.00)]
    [InlineData(AdditionProRata.Daily, 170.00)]
    public void FirstPartPeriod_OfARenewal_ProRataByDays_OtherwiseWhole(AdditionProRata proRata, double expected)
    {
        // Arrange (a renewal from 15 May: 17 of May's 31 days)
        var renewal = new Agreement { ItemId = "msp-2", ParentAgreementId = "msp", StartDate = new DateOnly(2027, 5, 15), Currency = "USD" };
        var line = new AgreementAddition { Id = "fw", Quantity = 1, UnitPrice = 310m, ProRata = proRata };

        // Act
        var charge = AgreementAdditionCalculator.Charge(renewal, line, new DateOnly(2027, 5, 1), 1);

        // Assert
        Assert.Equal((decimal)expected, charge.Amount);
    }

    private sealed class DatedSource : IAdditionQuantitySource
    {
        private readonly Dictionary<DateOnly, decimal> _byDay;

        public DatedSource(string kind, Dictionary<DateOnly, decimal> byDay)
        {
            Kind = kind;
            _byDay = byDay;
        }

        public string Kind { get; }

        public LocalizationSource DisplayName => LocalizationSource.Create<DatedSource>("Dated");

        public Task<decimal?> GetQuantityAsync(Agreement agreement, DateOnly date, CancellationToken cancellationToken = default)
            => Task.FromResult<decimal?>(_byDay.Where(pair => pair.Key <= date).OrderBy(pair => pair.Key).Select(pair => (decimal?)pair.Value).LastOrDefault());
    }
}
