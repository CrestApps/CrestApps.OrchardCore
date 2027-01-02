using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Learning.Programs.Core.Services;

/// <content>
/// The runs of a rule. A preview and a run work out who is added and released in the same place, so what was shown is
/// what happens.
/// </content>
public sealed partial class DefaultRequiredLearningService
{
    // For a rule that has no number of days of its own.
    private const int DaysToDoAgain = 30;

    /// <inheritdoc/>
    public async Task<RequiredLearningRunPreview> PreviewRunAsync(string requirementId, CancellationToken cancellationToken = default)
    {
        var requirement = await FindByIdAsync(requirementId, cancellationToken);
        var target = FindTarget(requirement?.TargetKind);

        if (await FindProblemAsync(requirement, target, cancellationToken) is { } problem)
        {
            return new RequiredLearningRunPreview { Problem = problem };
        }

        var plan = await PlanAsync(requirement, target, _clock.UtcNow, cancellationToken);
        var required = new List<RequiredLearningRunPerson>();
        var toStart = new List<RequiredLearningRunPerson>();
        var toTell = new List<RequiredLearningRunPerson>();

        foreach (var addition in plan.Additions)
        {
            required.Add(await DescribeAsync(requirement, target, addition.UserId, addition.DueUtc, cancellationToken));
        }

        foreach (var assignment in plan.Kept.Where(assignment => assignment.IsOpen))
        {
            var person = await DescribeAsync(requirement, target, assignment.UserId, assignment.DueUtc, cancellationToken);

            if (person.Standing == RequiredLearningRunStanding.ToStart)
            {
                toStart.Add(person);
            }
            else if (person.Standing == RequiredLearningRunStanding.Assigned && assignment.RequiredNotifiedUtc is null)
            {
                // An earlier run stopped before it told them, so this one does.
                toTell.Add(person);
            }
        }

        return new RequiredLearningRunPreview
        {
            Covered = plan.Members.Count,
            Required = required,
            Released = plan.Released.Select(assignment => assignment.UserId).ToArray(),
            ToStart = toStart,
            ToTell = toTell,
        };
    }

    /// <inheritdoc/>
    public async Task<RequiredLearningRunResult> RunAsync(string requirementId, string actor, CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"LearningRequirement:{requirementId}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            _logger.LogWarning("A required learning rule is already running; this run is skipped.");

            return NotRun(S["The rule is being applied right now. Try again in a moment."]);
        }

        await using (locker)
        {
            var requirement = await FindByIdAsync(requirementId, cancellationToken);
            var target = FindTarget(requirement?.TargetKind);

            if (await FindProblemAsync(requirement, target, cancellationToken) is { } problem)
            {
                _logger.LogWarning("A required learning rule could not run; the run changed nothing.");

                return NotRun(problem);
            }

            var now = _clock.UtcNow;
            var plan = await PlanAsync(requirement, target, now, cancellationToken);

            await ApplyAsync(requirement, plan, now, cancellationToken);

            requirement.LastRunUtc = now;
            requirement.LastRunCovered = plan.Members.Count;
            await _requirements.UpdateAsync(requirement, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            // Starting a person on the target enrolls them, which commits the session: everything above is saved first.
            // Every open assignment whose target shows nothing is started, not only the ones added now, so a run that
            // was cut short, or a start that was refused, is finished by the next run.
            foreach (var id in (await _assignments.ListByRequirementAsync(requirement.ItemId, cancellationToken)).Where(assignment => assignment.IsOpen).Select(assignment => assignment.ItemId).ToArray())
            {
                await StartIfNeededAsync(requirement, target, id, actor, cancellationToken);
            }

            var changed = 0;

            foreach (var assignment in await _assignments.ListByRequirementAsync(requirement.ItemId, cancellationToken))
            {
                if (await RefreshAsync(requirement, target, assignment, cancellationToken))
                {
                    changed++;
                }
            }

            await _session.SaveChangesAsync(cancellationToken);

            return new RequiredLearningRunResult(plan.Members.Count, plan.Additions.Count, plan.Released.Count, changed);
        }
    }

    private static RequiredLearningRunResult NotRun(string problem)
        => new(0, 0, 0, 0, problem);

    // Why a rule can't be applied now, or null.
    private async Task<string> FindProblemAsync(LearningRequirement requirement, IRequiredLearningTarget target, CancellationToken cancellationToken)
    {
        if (requirement is null)
        {
            return S["The rule no longer exists."];
        }

        if (!requirement.Enabled)
        {
            return S["The rule is turned off, so it requires nothing of anyone."];
        }

        if (target is null)
        {
            return S["What the rule requires belongs to a feature that is turned off."];
        }

        if (string.IsNullOrEmpty(requirement.AudienceName))
        {
            return null;
        }

        // The audience was deleted, renamed or its feature turned off: releasing everyone now would require them
        // again, with new due dates and a second notice, when it comes back. The run fails instead.
        return _services.GetService<IUserAudienceService>() is { } audiences
            && (await audiences.ListAsync(cancellationToken)).Any(audience => string.Equals(audience.Name, requirement.AudienceName, StringComparison.OrdinalIgnoreCase))
            ? null
            : S["The audience '{0}' can't be found. Choose another one in the rule.", requirement.AudienceName];
    }

    // Works out who a run adds and releases, without changing anything.
    private async Task<RunPlan> PlanAsync(LearningRequirement requirement, IRequiredLearningTarget target, DateTime now, CancellationToken cancellationToken)
    {
        var members = await PreviewAsync(requirement, cancellationToken);
        var existing = new Dictionary<string, RequiredLearningAssignment>(StringComparer.Ordinal);
        var duplicates = new List<RequiredLearningAssignment>();

        // Two runs that overlapped may have made two assignments for one person: the earliest is kept and the others
        // are closed, so a person is never reminded twice.
        foreach (var group in (await _assignments.ListByRequirementAsync(requirement.ItemId, cancellationToken)).GroupBy(assignment => assignment.UserId, StringComparer.Ordinal))
        {
            var ordered = group.OrderBy(assignment => assignment.RequiredUtc).ThenBy(assignment => assignment.ItemId, StringComparer.Ordinal).ToArray();

            existing[group.Key] = ordered[0];
            duplicates.AddRange(ordered.Skip(1).Where(assignment => assignment.State != RequiredLearningState.NotRequired));
        }

        var additions = new List<RunAddition>();
        var kept = new List<RequiredLearningAssignment>();

        foreach (var userId in members)
        {
            if (!existing.TryGetValue(userId, out var assignment)
                || assignment.State == RequiredLearningState.NotRequired
                || await HasLapsedAsync(requirement, target, assignment, cancellationToken))
            {
                var due = await DueAsync(requirement, userId, now, cancellationToken);

                // The date the rule gives may be from the first time. Who has to do it again gets time for it, instead
                // of being overdue, and reported to the manager, on the day they are told.
                if (assignment is not null && due < now)
                {
                    due = await EndOfDayAsync((await LocalDayAsync(now)).AddDays(requirement.DueDays > 0 ? requirement.DueDays : DaysToDoAgain));
                }

                additions.Add(new RunAddition(userId, assignment, due));
            }
            else
            {
                kept.Add(assignment);
            }
        }

        var memberSet = members.ToHashSet(StringComparer.Ordinal);
        var released = existing.Values.Where(assignment => assignment.IsOpen && !memberSet.Contains(assignment.UserId)).OrderBy(assignment => assignment.UserId, StringComparer.Ordinal).ToArray();

        return new RunPlan(members, additions, kept, released, duplicates);
    }

    // A certificate that completed the learning can expire or be revoked; a completed course stays completed.
    private static async Task<bool> HasLapsedAsync(LearningRequirement requirement, IRequiredLearningTarget target, RequiredLearningAssignment assignment, CancellationToken cancellationToken)
        => assignment.State == RequiredLearningState.Completed
            && target.CanLapse
            && (await target.GetStatusAsync(requirement.TargetId, assignment.UserId, cancellationToken)).CompletedUtc is null;

    private async Task ApplyAsync(LearningRequirement requirement, RunPlan plan, DateTime now, CancellationToken cancellationToken)
    {
        foreach (var addition in plan.Additions)
        {
            if (addition.Assignment is not { } assignment)
            {
                await _assignments.CreateAsync(new RequiredLearningAssignment
                {
                    RequirementId = requirement.ItemId,
                    UserId = addition.UserId,
                    State = RequiredLearningState.Required,
                    RequiredUtc = now,
                    DueUtc = addition.DueUtc,
                }, cancellationToken);

                continue;
            }

            // Back in the audience, or what completed it has lapsed: required again, with a due date counted from today.
            assignment.State = RequiredLearningState.Required;
            assignment.RemovedUtc = null;
            assignment.CompletedUtc = null;
            assignment.RequiredUtc = now;
            assignment.DueUtc = addition.DueUtc;
            assignment.RemindersSent = [];
            assignment.EscalatedUtc = null;
            assignment.RequiredNotifiedUtc = null;
            assignment.OverdueNotifiedUtc = null;
            assignment.StartedUtc = null;
            assignment.StartError = null;
            assignment.ModifiedUtc = now;
            await _assignments.UpdateAsync(assignment, cancellationToken);
        }

        foreach (var assignment in plan.Duplicates.Concat(plan.Released))
        {
            assignment.State = RequiredLearningState.NotRequired;
            assignment.RemovedUtc = now;
            assignment.ModifiedUtc = now;
            await _assignments.UpdateAsync(assignment, cancellationToken);
        }
    }

    private static async Task<RequiredLearningRunPerson> DescribeAsync(LearningRequirement requirement, IRequiredLearningTarget target, string userId, DateTime? dueUtc, CancellationToken cancellationToken)
    {
        var status = await target.GetStatusAsync(requirement.TargetId, userId, cancellationToken);
        var standing = status.CompletedUtc is not null
            ? RequiredLearningRunStanding.Completed
            : status.Assigned ? RequiredLearningRunStanding.Assigned : RequiredLearningRunStanding.ToStart;

        return new RequiredLearningRunPerson(userId, dueUtc, standing);
    }

    // Starts one open assignment when its target shows nothing yet, records what the start did, and tells the person
    // the learning is required once, after it worked. A completion from before counts: nothing is started and nobody is
    // told; the refresh marks the assignment completed.
    private async Task StartIfNeededAsync(LearningRequirement requirement, IRequiredLearningTarget target, string assignmentId, string actor, CancellationToken cancellationToken)
    {
        var assignment = await _assignments.FindByIdAsync(assignmentId, cancellationToken);

        if (assignment is null || !assignment.IsOpen)
        {
            return;
        }

        var status = await target.GetStatusAsync(requirement.TargetId, assignment.UserId, cancellationToken);

        if (status.CompletedUtc is not null)
        {
            return;
        }

        if (!status.Assigned)
        {
            var started = await target.StartAsync(requirement.TargetId, assignment.UserId, assignment.DueUtc, assignment.ItemId, actor, cancellationToken);

            // Starting the target may commit the session: read the assignment again before changing it.
            assignment = await _assignments.FindByIdAsync(assignmentId, cancellationToken);

            if (!started.Succeeded)
            {
                assignment.StartError = started.Error ?? "Refused";
                assignment.ModifiedUtc = _clock.UtcNow;
                await _assignments.UpdateAsync(assignment, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);
                _logger.LogWarning("Required learning could not start the target of an assignment: {Error}", assignment.StartError);

                return;
            }
        }

        if (assignment.StartedUtc is not null && assignment.StartError is null && assignment.RequiredNotifiedUtc is not null)
        {
            return;
        }

        assignment.StartedUtc ??= _clock.UtcNow;
        assignment.StartError = null;

        var notify = assignment.RequiredNotifiedUtc is null;

        assignment.RequiredNotifiedUtc ??= _clock.UtcNow;
        assignment.ModifiedUtc = _clock.UtcNow;
        await _assignments.UpdateAsync(assignment, cancellationToken);

        // Marked before anyone is told, so a stop here never tells the person twice.
        await _session.SaveChangesAsync(cancellationToken);

        if (notify)
        {
            foreach (var observer in _services.GetServices<IRequiredLearningObserver>())
            {
                await observer.RequiredAsync(assignment, requirement, cancellationToken);
            }
        }
    }

    private async Task<DateTime?> DueAsync(LearningRequirement requirement, string userId, DateTime requiredUtc, CancellationToken cancellationToken)
    {
        DateOnly? dueDay = requirement.DueRule switch
        {
            RequiredLearningDueRule.FixedDate => requirement.DueDate,
            RequiredLearningDueRule.DaysAfterRequired => (await LocalDayAsync(requiredUtc)).AddDays(requirement.DueDays),
            RequiredLearningDueRule.DaysAfterHire => (await HireDateAsync(userId, cancellationToken) ?? await LocalDayAsync(requiredUtc)).AddDays(requirement.DueDays),
            _ => null,
        };

        if (dueDay is not { } day)
        {
            return null;
        }

        return await EndOfDayAsync(day);
    }

    // Due at the last second of the day in the site's time zone; enrollments keep due dates to the second.
    private Task<DateTime> EndOfDayAsync(DateOnly day)
        => _localClock.ConvertToUtcAsync(day.ToDateTime(new TimeOnly(23, 59, 59), DateTimeKind.Unspecified));

    private sealed record RunAddition(string UserId, RequiredLearningAssignment Assignment, DateTime? DueUtc);

    private sealed record RunPlan(
        IReadOnlyList<string> Members,
        IReadOnlyList<RunAddition> Additions,
        IReadOnlyList<RequiredLearningAssignment> Kept,
        IReadOnlyList<RequiredLearningAssignment> Released,
        IReadOnlyList<RequiredLearningAssignment> Duplicates);
}
