using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// A clock that stands still at a given moment and knows the real time zones, for code that asks for the site's day.
/// </summary>
internal sealed class ZonedTestClock : IClock
{
    private readonly Clock _clock = new();

    public ZonedTestClock(DateTime utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTime UtcNow { get; set; }

    public ITimeZone[] GetTimeZones()
        => _clock.GetTimeZones();

    public ITimeZone GetTimeZone(string timeZoneId)
        => _clock.GetTimeZone(timeZoneId);

    public ITimeZone GetSystemTimeZone()
        => _clock.GetSystemTimeZone();

    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
        => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);
}
