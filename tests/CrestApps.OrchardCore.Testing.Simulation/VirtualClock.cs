namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Time that moves only when the simulation moves it. A timer, and so a <c>Task.Delay</c> given this provider, is an event
/// of the queue.
/// </summary>
public sealed class VirtualClock : TimeProvider
{
    private readonly SimulationQueue _queue;
    private readonly HashSet<VirtualTimer> _delays = [];
    private DateTimeOffset _now;

    internal VirtualClock(SimulationQueue queue, DateTimeOffset start)
    {
        _queue = queue;
        _now = start.ToUniversalTime();
    }

    /// <summary>
    /// Gets how many pieces of work wait for a moment to come, such as one that looks again in a second. They go on only when
    /// the queue moves the clock. A timer that merely starts work later isn't counted.
    /// </summary>
    public int WaitingCount
    {
        get
        {
            lock (_delays)
            {
                return _delays.Count;
            }
        }
    }

    /// <inheritdoc/>
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <inheritdoc/>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
        => _now;

    /// <inheritdoc/>
    public override long GetTimestamp()
        => _now.UtcTicks;

    /// <inheritdoc/>
    public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var timer = new VirtualTimer(this, callback, state);
        timer.Change(dueTime, period);

        return timer;
    }

    internal void MoveTo(DateTimeOffset moment)
    {
        if (moment > _now)
        {
            _now = moment;
        }
    }

    private sealed class VirtualTimer(VirtualClock clock, TimerCallback callback, object state) : ITimer
    {
        private SimulationEvent _next;
        private TimeSpan _period;
        private bool _isDisposed;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (_isDisposed)
            {
                return false;
            }

            _next?.Cancel();
            _next = null;
            _period = period;

            if (dueTime != Timeout.InfiniteTimeSpan)
            {
                _next = clock._queue.Schedule(dueTime, "timer", Fire);
            }

            Count();

            return true;
        }

        public void Dispose()
        {
            _isDisposed = true;
            _next?.Cancel();
            _next = null;
            Count();
        }

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }

        private void Fire()
        {
            _next = _period > TimeSpan.Zero ? clock._queue.Schedule(_period, "timer", Fire) : null;
            Count();
            callback(state);
        }

        // Task.Delay and its like hand over the task they complete. Everything else starts something new.
        private void Count()
        {
            if (state is not Task)
            {
                return;
            }

            lock (clock._delays)
            {
                if (_next is null)
                {
                    clock._delays.Remove(this);
                }
                else
                {
                    clock._delays.Add(this);
                }
            }
        }
    }
}
