using System.Globalization;
using CrestApps.OrchardCore.Ach.Services;

namespace CrestApps.OrchardCore.Tests.Ach;

/// <summary>
/// The Federal Reserve banking calendar: every holiday of 2026 to 2028 on the day banks close for it, a Sunday holiday
/// moved to Monday, a Saturday one not moved, and business days, settlement dates and counts around them.
/// </summary>
public sealed class FederalReserveBankingCalendarTests
{
    private readonly FederalReserveBankingCalendar _calendar = new();

    public static TheoryData<int, string[]> ObservedHolidays => new()
    {
        {
            2026,
            ["2026-01-01", "2026-01-19", "2026-02-16", "2026-05-25", "2026-06-19", "2026-07-04", "2026-09-07", "2026-10-12", "2026-11-11", "2026-11-26", "2026-12-25"]
        },
        {
            2027,
            ["2027-01-01", "2027-01-18", "2027-02-15", "2027-05-31", "2027-06-19", "2027-07-05", "2027-09-06", "2027-10-11", "2027-11-11", "2027-11-25", "2027-12-25"]
        },
        {
            2028,
            ["2028-01-01", "2028-01-17", "2028-02-21", "2028-05-29", "2028-06-19", "2028-07-04", "2028-09-04", "2028-10-09", "2028-11-11", "2028-11-23", "2028-12-25"]
        },
    };

    [Theory]
    [MemberData(nameof(ObservedHolidays))]
    public void GetHolidays_GivesTheElevenHolidaysOnTheDaysBanksClose(int year, string[] observed)
    {
        // Act
        var holidays = _calendar.GetHolidays(year);

        // Assert
        Assert.Equal(observed, holidays.Select(holiday => holiday.ObservedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        Assert.All(holidays, holiday => Assert.True(_calendar.IsHoliday(holiday.ObservedDate)));
    }

    [Fact]
    public void GetHolidays_IncludeJuneteenth()
    {
        // Act
        var juneteenth = _calendar.GetHolidays(2028).Single(holiday => holiday.Name.StartsWith("Juneteenth", StringComparison.Ordinal));

        // Assert
        Assert.Equal(new DateOnly(2028, 6, 19), juneteenth.Date);
        Assert.False(_calendar.IsBusinessDay(juneteenth.Date));
    }

    [Fact]
    public void ASundayHoliday_IsObservedOnMonday()
    {
        // Arrange: July 4, 2027 is a Sunday.
        var independenceDay = new DateOnly(2027, 7, 4);

        // Act
        var holiday = _calendar.GetHolidays(2027).Single(entry => entry.Date == independenceDay);

        // Assert
        Assert.Equal(DayOfWeek.Sunday, independenceDay.DayOfWeek);
        Assert.Equal(new DateOnly(2027, 7, 5), holiday.ObservedDate);
        Assert.False(_calendar.IsBusinessDay(new DateOnly(2027, 7, 5)));
        Assert.True(_calendar.IsBusinessDay(new DateOnly(2027, 7, 6)));
    }

    [Theory]
    [InlineData("2026-07-03")]
    [InlineData("2027-06-18")]
    [InlineData("2027-12-24")]
    [InlineData("2027-12-31")]
    [InlineData("2028-11-10")]
    public void ASaturdayHoliday_IsNotMoved_SoTheFridayBeforeIsABusinessDay(string friday)
    {
        // Arrange
        var date = DateOnly.Parse(friday, CultureInfo.InvariantCulture);

        // Act + Assert
        Assert.Equal(DayOfWeek.Friday, date.DayOfWeek);
        Assert.True(_calendar.IsHoliday(date.AddDays(1)));
        Assert.False(_calendar.IsHoliday(date));
        Assert.True(_calendar.IsBusinessDay(date));
    }

    [Theory]
    [InlineData("2026-11-25", "2026-11-27")]
    [InlineData("2026-12-24", "2026-12-28")]
    [InlineData("2027-07-02", "2027-07-06")]
    [InlineData("2027-12-31", "2028-01-03")]
    [InlineData("2028-01-14", "2028-01-18")]
    public void NextBusinessDay_SkipsWeekendsAndHolidays(string date, string expected)
        => Assert.Equal(Day(expected), _calendar.NextBusinessDay(Day(date)));

    [Theory]
    [InlineData("2026-11-23", "2026-11-23")]
    [InlineData("2026-11-26", "2026-11-27")]
    [InlineData("2026-11-28", "2026-11-30")]
    [InlineData("2027-07-04", "2027-07-06")]
    public void GetSettlementDate_IsTheEffectiveDate_OrTheNextBusinessDay(string effective, string expected)
        => Assert.Equal(Day(expected), _calendar.GetSettlementDate(Day(effective)));

    [Theory]
    [InlineData("2026-11-24", 2, "2026-11-27")]
    [InlineData("2026-12-23", 2, "2026-12-28")]
    [InlineData("2026-11-30", -2, "2026-11-25")]
    [InlineData("2026-11-30", 0, "2026-11-30")]
    public void AddBusinessDays_CountsOnlyBusinessDays(string date, int days, string expected)
        => Assert.Equal(Day(expected), _calendar.AddBusinessDays(Day(date), days));

    [Fact]
    public void Weekends_AreNotBusinessDays()
    {
        // Act + Assert
        Assert.False(_calendar.IsBusinessDay(new DateOnly(2026, 11, 14)));
        Assert.False(_calendar.IsBusinessDay(new DateOnly(2026, 11, 15)));
        Assert.True(_calendar.IsBusinessDay(new DateOnly(2026, 11, 16)));
    }

    [Fact]
    public void Juneteenth_BeforeItBecameAHoliday_IsABusinessDay()
        => Assert.True(_calendar.IsBusinessDay(new DateOnly(2020, 6, 19)));

    private static DateOnly Day(string value)
        => DateOnly.Parse(value, CultureInfo.InvariantCulture);
}
