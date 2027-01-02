using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;

namespace CrestApps.OrchardCore.Projects.Core.Scheduling;

/// <summary>
/// The critical path scheduler. Working minutes are numbered from the project start (minute 0 is its first working
/// minute), a task with early start <c>ES</c> and duration <c>d</c> takes minutes <c>ES</c> to <c>ES + d - 1</c>, and
/// every rule is arithmetic on those numbers:
/// <list type="bullet">
/// <item>Forward pass, in dependency order: a task starts at the largest of the project start and each link's bound
/// (FS <c>EF(a) + lag</c>, SS <c>ES(a) + lag</c>, FF <c>EF(a) + lag - d</c>, SF <c>ES(a) + lag - d</c>). A pinned task
/// starts at its pin whatever its links say, and is flagged when they would have it start later.</item>
/// <item>Backward pass, successors first: a task's late finish is the smallest of the project finish and each link's
/// bound (FS <c>LS(b) - lag</c>, SS <c>LS(b) - lag + d</c>, FF <c>LF(b) - lag</c>, SF <c>LF(b) - lag + d</c>); a
/// pinned task's late start is at most its pin. Total slack is <c>LS - ES</c>; a task with none is critical.</item>
/// <item>Dates: a start shows the start of its first working minute, a finish the end of its last; a milestone shows
/// its point as a finish, except at the project start.</item>
/// </list>
/// A network with a cycle, a pin before the project start, a negative duration, an unknown or duplicate task or an
/// unknown link type is refused with no dates at all.
/// </summary>
public sealed class ProjectScheduler : IProjectScheduler
{
    /// <inheritdoc/>
    public ScheduleResult Schedule(ScheduleNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(network.Calendar);

        var tasks = network.Tasks ?? [];
        var count = tasks.Count;
        var indexOf = new Dictionary<string, int>(count, StringComparer.Ordinal);

        for (var i = 0; i < count; i++)
        {
            if (tasks[i]?.Id is null || !indexOf.TryAdd(tasks[i].Id, i))
            {
                return Refused(ProjectsConstants.ScheduleErrors.DuplicateTaskId, tasks[i]?.Id);
            }
        }

        if (FindRefusal(tasks, indexOf) is { } refusal)
        {
            return refusal;
        }

        var (predecessors, successors) = LinkTasks(tasks, indexOf);

        // What is never ready to be placed is on a cycle.
        var (order, unplaced) = Order(predecessors, successors);

        if (unplaced is { } onCycle)
        {
            return Refused(ProjectsConstants.ScheduleErrors.Cycle, tasks[onCycle].Id);
        }

        var timeline = new WorkingTimeline(network.Calendar, network.ProjectStart);
        var pins = new int?[count];

        for (var i = 0; i < count; i++)
        {
            if (tasks[i].PinnedStartLocal is { } pinned)
            {
                var pin = timeline.IndexAtOrAfter(pinned);

                if (pin < 0)
                {
                    return Refused(ProjectsConstants.ScheduleErrors.PinBeforeProjectStart, tasks[i].Id);
                }

                pins[i] = pin;
            }
        }

        var durations = tasks.Select(task => task.Minutes).ToArray();
        var (earlyStart, conflict, projectFinish) = FindEarlyStarts(order, predecessors, durations, pins);
        var lateStart = FindLateStarts(order, successors, durations, pins, projectFinish);
        var scheduled = new ScheduledTask[count];

        for (var i = 0; i < count; i++)
        {
            scheduled[i] = Place(timeline, tasks[i].Id, earlyStart[i], durations[i], lateStart[i], conflict[i]);
        }

        return new ScheduleResult
        {
            ProjectStartLocal = timeline.StartOfMinute(0),
            ProjectFinishLocal = count == 0 ? timeline.StartOfMinute(0) : scheduled.Max(task => task.FinishLocal),
            Tasks = scheduled,
            Phases = RollUp(network.Phases ?? [], tasks, scheduled),
        };
    }

    // Why the tasks can't be scheduled, or null: a negative duration, or a dependency that says nothing.
    private static ScheduleResult FindRefusal(IReadOnlyList<ScheduleTask> tasks, Dictionary<string, int> indexOf)
    {
        foreach (var task in tasks)
        {
            if (task.Minutes < 0)
            {
                return Refused(ProjectsConstants.ScheduleErrors.NegativeDuration, task.Id);
            }

            foreach (var link in task.DependsOn ?? [])
            {
                if (!Enum.IsDefined(link.Type))
                {
                    return Refused(ProjectsConstants.ScheduleErrors.UnknownDependencyType, task.Id);
                }

                if (link.TaskId is null || !indexOf.ContainsKey(link.TaskId))
                {
                    return Refused(ProjectsConstants.ScheduleErrors.UnknownPredecessor, task.Id);
                }
            }
        }

        return null;
    }

    // Links as (predecessor, successor, type, lag), and the successors of each task for the backward pass.
    private static (List<Link>[] Predecessors, List<Link>[] Successors) LinkTasks(IReadOnlyList<ScheduleTask> tasks, Dictionary<string, int> indexOf)
    {
        var count = tasks.Count;
        var predecessors = new List<Link>[count];
        var successors = new List<Link>[count];

        for (var i = 0; i < count; i++)
        {
            predecessors[i] = [];
            successors[i] = [];
        }

        for (var successor = 0; successor < count; successor++)
        {
            foreach (var dependency in tasks[successor].DependsOn ?? [])
            {
                var link = new Link(indexOf[dependency.TaskId], successor, dependency.Type, dependency.LagMinutes);

                predecessors[successor].Add(link);
                successors[link.Predecessor].Add(link);
            }
        }

        return (predecessors, successors);
    }

    // Kahn's algorithm: a task is ready once all its predecessors are placed. A task that is never ready is on a cycle.
    private static (int[] Order, int? OnCycle) Order(List<Link>[] predecessors, List<Link>[] successors)
    {
        var count = predecessors.Length;
        var inDegree = predecessors.Select(links => links.Count).ToArray();
        var order = new int[count];
        var placed = 0;
        var ready = new Queue<int>();

        for (var i = 0; i < count; i++)
        {
            if (inDegree[i] == 0)
            {
                ready.Enqueue(i);
            }
        }

        while (ready.TryDequeue(out var index))
        {
            order[placed++] = index;

            foreach (var link in successors[index])
            {
                if (--inDegree[link.Successor] == 0)
                {
                    ready.Enqueue(link.Successor);
                }
            }
        }

        return (order, placed < count ? Enumerable.Range(0, count).First(i => inDegree[i] > 0) : null);
    }

    // The forward pass: each task starts once its predecessors let it, or on its pinned day.
    private static (int[] EarlyStart, bool[] Conflict, int ProjectFinish) FindEarlyStarts(int[] order, List<Link>[] predecessors, int[] durations, int?[] pins)
    {
        var count = order.Length;
        var earlyStart = new int[count];
        var conflict = new bool[count];
        var projectFinish = 0;

        foreach (var index in order)
        {
            var start = 0;

            foreach (var link in predecessors[index])
            {
                var a = link.Predecessor;
                var bound = link.Type switch
                {
                    ProjectDependencyType.FinishToStart => earlyStart[a] + durations[a] + link.Lag,
                    ProjectDependencyType.StartToStart => earlyStart[a] + link.Lag,
                    ProjectDependencyType.FinishToFinish => earlyStart[a] + durations[a] + link.Lag - durations[index],
                    _ => earlyStart[a] + link.Lag - durations[index],
                };

                start = Math.Max(start, bound);
            }

            if (pins[index] is { } pin)
            {
                conflict[index] = start > pin;
                start = pin;
            }

            earlyStart[index] = start;
            projectFinish = Math.Max(projectFinish, start + durations[index]);
        }

        return (earlyStart, conflict, projectFinish);
    }

    // The backward pass: how late each task can start without moving the end of the project.
    private static int[] FindLateStarts(int[] order, List<Link>[] successors, int[] durations, int?[] pins, int projectFinish)
    {
        var count = order.Length;
        var lateStart = new int[count];

        for (var position = count - 1; position >= 0; position--)
        {
            var index = order[position];
            var lateFinish = projectFinish;

            foreach (var link in successors[index])
            {
                var b = link.Successor;
                var bound = link.Type switch
                {
                    ProjectDependencyType.FinishToStart => lateStart[b] - link.Lag,
                    ProjectDependencyType.StartToStart => lateStart[b] - link.Lag + durations[index],
                    ProjectDependencyType.FinishToFinish => lateStart[b] + durations[b] - link.Lag,
                    _ => lateStart[b] + durations[b] - link.Lag + durations[index],
                };

                lateFinish = Math.Min(lateFinish, bound);
            }

            var late = lateFinish - durations[index];

            lateStart[index] = pins[index] is { } pin ? Math.Min(pin, late) : late;
        }

        return lateStart;
    }

    // A task on the calendar, from its working minutes.
    private static ScheduledTask Place(WorkingTimeline timeline, string taskId, int start, int duration, int lateStart, bool isConflict)
    {
        var finish = start + duration;
        DateTime startLocal;
        DateTime finishLocal;

        if (duration == 0)
        {
            startLocal = finishLocal = start == 0 ? timeline.StartOfMinute(0) : timeline.EndOfMinute(start - 1);
        }
        else
        {
            startLocal = timeline.StartOfMinute(start);
            finishLocal = timeline.EndOfMinute(finish - 1);
        }

        var slack = lateStart - start;

        return new ScheduledTask
        {
            Id = taskId,
            StartLocal = startLocal,
            FinishLocal = finishLocal,
            EarlyStart = start,
            EarlyFinish = finish,
            LateStart = lateStart,
            TotalSlackMinutes = slack,
            Critical = slack <= 0,
            PinConflict = isConflict,
        };
    }

    // A phase covers every task under it, directly or through nested phases.
    private static List<ScheduledPhase> RollUp(IReadOnlyList<SchedulePhase> phases, IReadOnlyList<ScheduleTask> tasks, ScheduledTask[] scheduled)
    {
        var parentOf = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var phase in phases)
        {
            if (phase?.Id is not null)
            {
                parentOf[phase.Id] = phase.ParentId;
            }
        }

        var rollups = phases.Where(phase => phase?.Id is not null)
            .GroupBy(phase => phase.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => new ScheduledPhase { Id = group.Key }, StringComparer.Ordinal);

        for (var i = 0; i < tasks.Count; i++)
        {
            var phaseId = tasks[i].PhaseId;
            var seen = new HashSet<string>(StringComparer.Ordinal);

            while (phaseId is not null && seen.Add(phaseId) && rollups.TryGetValue(phaseId, out var rollup))
            {
                rollup.EffortMinutes += tasks[i].Minutes;

                if (rollup.StartLocal is null || scheduled[i].StartLocal < rollup.StartLocal)
                {
                    rollup.StartLocal = scheduled[i].StartLocal;
                }

                if (rollup.FinishLocal is null || scheduled[i].FinishLocal > rollup.FinishLocal)
                {
                    rollup.FinishLocal = scheduled[i].FinishLocal;
                }

                parentOf.TryGetValue(phaseId, out phaseId);
            }
        }

        return [.. phases.Where(phase => phase?.Id is not null).Select(phase => rollups[phase.Id])];
    }

    private static ScheduleResult Refused(string error, string taskId)
        => new() { Error = error, ErrorTaskId = taskId };

    private readonly record struct Link(int Predecessor, int Successor, ProjectDependencyType Type, int Lag);
}
