using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.Tests.SiteBackups;

/// <summary>
/// Which backups are kept as they get older, and what the plan of a site changes about it.
/// </summary>
public sealed class SiteBackupRetentionTests
{
    private static readonly DateTime _now = new(2027, 1, 20, 4, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void BackupsAreThinnedOut_ToOneADay_OneAWeekAndOneAMonth()
    {
        // Arrange: one every six hours for two hundred days.
        var backups = Enumerable.Range(0, 800).Select(index => At(_now.AddHours(-6 * index))).ToList();

        // Act
        var kept = Keep(new SiteBackupRetention(AllDays: 2, Days: 14, Weeks: 8, Months: 6), backups);

        // Assert
        Assert.Equal(8, kept.Count(taken => taken > _now.AddDays(-2)));
        Assert.Equal(12, kept.Count(taken => taken <= _now.AddDays(-2) && taken > _now.AddDays(-14)));
        Assert.InRange(kept.Count(taken => taken <= _now.AddDays(-14) && taken > _now.AddDays(-56)), 6, 8);
        Assert.InRange(kept.Count(taken => taken <= _now.AddDays(-56)), 4, 5);
        Assert.DoesNotContain(kept, taken => taken < _now.AddDays(-6 * 31));
    }

    [Fact]
    public void TheNewestBackup_IsKeptHoweverOldItIs_AsLongAsTheSiteIsThere()
    {
        // Arrange
        var retention = new SiteBackupRetention(1, 0, 0, 0);
        List<SiteBackupLocation> backups = [At(_now.AddDays(-400)), At(_now.AddDays(-500))];

        // Act & Assert
        Assert.Equal([_now.AddDays(-400)], Keep(retention, backups));
        Assert.Equal(2, retention.ChooseExpired(backups, _now, keepNewest: false).Count);
    }

    [Fact]
    public void ThePlanOfASite_ChangesHowOftenItIsBackedUp_AndNothingIsKeptLongerThanItSays()
    {
        // Arrange
        var settings = new SiteBackupSettings();

        // Act
        var none = SiteBackupPlan.For(settings, new SiteBackupSubject("site", "Site", null, null));
        var limited = SiteBackupPlan.For(settings, new SiteBackupSubject("site", "Site", 6, 30));
        var off = SiteBackupPlan.For(settings, new SiteBackupSubject("site", "Site", 0, 0));
        var huge = SiteBackupPlan.For(settings, new SiteBackupSubject("site", "Site", long.MaxValue, long.MaxValue));

        // Assert
        Assert.Equal(TimeSpan.FromDays(1), none.Every);
        Assert.Equal(new SiteBackupRetention(2, 14, 8, 6), none.Retention);
        Assert.Equal(TimeSpan.FromHours(6), limited.Every);
        Assert.Equal(new SiteBackupRetention(2, 30, 0, 0), limited.Retention);
        Assert.Null(off.Every);
        Assert.Equal(new SiteBackupRetention(1, 1, 0, 0), off.Retention);
        Assert.Equal(36_500, huge.Retention.Days);
    }

    private static List<DateTime> Keep(SiteBackupRetention retention, List<SiteBackupLocation> backups)
        => [.. backups.Except(retention.ChooseExpired(backups, _now, keepNewest: true)).Select(backup => backup.TakenUtc)];

    private static SiteBackupLocation At(DateTime takenUtc)
        => new(takenUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), takenUtc, "path");
}
