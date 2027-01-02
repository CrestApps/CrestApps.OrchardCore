namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Somebody or something that acts at the same time as others: a person's request, a notice of a carrier, a background
/// task on the second server.
/// </summary>
public sealed class SimulationActor
{
    private static readonly AsyncLocal<SimulationActor> _current = new();

    private readonly Func<CancellationToken, Task> _run;
    private TaskCompletionSource _arrived;
    private TaskCompletionSource _goOn;

    internal SimulationActor(string name, Func<CancellationToken, Task> run)
    {
        Name = name;
        _run = run;
    }

    /// <summary>
    /// Gets the actor whose code is running, or <see langword="null"/> outside a schedule.
    /// </summary>
    public static SimulationActor Current => _current.Value;

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the last yield point it came to.
    /// </summary>
    public string LastPoint { get; private set; } = "start";

    internal Task Completion { get; private set; }

    internal bool IsBlocked { get; set; }

    internal bool IsDone => Completion?.IsCompleted == true;

    internal bool IsReady => !IsDone && !IsBlocked;

    /// <summary>
    /// Gives the scheduler the chance to let somebody else go first. Code that crosses a boundary where two actors can
    /// disagree calls it; outside a schedule it does nothing.
    /// </summary>
    /// <param name="point">What is about to be done, such as <c>lock:order-1</c>.</param>
    public static Task YieldAsync(string point)
        => _current.Value is { } actor ? actor.WaitForTurnAsync(point) : Task.CompletedTask;

    /// <summary>
    /// Lets the actor go on, and returns a task that ends at its next yield point or its end.
    /// </summary>
    internal Task GoOnAsync(CancellationToken cancellationToken)
    {
        _arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        if (Completion is null)
        {
            Completion = Task.Run(() =>
            {
                _current.Value = this;

                return _run(cancellationToken);
            }, CancellationToken.None);
        }
        else
        {
            _goOn.SetResult();
        }

        return WaitUntilItStopsAsync();
    }

    internal Task WaitUntilItStopsAsync()
        => Task.WhenAny(_arrived.Task, Completion);

    private Task WaitForTurnAsync(string point)
    {
        LastPoint = point;
        _goOn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var turn = _goOn.Task;
        _arrived.SetResult();

        return turn;
    }
}
