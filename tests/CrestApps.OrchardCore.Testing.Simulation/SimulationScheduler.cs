namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Runs several actors one at a time between their yield points, in an order the seed decides or a schedule gives. This is
/// how two servers, or two people, that do something at the same moment are repeated exactly.
/// </summary>
public sealed class SimulationScheduler
{
    private readonly List<SimulationActor> _actors = [];
    private readonly List<ScheduleStep> _steps = [];
    private readonly SimulationRandom _random;
    private readonly IReadOnlyList<ScheduleStep> _schedule;
    private readonly SimulationSchedulerOptions _options;
    private readonly SimulationQueue _queue;
    private int _position;
    private SimulationActor _last;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulationScheduler"/> class that draws the order.
    /// </summary>
    /// <param name="random">Where the order is drawn from.</param>
    /// <param name="queue">The virtual time actors may wait for, or <see langword="null"/>. It moves only when nobody can
    /// go on.</param>
    /// <param name="options">How long the scheduler waits.</param>
    public SimulationScheduler(SimulationRandom random, SimulationQueue queue = null, SimulationSchedulerOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(random);

        _random = random;
        _queue = queue;
        _options = options ?? new SimulationSchedulerOptions();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulationScheduler"/> class that follows a schedule. A step whose
    /// actor can't go on is skipped, and after the last step each actor goes on until it ends, so a shortened schedule is
    /// one with fewer switches.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="queue">The virtual time actors may wait for, or <see langword="null"/>.</param>
    /// <param name="options">How long the scheduler waits.</param>
    public SimulationScheduler(IReadOnlyList<ScheduleStep> schedule, SimulationQueue queue = null, SimulationSchedulerOptions options = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        _schedule = schedule;
        _queue = queue;
        _options = options ?? new SimulationSchedulerOptions();
    }

    /// <summary>
    /// Gets the choices that were made, as a schedule that makes them again.
    /// </summary>
    public IReadOnlyList<ScheduleStep> Steps => _steps;

    /// <summary>
    /// Adds an actor.
    /// </summary>
    /// <param name="name">A name no other actor of the run has.</param>
    /// <param name="run">What it does.</param>
    public void Add(string name, Func<CancellationToken, Task> run)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(run);

        if (_actors.Exists(actor => actor.Name == name))
        {
            throw new ArgumentException($"There is an actor '{name}' already.", nameof(name));
        }

        _actors.Add(new SimulationActor(name, run));
    }

    /// <summary>
    /// Runs every actor to its end.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="SimulationStuckException">Thrown when the actors wait for each other, or one never ends.</exception>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        while (_actors.Exists(actor => !actor.IsDone))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_steps.Count >= _options.MaximumSteps)
            {
                throw new SimulationStuckException($"After {_steps.Count} steps somebody is still not done: {Describe(actor => !actor.IsDone)}.");
            }

            var ready = _actors.FindAll(actor => actor.IsReady);

            if (ready.Count == 0)
            {
                await WaitForAnyoneAsync(cancellationToken);

                continue;
            }

            var (actor, isKnownToBlock) = Choose(ready);
            var point = actor.LastPoint;
            var stop = actor.GoOnAsync(cancellationToken);
            var wait = _schedule is not null && _position > 0 && !isKnownToBlock ? _options.StuckAfter : _options.BlockedAfter;
            actor.IsBlocked = !await EndsWithinAsync(stop, wait);
            _steps.Add(new ScheduleStep(actor.Name, point, actor.IsBlocked));
            _last = actor;

            // What the actor did may have let blocked ones go on. Each gets the time to show it, so that the next choice is
            // made from the same actors every time.
            foreach (var other in _actors.Where(other => other.IsBlocked && other != actor))
            {
                other.IsBlocked = !await EndsWithinAsync(other.WaitUntilItStopsAsync(), _options.BlockedAfter);
            }
        }

        await Task.WhenAll(_actors.Select(actor => actor.Completion));
    }

    private (SimulationActor Actor, bool IsKnownToBlock) Choose(List<SimulationActor> ready)
    {
        if (_schedule is null)
        {
            return (_random.Pick(ready), false);
        }

        while (_position < _schedule.Count)
        {
            var step = _schedule[_position++];

            if (ready.Find(actor => actor.Name == step.Actor) is { } next)
            {
                return (next, step.IsBlocked);
            }
        }

        return (ready.Contains(_last) ? _last : ready[0], true);
    }

    private async Task WaitForAnyoneAsync(CancellationToken cancellationToken)
    {
        var blocked = _actors.FindAll(actor => actor.IsBlocked && !actor.IsDone);

        if (_queue?.NextAt is not null)
        {
            await _queue.RunNextAsync(cancellationToken);
        }
        else if (!await EndsWithinAsync(Task.WhenAny(blocked.Select(actor => actor.WaitUntilItStopsAsync())), _options.StuckAfter))
        {
            throw new SimulationStuckException($"Everybody waits for somebody else: {Describe(actor => actor.IsBlocked)}.");
        }

        foreach (var actor in blocked)
        {
            actor.IsBlocked = !await EndsWithinAsync(actor.WaitUntilItStopsAsync(), _options.BlockedAfter);
        }
    }

    private string Describe(Predicate<SimulationActor> which)
        => string.Join(", ", _actors.FindAll(which).Select(actor => $"'{actor.Name}' after '{actor.LastPoint}'"));

    private static async Task<bool> EndsWithinAsync(Task task, TimeSpan wait)
    {
        if (task.IsCompleted)
        {
            return true;
        }

        using var cancellation = new CancellationTokenSource();
        var isDone = await Task.WhenAny(task, Task.Delay(wait, cancellation.Token)) == task;
        await cancellation.CancelAsync();

        return isDone;
    }
}
