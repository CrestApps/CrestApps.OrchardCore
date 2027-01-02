using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.Tests.SiteLimits;

/// <summary>
/// The limit that applies on a day, in the site's time zone.
/// </summary>
public sealed class SitePlanLimitsTests
{
    [Theory]
    [InlineData("UTC", "2027-01-31T23:59:00Z", 50)]
    [InlineData("UTC", "2027-02-01T00:00:00Z", 10)]
    [InlineData("America/Los_Angeles", "2027-02-01T07:59:00Z", 50)]
    [InlineData("America/Los_Angeles", "2027-02-01T08:00:00Z", 10)]
    [InlineData("Asia/Tokyo", "2027-01-31T14:59:00Z", 50)]
    [InlineData("Asia/Tokyo", "2027-01-31T15:00:00Z", 10)]
    public async Task AnException_EndsAfterItsLastDay_InTheTimeZoneOfTheSite(string timeZone, string utcNow, long expected)
    {
        // Arrange
        var kit = new SiteLimitsKit(Plan(("Staff", 50, "2027-01-31")))
        {
            TimeZone = timeZone,
            UtcNow = DateTime.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal),
        };

        // Act
        var (limit, exception) = await kit.Limits.GetLimitAsync("Staff");

        // Assert
        Assert.Equal(expected, limit);
        Assert.Equal(expected == 50, exception is not null);
    }

    [Fact]
    public async Task AnException_OnlyRaisesALimitOfThePlan()
    {
        // Arrange: one is lower than the plan, one is for something the plan does not limit.
        var kit = new SiteLimitsKit(Plan(("Staff", 5, "2027-12-31"), ("Storage", 5, "2027-12-31")));

        // Act
        var (staff, _) = await kit.Limits.GetLimitAsync("Staff");
        var (storage, _) = await kit.Limits.GetLimitAsync("Storage");

        // Assert
        Assert.Equal(10, staff);
        Assert.Null(storage);
    }

    private static ChildTenantPlan Plan(params (string Kind, long Limit, string EndsOn)[] exceptions)
        => new()
        {
            Limits = { ["Staff"] = 10 },
            Exceptions = [.. exceptions.Select(exception => new ChildTenantLimitException
            {
                Kind = exception.Kind,
                Limit = exception.Limit,
                EndsOn = DateOnly.Parse(exception.EndsOn, System.Globalization.CultureInfo.InvariantCulture),
                Reason = "Campaign",
            })],
        };
}
