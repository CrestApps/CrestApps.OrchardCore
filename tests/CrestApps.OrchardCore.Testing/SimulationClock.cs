using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// A test clock that starts at a specified instant and can be stopped, run, or moved.
/// </summary>
public sealed class SimulationClock : IClock
{
    private readonly object _sync = new();
    private readonly Clock _clock = new();
    private readonly TimeProvider _source;
    private DateTimeOffset _instant;
    private long _startedAt;
    private bool _running;

    /// <summary>
    /// Creates a simulation clock.
    /// </summary>
    /// <param name="start">The initial instant.</param>
    /// <param name="source">The source of elapsed time, or the system time provider.</param>
    /// <param name="running">Whether time starts running immediately.</param>
    public SimulationClock(DateTimeOffset start, TimeProvider source = null, bool running = false)
    {
        _source = source ?? TimeProvider.System;
        _instant = start.ToUniversalTime();
        _running = running;
        _startedAt = _source.GetTimestamp();
    }

    /// <inheritdoc />
    public DateTime UtcNow
    {
        get
        {
            lock (_sync)
            {
                return CurrentInstant().UtcDateTime;
            }
        }
    }

    /// <summary>
    /// Starts time if it is stopped.
    /// </summary>
    public void Start()
    {
        lock (_sync)
        {
            if (!_running)
            {
                _startedAt = _source.GetTimestamp();
                _running = true;
            }
        }
    }

    /// <summary>
    /// Stops time if it is running.
    /// </summary>
    public void Stop()
    {
        lock (_sync)
        {
            if (_running)
            {
                _instant = CurrentInstant();
                _running = false;
            }
        }
    }

    /// <summary>
    /// Moves time by the specified duration.
    /// </summary>
    /// <param name="duration">The amount to move, which may be negative.</param>
    public void Advance(TimeSpan duration)
    {
        lock (_sync)
        {
            _instant = _instant.Add(duration);
        }
    }

    /// <inheritdoc />
    public ITimeZone[] GetTimeZones() => _clock.GetTimeZones();

    /// <inheritdoc />
    public ITimeZone GetTimeZone(string timeZoneId) => _clock.GetTimeZone(timeZoneId);

    /// <inheritdoc />
    public ITimeZone GetSystemTimeZone() => _clock.GetSystemTimeZone();

    /// <inheritdoc />
    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
        => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);

    private DateTimeOffset CurrentInstant()
        => _running ? _instant + _source.GetElapsedTime(_startedAt) : _instant;
}
