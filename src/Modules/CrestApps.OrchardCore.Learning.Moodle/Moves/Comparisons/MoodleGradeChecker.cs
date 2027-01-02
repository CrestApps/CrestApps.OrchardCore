using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;
using CrestApps.OrchardCore.Records;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the grades people have in Moodle with those here.
/// </summary>
internal sealed class MoodleGradeChecker : MoodleLearnerChecker
{
    private MoodleGradeBooks _books;
    private IReadOnlyDictionary<string, RecordRef> _items;

    public MoodleGradeChecker(
        EnrollmentStore enrollments,
        EnrollmentProgressStore progress,
        IClock clock,
        ILocalClock localClock)
        : base(enrollments, progress, clock, localClock)
    {
    }

    public override string Kind => MoodleTables.Grades;

    public override int Order => MoodleStageOrder.Grades;

    protected override async Task PrepareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
    {
        _books = await MoodleGradeBooks.GetAsync(context.Source);
        _items = await context.FindTargetsAsync(MoodleTables.GradeItems, records.Select(GetSubject), cancellationToken);
    }

    protected override string GetSubject(MoodleRecord record)
        => record.Get("itemid");

    protected override void Compare(MoodleCarryContext context, MoodleRecord record, MoodleComparison comparison, Enrollment enrollment, EnrollmentProgress progress)
    {
        var item = _books.Find(GetSubject(record));
        var percent = item is null ? null : MoodleGrades.GetPercent(item, record);

        if (item?.IsCourse == true)
        {
            comparison.Percent(MoodleComparedFields.Grade, percent, enrollment.Grade);

            return;
        }

        comparison.Percent(MoodleComparedFields.Score, percent, progress.Find(_items.GetValueOrDefault(GetSubject(record) ?? string.Empty).Id)?.Score);
    }
}
