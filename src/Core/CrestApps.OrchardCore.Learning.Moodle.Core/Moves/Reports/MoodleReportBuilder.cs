using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Makes the report of a run from the totals of the ledger, so its numbers and the ones of the ledger can't differ.
/// </summary>
public sealed class MoodleReportBuilder
{
    // Each has a record here that says the same, so nothing is lost.
    private static readonly HashSet<string> _covered = new(StringComparer.Ordinal)
    {
        MoodleReasons.SystemAccount,
        MoodleReasons.PartOfCourse,
        MoodleReasons.PartOfActivity,
        MoodleReasons.CategoryTotal,
        MoodleReasons.NotGraded,
        MoodleReasons.LearnerRole,
        MoodleReasons.TeachesCourse,
        MoodleReasons.EnrolledHere,
        MoodleReasons.NothingHandedIn,
        MoodleReasons.NoTeamMembers,
    };

    private readonly MoodleReportText _text;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReportBuilder"/> class.
    /// </summary>
    /// <param name="text">The sentences of the report.</param>
    public MoodleReportBuilder(MoodleReportText text)
    {
        _text = text;
    }

    /// <summary>
    /// Makes the report.
    /// </summary>
    /// <param name="totals">The totals of the run.</param>
    /// <param name="courses">The names of the courses by their ids in Moodle.</param>
    /// <param name="order">The kinds in the order of the run.</param>
    /// <param name="review">What people marked as done, or <see langword="null"/>.</param>
    /// <returns>The report.</returns>
    public MoodleReport Build(IReadOnlyCollection<ImportLedgerTotal> totals, IDictionary<string, string> courses, IReadOnlyList<string> order, MoodleReview review = null)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(courses);
        ArgumentNullException.ThrowIfNull(order);

        var places = GetPlaces(order);
        var fromMoodle = totals.Where(total => !MoodleLedgerKinds.IsOurs(total.SourceKind)).ToList();

        return new MoodleReport
        {
            Counts = Count(fromMoodle),
            Kinds =
            [
                .. totals
                    .Where(total => !MoodleLedgerKinds.IsNote(total.SourceKind))
                    .GroupBy(total => total.SourceKind, StringComparer.Ordinal)
                    .OrderBy(group => places.GetValueOrDefault(group.Key, int.MaxValue))
                    .Select(group => new MoodleReportKind(group.Key, _text.DescribeKind(group.Key), !MoodleLedgerKinds.IsOurs(group.Key), Count(group))),
            ],
            Courses =
            [
                .. fromMoodle
                    .Where(total => total.GroupId is not null && courses.ContainsKey(total.GroupId))
                    .GroupBy(total => total.GroupId, StringComparer.Ordinal)
                    .Select(group => new MoodleReportCourse(group.Key, courses[group.Key], Count(group)))
                    .OrderBy(course => course.Title, StringComparer.CurrentCultureIgnoreCase),
            ],
            Reasons =
            [
                .. totals
                    .Where(total => !string.IsNullOrEmpty(total.ReasonCode))
                    .GroupBy(total => (total.SourceKind, total.ReasonCode, Effect: GetEffect(total)))
                    .Select(group => new MoodleReportReason(
                        group.Key.SourceKind,
                        _text.DescribeKind(group.Key.SourceKind),
                        group.Key.ReasonCode,
                        _text.DescribeReason(group.Key.SourceKind, group.Key.ReasonCode),
                        group.Key.Effect,
                        group.Sum(total => total.Count)))
                    .OrderByDescending(reason => reason.Count)
                    .ThenBy(reason => places.GetValueOrDefault(reason.Kind, int.MaxValue))
                    .ThenBy(reason => reason.Code, StringComparer.Ordinal),
            ],
            Todos =
            [
                .. totals
                    .Where(total => _text.Advise(total.ReasonCode) is not null)
                    .GroupBy(total => (total.SourceKind, total.ReasonCode))
                    .OrderBy(group => places.GetValueOrDefault(group.Key.SourceKind, int.MaxValue))
                    .ThenBy(group => group.Key.ReasonCode, StringComparer.Ordinal)
                    .Select(group => new MoodleTodoGroup(
                        group.Key.SourceKind,
                        _text.DescribeKind(group.Key.SourceKind),
                        group.Key.ReasonCode,
                        _text.DescribeReason(group.Key.SourceKind, group.Key.ReasonCode),
                        _text.Advise(group.Key.ReasonCode),
                        ToTodos(group, courses, review))),
            ],
        };
    }

    private static Dictionary<string, double> GetPlaces(IReadOnlyList<string> order)
    {
        var places = order.Select((kind, place) => (kind, place)).ToDictionary(pair => pair.kind, pair => (double)pair.place, StringComparer.Ordinal);

        // These are read with another kind, and come right after it.
        foreach (var (kind, parent, after) in new[]
        {
            (MoodleTables.CourseModules, MoodleTables.Courses, 0.1),
            (MoodleLedgerKinds.CourseNotes, MoodleTables.Courses, 0.2),
            (MoodleLedgerKinds.GradingNotes, MoodleLedgerKinds.Gradebooks, 0.1),
        })
        {
            if (places.TryGetValue(parent, out var place))
            {
                places.TryAdd(kind, place + after);
            }
        }

        return places;
    }

    private static List<MoodleTodo> ToTodos(IEnumerable<ImportLedgerTotal> totals, IDictionary<string, string> courses, MoodleReview review)
        => [
            .. totals
                .GroupBy(total => total.GroupId is not null && courses.ContainsKey(total.GroupId) ? total.GroupId : null, StringComparer.Ordinal)
                .Select(group =>
                {
                    var first = group.First();
                    var todo = new MoodleTodo
                    {
                        Kind = first.SourceKind,
                        Code = first.ReasonCode,
                        CourseId = group.Key,
                        CourseTitle = group.Key is null ? null : courses[group.Key],
                        Count = group.Sum(total => total.Count),
                    };

                    // A later run that finds more of it opens it again.
                    todo.Mark = review?.FindMark(todo.Key) is { } mark && mark.Count >= todo.Count ? mark : null;

                    return todo;
                })
                .OrderBy(todo => todo.CourseTitle, StringComparer.CurrentCultureIgnoreCase),
        ];

    private static MoodleReportCounts Count(IEnumerable<ImportLedgerTotal> totals)
    {
        var counts = new MoodleReportCounts();

        foreach (var total in totals)
        {
            counts.Add(GetEffect(total), total.Count);
        }

        return counts;
    }

    private static MoodleReportEffect GetEffect(ImportLedgerTotal total)
        => total.Outcome switch
        {
            ImportOutcome.Failed => MoodleReportEffect.Failed,
            ImportOutcome.Conflict => MoodleReportEffect.Undecided,
            ImportOutcome.NotCarried => total.ReasonCode is not null && _covered.Contains(total.ReasonCode) ? MoodleReportEffect.Covered : MoodleReportEffect.LeftOut,
            _ => MoodleReportEffect.Carried,
        };
}
