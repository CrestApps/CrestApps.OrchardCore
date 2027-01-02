using System.Reflection;
using CrestApps.OrchardCore.Testing.Simulation;
using NCrontab;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Runs the background tasks of the site on their schedule, in virtual time: each in a scope of its own and with its lock, as
/// the host does. They are found from their registration, so a task that is missing is missing here too.
/// </summary>
public sealed class ScheduledWork
{
    private readonly SimulatedSite _site;
    private readonly SimulationRandom _random;
    private readonly SimulationTrace _trace;
    private List<ScheduledTask> _tasks = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduledWork"/> class.
    /// </summary>
    /// <param name="site">The site.</param>
    /// <param name="random">Where the order of the tasks comes from.</param>
    /// <param name="trace">What happened.</param>
    public ScheduledWork(SimulatedSite site, SimulationRandom random, SimulationTrace trace)
    {
        _site = site;
        _random = random;
        _trace = trace;
    }

    /// <summary>
    /// Gets or sets the names of tasks that don't run, to see what a site without them does.
    /// </summary>
    public IReadOnlySet<string> Stopped { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    internal Action<string, long> OnMeasured { get; set; }

    /// <summary>
    /// Gets the names of the tasks that were found.
    /// </summary>
    public IReadOnlyCollection<string> Names => [.. _tasks.Select(task => task.Name)];

    /// <summary>
    /// Finds the tasks.
    /// </summary>
    public async Task DiscoverAsync()
    {
        var now = _site.Queue.Clock.GetUtcNow().UtcDateTime;

        _tasks = await _site.InScopeAsync(services => Task.FromResult(services.GetServices<IBackgroundTask>()
            .Select(task => task.GetType())
            .Distinct()
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .Select(type =>
            {
                var attribute = type.GetCustomAttribute<BackgroundTaskAttribute>() ?? new BackgroundTaskAttribute();
                var schedule = CrontabSchedule.Parse(string.IsNullOrEmpty(attribute.Schedule) ? "*/5 * * * *" : attribute.Schedule);

                return new ScheduledTask(type, type.Name, attribute, schedule) { NextUtc = schedule.GetNextOccurrence(now) };
            })
            .ToList()));
    }

    /// <summary>
    /// Runs every task that is due, one after the other, in an order the seed decides.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task RunDueAsync(CancellationToken cancellationToken)
    {
        var now = _site.Queue.Clock.GetUtcNow().UtcDateTime;
        var due = _tasks.Where(task => task.NextUtc <= now).ToList();

        foreach (var task in _random.Stream("task-order").Shuffle(due))
        {
            task.NextUtc = task.Schedule.GetNextOccurrence(now);

            if (!Stopped.Contains(task.Name))
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                await RunAsync(task, cancellationToken);
                OnMeasured?.Invoke(task.Name, started);
            }
        }
    }

    private Task RunAsync(ScheduledTask task, CancellationToken cancellationToken)
        => _site.InScopeAsync(async services =>
        {
            var (locker, isLocked) = task.Attribute.LockTimeout > 0 && task.Attribute.LockExpiration > 0
                ? await services.GetRequiredService<IDistributedLock>().TryAcquireLockAsync(
                    $"{task.Type.FullName}_LOCK",
                    TimeSpan.FromMilliseconds(task.Attribute.LockTimeout),
                    TimeSpan.FromMilliseconds(task.Attribute.LockExpiration))
                : (null, true);

            if (!isLocked)
            {
                _trace.Add(_site.Queue.Clock.GetUtcNow(), "task-skipped", task.Name);

                return;
            }

            await using var held = locker;
            var work = services.GetServices<IBackgroundTask>().First(item => item.GetType() == task.Type);

            try
            {
                await work.DoWorkAsync(services, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The host logs it and carries on; here it is part of what happened.
                _trace.Add(_site.Queue.Clock.GetUtcNow(), "task-failed", $"{task.Name} {exception.GetType().Name}");
            }
        });

    private sealed record ScheduledTask(Type Type, string Name, BackgroundTaskAttribute Attribute, CrontabSchedule Schedule)
    {
        public DateTime NextUtc { get; set; }
    }
}
