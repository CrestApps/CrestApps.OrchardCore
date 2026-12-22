using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// What each period of a recurring line comes to: its share of days, to the cent, whatever cuts it.
/// </summary>
public sealed class AgreementBillingCalculatorTests
{
    [Theory]
    [InlineData(10000)]
    [InlineData(9999)]
    [InlineData(5)]
    [InlineData(123457)]
    [InlineData(-10000)]
    public void HoweverAMonthIsCut_ItsPartsAddUpToTheWhole(int cents)
    {
        // Arrange
        var whole = cents / 100m;
        var agreement = Active(new DateOnly(2026, 11, 1), Line(price: whole));

        for (var cut = 2; cut <= 30; cut++)
        {
            // Act (one agreement to the day before, another from the day)
            var first = Active(new DateOnly(2026, 11, 1), Line(price: whole));
            first.EndDate = new DateOnly(2026, 11, cut - 1);
            var second = Active(new DateOnly(2026, 11, cut), Line(price: whole));

            // Assert
            Assert.Equal(whole, Total(first) + Total(second));
        }

        Assert.Equal(whole, Total(agreement));
    }

    [Theory]
    [InlineData(AdditionFrequency.Month, AdditionTiming.Advance, "2026-11-13", "2026-12-01")]
    [InlineData(AdditionFrequency.Month, AdditionTiming.Advance, "2026-11-01", "2026-11-01")]
    [InlineData(AdditionFrequency.Month, AdditionTiming.Arrears, "2028-02-10", "2028-02-29")]
    [InlineData(AdditionFrequency.Quarter, AdditionTiming.Advance, "2026-11-13", "2027-01-01")]
    [InlineData(AdditionFrequency.Quarter, AdditionTiming.Arrears, "2026-11-13", "2026-12-31")]
    [InlineData(AdditionFrequency.Year, AdditionTiming.Advance, "2026-11-13", "2027-01-01")]
    [InlineData(AdditionFrequency.Year, AdditionTiming.Arrears, "2026-11-13", "2026-12-31")]
    public void APlan_StartsOnItsNextRunDay(AdditionFrequency frequency, AdditionTiming timing, string from, string expected)
        => Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), AgreementBillingCalculator.RunDayOnOrAfter(frequency, timing, DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void ALineWithDatesOfItsOwn_IsBilledWithinThem()
    {
        // Arrange (from the 6th to the 15th: 10 of 30 days)
        var line = Line();
        line.Start = new DateOnly(2026, 11, 6);
        line.End = new DateOnly(2026, 11, 15);

        // Act
        var period = Assert.Single(PeriodsOf(Active(new DateOnly(2026, 11, 1), line), new DateOnly(2026, 12, 20)));

        // Assert
        Assert.Equal((10, 100m, new DateOnly(2026, 11, 6)), (period.DayCount, AgreementBillingCalculator.AmountOf(period, null, "USD"), period.DueDate));
    }

    [Fact]
    public void TheDayItIsSuspended_IsOff_AndTheDayItResumes_IsOn()
    {
        // Arrange (off from the 11th to the 20th)
        var agreement = Active(new DateOnly(2026, 11, 1), Line());
        agreement.Suspensions = [new AgreementSuspension { FromUtc = new DateTime(2026, 11, 11, 10, 0, 0, DateTimeKind.Utc), ToUtc = new DateTime(2026, 11, 21, 10, 0, 0, DateTimeKind.Utc) }];

        // Act and assert
        Assert.Equal(200m, Total(agreement));
    }

    [Fact]
    public void AYenAmount_HasNoCents()
    {
        // Arrange (20 of 30 days of 1000)
        var period = Assert.Single(PeriodsOf(Active(new DateOnly(2026, 11, 11), Line(price: 1000m)), new DateOnly(2026, 11, 30)));

        // Act and assert
        Assert.Equal(667m, AgreementBillingCalculator.AmountOf(period, null, "JPY"));
    }

    [Fact]
    public void AWholePeriodAtTheEnd_BelongsToTheRenewal_WhenItBillsAllOfIt()
    {
        // Arrange
        var agreement = Active(new DateOnly(2026, 11, 1), Line(proRata: AdditionProRata.None));
        agreement.EndDate = new DateOnly(2026, 11, 20);
        var timeline = AgreementTermsTimeline.Of(agreement, [], new DateOnly(2026, 11, 20));

        // Act and assert
        Assert.Empty(AgreementBillingCalculator.PeriodsOf(agreement, timeline, (_, _, _) => true, new DateOnly(2026, 11, 20)));
        Assert.Equal(200m, AgreementBillingCalculator.AmountOf(Assert.Single(AgreementBillingCalculator.PeriodsOf(agreement, timeline, (_, _, _) => false, new DateOnly(2026, 11, 20))), null, "USD"));
        Assert.Equal(300m, AgreementBillingCalculator.AmountOf(Assert.Single(AgreementBillingCalculator.PeriodsOf(agreement, timeline, isTakenOver: null, new DateOnly(2026, 11, 20))), null, "USD"));
    }

    private static Agreement Active(DateOnly start, params AgreementAddition[] lines)
        => new() { ItemId = "agreement-1", Status = AgreementStatus.Active, StartDate = start, Additions = [.. lines] };

    private static IReadOnlyList<AgreementLinePeriod> PeriodsOf(Agreement agreement, DateOnly today)
        => AgreementBillingCalculator.PeriodsOf(agreement, AgreementTermsTimeline.Of(agreement, [], today), isTakenOver: null, today);

    private static decimal Total(Agreement agreement)
        => PeriodsOf(agreement, new DateOnly(2026, 11, 30)).Sum(period => AgreementBillingCalculator.AmountOf(period, null, "USD"));
}
