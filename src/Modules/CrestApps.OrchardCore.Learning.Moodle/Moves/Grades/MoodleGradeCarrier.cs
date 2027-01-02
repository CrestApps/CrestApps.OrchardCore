using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Carries the scores of a person and their final grade in a course, as Moodle recorded them.
/// </summary>
internal sealed class MoodleGradeCarrier : MoodleLearnerCarrier
{
    private MoodleGradeBooks _books;
    private IReadOnlyDictionary<string, RecordRef> _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGradeCarrier"/> class.
    /// </summary>
    /// <param name="learners">Reads and writes enrollments.</param>
    public MoodleGradeCarrier(MoodleLearners learners)
        : base(learners)
    {
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.Grades;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Grades;

    /// <inheritdoc />
    protected override async Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
    {
        _books = await MoodleGradeBooks.GetAsync(context.Source);
        _items = await context.FindTargetsAsync(MoodleTables.GradeItems, records.Select(record => record.Get("itemid")), cancellationToken);
    }

    /// <inheritdoc />
    protected override string GetCourseId(MoodleRecord record)
        => _books.Find(record.Get("itemid"))?.CourseId;

    /// <inheritdoc />
    protected override IEnumerable<string> Describe(MoodleCarryPlan plan, MoodleLearner learner)
    {
        var grade = plan.Record;
        var item = _books.Find(grade.Get("itemid"));

        plan.Label = item.Name;

        if (MoodleGrades.GetPercent(item, grade) is null)
        {
            plan.Skip(MoodleReasons.NotGraded);

            return null;
        }

        if (item.IsCategory)
        {
            plan.Skip(MoodleGrades.IsOverridden(grade) ? MoodleReasons.CategoryOverridden : MoodleReasons.CategoryTotal);

            return null;
        }

        if (!MoodleCarryContext.HasParent(plan, _items, item.Id, item.IsManual ? MoodleReasons.GradeItemNotBrought : MoodleReasons.ActivityNotBrought, out _))
        {
            return null;
        }

        if (item.Number > 0)
        {
            // An activity has one score here. Moodle gives some of them a second grade, or one per outcome.
            plan.Skip(MoodleReasons.SecondGrade);

            return null;
        }

        if (MoodleGrades.IsOverridden(grade))
        {
            plan.Reason = new(MoodleReasons.ScoreOverridden);
        }
        else if (MoodleGrades.IsExcluded(grade))
        {
            plan.Reason = new(MoodleReasons.ScoreExcluded);
        }

        return [item.Id, grade.Get("finalgrade"), grade.Get("rawgrademin"), grade.Get("rawgrademax"), grade.Get("timemodified"), grade.Get("overridden"), grade.Get("excluded"), grade.Get("feedback")];
    }

    /// <inheritdoc />
    protected override void Apply(MoodleCarryPlan plan, MoodleLearner learner)
    {
        var grade = plan.Record;
        var item = _books.Find(grade.Get("itemid"));
        var percent = MoodleGrades.GetPercent(item, grade);

        if (item.IsCourse)
        {
            var passMark = learner.Outline?.Course.TryGet<CoursePart>(out var part) == true ? part.PassMark : null;

            learner.Enrollment.Grade = percent;
            learner.Enrollment.Passed = (item.PassPercent ?? passMark) is { } mark ? percent >= mark : null;

            return;
        }

        var progress = learner.GetItem(_items[item.Id].Id);
        var gradedUtc = grade.GetTimeUtc("timemodified") ?? grade.GetTimeUtc("timecreated");

        progress.Score = percent;
        progress.Passed = item.PassPercent is { } needed ? percent >= needed : progress.Passed;
        progress.FirstAccessUtc ??= gradedUtc;
        progress.LastAccessUtc ??= gradedUtc;

        if (item.IsManual)
        {
            progress.State = CourseItemState.Completed;
            progress.CompletedUtc = gradedUtc;
            progress.CompletionReason = MoodleQuestionMapper.Plain(grade.Get("feedback"));
        }
        else if (progress.State == CourseItemState.NotStarted)
        {
            progress.State = CourseItemState.InProgress;
        }
    }
}
