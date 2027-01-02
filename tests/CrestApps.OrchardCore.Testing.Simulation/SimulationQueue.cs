namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// What is going to happen, by time and then by order of entry. It moves the clock: taking the next event sets the clock to
/// its moment. Nothing waits in real time.
/// </summary>
public sealed class SimulationQueue
{
    private readonly PriorityQueue<SimulationEvent, (DateTimeOffset At, long Order)> _events = new();
    private long _order;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulationQueue"/> class.
    /// </summary>
    /// <param name="start">The moment the run starts.</param>
    public SimulationQueue(DateTimeOffset start)
    {
        Clock = new VirtualClock(this, start);
    }

    /// <summary>
    /// Gets the clock the queue moves. Its timers are events of the queue.
    /// </summary>
    public VirtualClock Clock { get; }

    /// <summary>
    /// Gets the moment of the next event, or <see langword="null"/> when nothing is going to happen.
    /// </summary>
    public DateTimeOffset? NextAt
    {
        get
        {
            DropCanceled();

            return _events.TryPeek(out var next, out _) ? next.At : null;
        }
    }

    /// <summary>
    /// Adds an event at a moment. A moment that has passed means now.
    /// </summary>
    /// <param name="at">The moment.</param>
    /// <param name="name">What happens.</param>
    /// <param name="action">What is run.</param>
    /// <returns>The event, which can be canceled.</returns>
    public SimulationEvent ScheduleAt(DateTimeOffset at, string name, Func<CancellationToken, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var now = Clock.GetUtcNow();
        var item = new SimulationEvent(at < now ? now : at, name, action);
        _events.Enqueue(item, (item.At, _order++));

        return item;
    }

    /// <summary>
    /// Adds an event after a while.
    /// </summary>
    /// <param name="delay">How long from now.</param>
    /// <param name="name">What happens.</param>
    /// <param name="action">What is run.</param>
    /// <returns>The event, which can be canceled.</returns>
    public SimulationEvent Schedule(TimeSpan delay, string name, Func<CancellationToken, Task> action)
        => ScheduleAt(Clock.GetUtcNow() + delay, name, action);

    /// <summary>
    /// Adds an event after a while.
    /// </summary>
    /// <param name="delay">How long from now.</param>
    /// <param name="name">What happens.</param>
    /// <param name="action">What is run.</param>
    /// <returns>The event, which can be canceled.</returns>
    public SimulationEvent Schedule(TimeSpan delay, string name, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        return Schedule(delay, name, _ =>
        {
            action();

            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Runs the next event.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The event that ran, or <see langword="null"/> when nothing is left.</returns>
    public async Task<SimulationEvent> RunNextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DropCanceled();

        if (!_events.TryDequeue(out var next, out _))
        {
            return null;
        }

        Clock.MoveTo(next.At);
        await next.Action(cancellationToken);

        return next;
    }

    /// <summary>
    /// Runs every event up to a moment, and moves the clock there.
    /// </summary>
    /// <param name="until">The moment. Events at that moment run too.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many events ran.</returns>
    public async Task<int> RunUntilAsync(DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        var count = 0;

        while (NextAt is { } next && next <= until)
        {
            await RunNextAsync(cancellationToken);
            count++;
        }

        Clock.MoveTo(until);

        return count;
    }

    private void DropCanceled()
    {
        while (_events.TryPeek(out var next, out _) && next.IsCanceled)
        {
            _events.Dequeue();
        }
    }
}
