using System.Globalization;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// A site clock at a fixed offset from UTC, such as a United States zone, so a test sees whether a date was taken in
/// the site's time zone or in UTC.
/// </summary>
internal sealed class FixedOffsetLocalClock : ILocalClock
{
    private readonly Func<DateTime> _utcNow;

    public FixedOffsetLocalClock(Func<DateTime> utcNow, TimeSpan offset)
    {
        _utcNow = utcNow;
        Offset = offset;
    }

    /// <summary>
    /// Gets or sets the site's offset from UTC.
    /// </summary>
    public TimeSpan Offset { get; set; }

    public Task<DateTimeOffset> GetLocalNowAsync()
        => Task.FromResult(new DateTimeOffset(DateTime.SpecifyKind(_utcNow(), DateTimeKind.Utc)).ToOffset(Offset));

    public Task<ITimeZone> GetLocalTimeZoneAsync()
    {
        if (Offset.Ticks % TimeSpan.TicksPerHour != 0)
        {
            throw new NotSupportedException("Only an offset of whole hours has a time zone.");
        }

        // The names of these zones have the sign the other way around: Etc/GMT-2 is two hours ahead of UTC.
        var hours = (int)Offset.TotalHours;
        var id = hours == 0 ? "UTC" : string.Create(CultureInfo.InvariantCulture, $"Etc/GMT{(hours > 0 ? "-" : "+")}{Math.Abs(hours)}");

        return Task.FromResult(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == id));
    }

    public Task<DateTimeOffset> ConvertToLocalAsync(DateTimeOffset utcDateTime)
        => Task.FromResult(utcDateTime.ToOffset(Offset));

    public Task<DateTime> ConvertToUtcAsync(DateTime dateTimeLocal)
        => Task.FromResult(DateTime.SpecifyKind(dateTimeLocal - Offset, DateTimeKind.Utc));
}
