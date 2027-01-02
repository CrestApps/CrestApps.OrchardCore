using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the score each learner has in a quiz: what the attempts here give together by the rule of the quiz, next to
/// what Moodle worked out from its attempts.
/// </summary>
internal sealed class MoodleQuizGradeChecker : MoodleRecordChecker
{
    private readonly MoodleLearners _learners;
    private readonly MoodleSurveyItems _items;
    private readonly MoodleResponses _responses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleQuizGradeChecker"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="items">The quizzes.</param>
    /// <param name="responses">The responses.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleQuizGradeChecker(
        MoodleLearners learners,
        MoodleSurveyItems items,
        MoodleResponses responses,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _learners = learners;
        _items = items;
        _responses = responses;
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.QuizGrades;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.QuizGrades;

    // The score of a quiz is worked out from the attempts, so the ledger has no entry for it. The enrollment of the
    // learner is where it belongs.
    /// <inheritdoc />
    protected override async Task<IReadOnlyDictionary<string, ImportLedgerEntry>> FindEntriesAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
    {
        var activities = await MoodleActivities.GetAsync(context.Source);
        var teachers = await MoodleTeachers.GetAsync(context.Source);
        var items = await context.FindAsync(MoodleTables.CourseModules, records.Select(record => record.Get("coursemoduleid")), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var courses = await context.FindTargetsAsync(MoodleTables.Courses, records.Select(record => activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty)?.CourseId), cancellationToken);
        var learners = await _learners.LoadAsync(
            records.Select(GetKey).Where(key => key.CourseId is not null && key.UserId is not null),
            cancellationToken);
        var entries = new Dictionary<string, ImportLedgerEntry>(StringComparer.Ordinal);

        foreach (var record in records)
        {
            var activity = activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty);

            if (items.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty) is not { } item)
            {
                continue;
            }

            var entry = new ImportLedgerEntry { GroupId = activity?.CourseId, Label = activity?.Name, Outcome = ImportOutcome.Matched };

            entries[record.Id] = entry;

            if (!item.Outcome.IsCarried())
            {
                Skip(entry, MoodleReasons.ActivityNotBrought);
            }
            else if (!people.ContainsKey(record.Get("userid") ?? string.Empty))
            {
                Skip(entry, MoodleReasons.PersonNotBrought);
            }
            else if (teachers.IsTeacher(context.Answers, activity?.CourseId, record.Get("userid")))
            {
                Skip(entry, MoodleReasons.TeachesCourse);
            }
            else if (learners.GetValueOrDefault(GetKey(record)) is { Enrollment: { } enrollment } learner)
            {
                if (learner.IsOfThisSite)
                {
                    Skip(entry, MoodleReasons.EnrolledHere);
                }

                entry.Target = new RecordRef(MoodleTargetKinds.Enrollment, enrollment.ItemId);
            }
        }

        return entries;

        (string CourseId, string UserId) GetKey(MoodleRecord record)
            => (courses.GetValueOrDefault(activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty)?.CourseId ?? string.Empty).Id, people.GetValueOrDefault(record.Get("userid") ?? string.Empty).Id);

        static void Skip(ImportLedgerEntry entry, string reason)
        {
            entry.Outcome = ImportOutcome.NotCarried;
            entry.Reason = new ImportReason(reason);
        }
    }

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var quizzes = await MoodleQuizzes.GetAsync(context.Source);
        var items = await context.FindTargetsAsync(MoodleTables.CourseModules, checks.Select(check => check.Record.Get("coursemoduleid")), cancellationToken);

        foreach (var quiz in checks.GroupBy(check => check.Record.Get("coursemoduleid"), StringComparer.Ordinal))
        {
            var item = await _items.FindAsync(items.GetValueOrDefault(quiz.Key ?? string.Empty).Id, cancellationToken);
            var most = quizzes.GetValueOrDefault(quiz.Key ?? string.Empty)?.GetDecimal("grade");

            if (item is null)
            {
                foreach (var check in quiz)
                {
                    check.Plan.Skip(MoodleReasons.NoQuestions);
                }

                continue;
            }

            var method = item.Item.TryGet<QuizPart>(out var part) ? part.GradingMethod : default;
            var responses = await _responses.ListByEnrollmentsAsync(item.Survey.ItemId, quiz.Select(check => check.Target.Id), cancellationToken);

            foreach (var check in quiz)
            {
                if (most is not > 0)
                {
                    check.Plan.Skip(MoodleReasons.NotGraded);

                    continue;
                }

                var counted = responses[check.Target.Id].Where(response => response.Status != SurveyResponseStatus.Voided);

                check.Comparison.Percent(MoodleComparedFields.Score, check.Record.GetDecimal("grade") / most * 100m, QuizGradeCalculator.Calculate(counted, method));
                check.Settle();
            }
        }
    }
}
