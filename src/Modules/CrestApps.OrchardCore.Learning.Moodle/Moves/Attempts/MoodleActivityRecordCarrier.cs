using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Moves what learners did in an activity, such as the attempts of a quiz. It belongs to their enrollment in the course.
/// </summary>
internal abstract class MoodleActivityRecordCarrier : IMoodleRecordCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleActivityRecordCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    protected MoodleActivityRecordCarrier(MoodleLearners learners)
    {
        Learners = learners;
    }

    /// <inheritdoc />
    public abstract string Kind { get; }

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Attempts;

    /// <inheritdoc />
    public virtual int BatchSize => 50;

    /// <summary>
    /// Gets the learners.
    /// </summary>
    protected MoodleLearners Learners { get; }

    /// <inheritdoc />
    public virtual bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(Kind);

    /// <inheritdoc />
    public virtual IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => context.Source.ReadAsync(Kind, cancellationToken);

    /// <inheritdoc />
    public virtual async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var activities = await MoodleActivities.GetAsync(context.Source);
        var courseIds = records.ToDictionary(record => record.Id, record => activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty)?.CourseId, StringComparer.Ordinal);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var items = await context.FindTargetsAsync(MoodleTables.CourseModules, records.Select(record => record.Get("coursemoduleid")), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, courseIds.Values, cancellationToken);
        var teachers = await MoodleTeachers.GetAsync(context.Source);
        var learners = await Learners.LoadAsync(records.Select(GetKey).Where(key => key.CourseId is not null && key.UserId is not null), cancellationToken);
        var plans = new List<MoodleCarryPlan>();
        var ready = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var activity = activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty);
            var plan = new MoodleCarryPlan(record) { GroupId = courseIds[record.Id], Label = activity?.Name };

            plans.Add(plan);

            if (Refuse(record) is { } reason)
            {
                plan.Skip(reason);

                continue;
            }

            if (!MoodleCarryContext.HasParent(plan, courses, courseIds[record.Id], MoodleReasons.ParentNotBrought, out _) ||
                !MoodleCarryContext.HasParent(plan, items, record.Get("coursemoduleid"), MoodleReasons.ActivityNotBrought, out var item) ||
                !MoodleCarryContext.HasParent(plan, people, record.Get("userid"), MoodleReasons.PersonNotBrought, out var person))
            {
                continue;
            }

            if (teachers.IsTeacher(context.Answers, courseIds[record.Id], record.Get("userid")))
            {
                plan.Target = person;
                plan.Skip(MoodleReasons.TeachesCourse);

                continue;
            }

            var learner = learners.GetValueOrDefault(GetKey(record));

            if (learner?.IsOfThisSite == true)
            {
                plan.Settle(ImportOutcome.Conflict, MoodleReasons.EnrolledHere);

                continue;
            }

            learner?.Accounts.Add((courseIds[record.Id], record.Get("userid")));
            plan.State = new MoodleActivityWork(item.Id, learner);
            ready.Add(plan);
        }

        await SettleAsync(context, ready, entries, cancellationToken);

        return plans;

        (string CourseId, string UserId) GetKey(MoodleRecord record)
            => (courses.GetValueOrDefault(courseIds[record.Id] ?? string.Empty).Id, people.GetValueOrDefault(record.Get("userid") ?? string.Empty).Id);
    }

    /// <inheritdoc />
    public virtual async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var group in plans.Where(plan => plan.IsWrite).GroupBy(plan => GetWork(plan).Learner))
        {
            if (group.Key.Enrollment is null)
            {
                // They did it once and are not enrolled in Moodle any more.
                Learners.Prepare(group.Key);
                await Learners.SaveAsync(context, group.Key, cancellationToken);
            }

            var attempts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var plan in group)
            {
                var work = GetWork(plan);
                var attempt = await CarryAsync(context, plan, work, cancellationToken);

                attempts[work.ItemId] = Math.Max(attempts.GetValueOrDefault(work.ItemId), attempt);
            }

            await CountAsync(context, group.Key, attempts, cancellationToken);
        }
    }

    /// <summary>
    /// Gets why a record is never moved.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The reason, one of <see cref="MoodleReasons"/>, or <see langword="null"/>.</returns>
    protected virtual string Refuse(MoodleRecord record)
        => null;

    /// <summary>
    /// Decides what becomes of the records whose course, activity and person are here.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="plans">The records, each with a <see cref="MoodleActivityWork"/>.</param>
    /// <param name="entries">What earlier runs made of them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that represents the work.</returns>
    protected abstract Task SettleAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, IReadOnlyDictionary<string, ImportLedgerEntry> entries, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a record.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="plan">The record.</param>
    /// <param name="work">Where it belongs. The learner has an enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Which attempt of the learner it is, or 0 when it is none.</returns>
    protected abstract Task<int> CarryAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleActivityWork work, CancellationToken cancellationToken);

    // The progress of a learner who went on here stays as it is, and so does the number of their attempts.
    private async Task CountAsync(MoodleCarryContext context, MoodleLearner learner, Dictionary<string, int> attempts, CancellationToken cancellationToken)
    {
        if (learner.IsChangedHere)
        {
            return;
        }

        var hasChanged = false;

        Learners.Prepare(learner);

        foreach (var (itemId, count) in attempts)
        {
            if (count <= (learner.Progress.Find(itemId)?.Attempts ?? 0))
            {
                continue;
            }

            var item = learner.GetItem(itemId);

            item.Attempts = count;
            item.State = item.State == CourseItemState.NotStarted ? CourseItemState.InProgress : item.State;
            hasChanged = true;
        }

        if (hasChanged)
        {
            await Learners.SaveAsync(context, learner, cancellationToken);
        }
    }

    /// <summary>
    /// Gets where a record belongs.
    /// </summary>
    /// <param name="plan">The record.</param>
    /// <returns>The work.</returns>
    protected static MoodleActivityWork GetWork(MoodleCarryPlan plan)
        => (MoodleActivityWork)plan.State;
}
