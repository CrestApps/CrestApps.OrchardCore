using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Carries a kind of record about a person in a course onto their enrollment.
/// </summary>
internal abstract class MoodleLearnerCarrier : IMoodleRecordCarrier
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleLearnerCarrier"/> class.
    /// </summary>
    /// <param name="learners">Reads and writes enrollments.</param>
    protected MoodleLearnerCarrier(MoodleLearners learners)
    {
        Learners = learners;
    }

    /// <inheritdoc />
    public abstract string Kind { get; }

    /// <inheritdoc />
    public abstract int Order { get; }

    /// <summary>
    /// Gets what reads and writes the enrollments.
    /// </summary>
    protected MoodleLearners Learners { get; }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        await PrepareAsync(context, records, cancellationToken);

        var courseIds = records.ToDictionary(record => record.Id, GetCourseId, StringComparer.Ordinal);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, courseIds.Values, cancellationToken);
        var teachers = await MoodleTeachers.GetAsync(context.Source);
        var learners = await Learners.LoadAsync(records.Select(record => GetKey(record, courseIds, people, courses)).Where(key => key.CourseId is not null && key.UserId is not null), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { GroupId = courseIds[record.Id] };

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, courses, courseIds[record.Id], MoodleReasons.ParentNotBrought, out _) ||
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

            var learner = learners.GetValueOrDefault(GetKey(record, courseIds, people, courses));

            learner?.Accounts.Add((courseIds[record.Id], record.Get("userid")));

            if (Describe(plan, learner) is { } hash)
            {
                plan.State = learner;
                Settle(plan, entries.GetValueOrDefault(record.Id), learner, MoodleHash.Of(hash));
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var group in plans.Where(plan => plan.IsWrite).GroupBy(plan => (MoodleLearner)plan.State))
        {
            Learners.Prepare(group.Key);

            foreach (var plan in group)
            {
                Apply(plan, group.Key);
            }

            await Learners.SaveAsync(context, group.Key, cancellationToken);

            foreach (var plan in group)
            {
                plan.Target = new RecordRef(MoodleTargetKinds.Enrollment, group.Key.Enrollment.ItemId);
            }
        }
    }

    /// <summary>
    /// Gets the course of a record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The course in Moodle, or <see langword="null"/>.</returns>
    protected abstract string GetCourseId(MoodleRecord record);

    /// <summary>
    /// Looks up what the records of a batch need.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="records">The records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that ends when everything is there.</returns>
    protected virtual Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <summary>
    /// Says what a record carries, or settles the plan when it carries nothing.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="learner">The learner, or <see langword="null"/> when the person or the course is still to be made.</param>
    /// <returns>The values that are carried, or <see langword="null"/> when the plan is settled.</returns>
    protected abstract IEnumerable<string> Describe(MoodleCarryPlan plan, MoodleLearner learner);

    /// <summary>
    /// Writes a record on the enrollment of its learner.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="learner">The learner, who has an enrollment.</param>
    protected abstract void Apply(MoodleCarryPlan plan, MoodleLearner learner);

    private static (string CourseId, string UserId) GetKey(MoodleRecord record, Dictionary<string, string> courseIds, IReadOnlyDictionary<string, RecordRef> people, IReadOnlyDictionary<string, RecordRef> courses)
        => (courses.GetValueOrDefault(courseIds[record.Id] ?? string.Empty).Id, people.GetValueOrDefault(record.Get("userid") ?? string.Empty).Id);

    private static void Settle(MoodleCarryPlan plan, ImportLedgerEntry entry, MoodleLearner learner, string hash)
    {
        var reason = plan.Reason;

        plan.SourceHash = hash;

        if (learner?.Enrollment is { } enrollment)
        {
            plan.Target = new RecordRef(MoodleTargetKinds.Enrollment, enrollment.ItemId);
        }

        var isKnown = entry is { Target.IsEmpty: false };

        if (learner?.IsOfThisSite == true)
        {
            plan.Settle(ImportOutcome.Conflict, MoodleReasons.EnrolledHere);
        }
        else if (isKnown && learner.Enrollment is null)
        {
            plan.Target = entry.Target;
            plan.Settle(ImportOutcome.Conflict, MoodleReasons.DeletedHere);
        }
        else if (isKnown && entry.SourceHash == hash)
        {
            plan.Settle(ImportOutcome.Unchanged);
        }
        else if (learner?.IsChangedHere == true)
        {
            // The learner went on here, and what they did since counts.
            plan.Settle(ImportOutcome.Conflict, MoodleReasons.ChangedHere);
        }
        else
        {
            plan.Outcome = isKnown ? ImportOutcome.Updated : ImportOutcome.Created;
            plan.Reason = reason;
        }
    }
}
