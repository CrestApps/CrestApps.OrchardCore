using CrestApps.OrchardCore.Calendars;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The time of a test site: it starts at a moment the test picks, then runs at normal speed or stands still, and can be
/// moved. Give it to a host with <see cref="OrchardTestHostOptions.Clock"/>, and every date the site works out follows it.
/// </summary>
/// <remarks>
/// It is the site's side of the clock. The simulation kit's own clock replaces the source behind it once that exists, so
/// that a repository has one clock, not two.
/// </remarks>
public sealed class SimulationClock : IClock
{
    private readonly Clock _clock = new();
    private readonly TimeProvider _source;
    private readonly Lock _lock = new();

    private DateTime _moment;
    private long _since;
    private bool _stands;

    private SimulationClock(DateTime moment, bool stands, TimeProvider source)
    {
        _moment = AsUtc(moment);
        _stands = stands;
        _source = source;
        _since = source.GetTimestamp();
        TimeProvider = new SimulationTimeProvider(this);
    }

    /// <summary>
    /// Makes a clock that starts at a moment and runs at normal speed from there.
    /// </summary>
    /// <param name="utcNow">The moment, in UTC.</param>
    /// <param name="source">What measures the time that passes, or <see langword="null"/> for the system's.</param>
    /// <returns>The clock.</returns>
    public static SimulationClock StartingAt(DateTime utcNow, TimeProvider source = null)
        => new(utcNow, stands: false, source ?? TimeProvider.System);

    /// <summary>
    /// Makes a clock that starts at a moment of a local time, such as 9 in the morning in Chicago, and runs from there.
    /// </summary>
    /// <param name="localTime">The local date and time.</param>
    /// <param name="timeZoneId">The IANA id of the time zone.</param>
    /// <returns>The clock.</returns>
    public static SimulationClock StartingAt(DateTime localTime, string timeZoneId)
        => StartingAt(ToUtc(localTime, timeZoneId));

    /// <summary>
    /// Makes a clock that stands still at a moment until it is moved.
    /// </summary>
    /// <param name="utcNow">The moment, in UTC.</param>
    /// <returns>The clock.</returns>
    public static SimulationClock StandingAt(DateTime utcNow)
        => new(utcNow, stands: true, TimeProvider.System);

    /// <summary>
    /// Makes a clock that shows the real time until it is moved.
    /// </summary>
    /// <returns>The clock.</returns>
    public static SimulationClock StartingNow()
        => StartingAt(TimeProvider.System.GetUtcNow().UtcDateTime);

    /// <summary>
    /// Gets a <see cref="System.TimeProvider"/> that tells the same time. Its timers and its elapsed time are the system's.
    /// </summary>
    public TimeProvider TimeProvider { get; }

    /// <summary>
    /// Gets a value indicating whether the clock stands still.
    /// </summary>
    public bool Stands
    {
        get
        {
            lock (_lock)
            {
                return _stands;
            }
        }
    }

    /// <inheritdoc/>
    public DateTime UtcNow
    {
        get
        {
            lock (_lock)
            {
                return Read();
            }
        }
    }

    /// <summary>
    /// Moves the clock, back with a negative time. A running clock keeps running.
    /// </summary>
    /// <param name="time">How far.</param>
    public void Advance(TimeSpan time)
    {
        lock (_lock)
        {
            Set(Read() + time);
        }
    }

    /// <summary>
    /// Sets the clock to a moment. A running clock runs on from there.
    /// </summary>
    /// <param name="utcNow">The moment, in UTC.</param>
    public void MoveTo(DateTime utcNow)
    {
        lock (_lock)
        {
            Set(AsUtc(utcNow));
        }
    }

    /// <summary>
    /// Makes the clock stand still at the moment it shows.
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            Set(Read());
            _stands = true;
        }
    }

    /// <summary>
    /// Makes the clock run at normal speed from the moment it shows.
    /// </summary>
    public void Run()
    {
        lock (_lock)
        {
            Set(Read());
            _stands = false;
        }
    }

    /// <inheritdoc/>
    public ITimeZone[] GetTimeZones() => _clock.GetTimeZones();

    /// <inheritdoc/>
    public ITimeZone GetTimeZone(string timeZoneId) => _clock.GetTimeZone(timeZoneId);

    /// <inheritdoc/>
    public ITimeZone GetSystemTimeZone() => _clock.GetSystemTimeZone();

    /// <inheritdoc/>
    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
        => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);

    /// <summary>
    /// Converts a local date and time to UTC as the product does: a time the clocks show twice is the first of the two, and a
    /// time they skip moves forward by the hour that is missing.
    /// </summary>
    /// <param name="localTime">The local date and time.</param>
    /// <param name="timeZoneId">The IANA id of its time zone.</param>
    /// <returns>The moment, in UTC.</returns>
    public static DateTime ToUtc(DateTime localTime, string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrEmpty(timeZoneId);

        return CalendarTime.ToUtc(localTime, timeZoneId);
    }

    private static DateTime AsUtc(DateTime value)
        => value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private DateTime Read()
        => _stands ? _moment : _moment + _source.GetElapsedTime(_since);

    private void Set(DateTime moment)
    {
        _moment = moment;
        _since = _source.GetTimestamp();
    }

    private sealed class SimulationTimeProvider : TimeProvider
    {
        private readonly SimulationClock _clock;

        public SimulationTimeProvider(SimulationClock clock)
        {
            _clock = clock;
        }

        public override DateTimeOffset GetUtcNow()
            => new(_clock.UtcNow, TimeSpan.Zero);
    }
}
