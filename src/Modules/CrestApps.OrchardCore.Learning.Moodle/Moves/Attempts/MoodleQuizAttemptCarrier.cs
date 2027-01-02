using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Moves the attempts of quizzes, each with its times, its score and the answers.
/// </summary>
internal sealed class MoodleQuizAttemptCarrier : MoodleActivityRecordCarrier
{
    private const string NotStarted = "notstarted";
    private const string Finished = "finished";
    private const string Submitted = "submitted";
    private const string Abandoned = "abandoned";

    private readonly MoodleSurveyItems _items;
    private readonly MoodleResponses _responses;
    private readonly MoodleAttemptAnswers _answers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleQuizAttemptCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="items">The quizzes.</param>
    /// <param name="responses">The responses.</param>
    /// <param name="answers">Maps the answers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoodleQuizAttemptCarrier(
        MoodleLearners learners,
        MoodleSurveyItems items,
        MoodleResponses responses,
        MoodleAttemptAnswers answers,
        IStringLocalizer<MoodleQuizAttemptCarrier> stringLocalizer)
        : base(learners)
    {
        _items = items;
        _responses = responses;
        _answers = answers;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.QuizAttempts;

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => context.Source.ReadWithChildrenAsync(Kind, MoodleAttemptReader.Tables, cancellationToken);

    /// <inheritdoc />
    protected override string Refuse(MoodleRecord record)
        => record.GetFlag("preview") ? MoodleReasons.Preview
            : record.Get("state") == NotStarted ? MoodleReasons.NotBegun
            : null;

    /// <inheritdoc />
    protected override async Task SettleAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, IReadOnlyDictionary<string, ImportLedgerEntry> entries, CancellationToken cancellationToken)
    {
        var quizzes = await MoodleQuizzes.GetAsync(context.Source);
        var contents = await MoodleActivityContents.GetAsync(context.Source);
        var versions = await _responses.GetVersionsAsync(plans.Select(plan => entries.GetValueOrDefault(plan.Record.Id)?.Target.Id), cancellationToken);

        foreach (var plan in plans)
        {
            var work = GetWork(plan);
            var moduleId = plan.Record.Get("coursemoduleid");
            var item = await _items.FindAsync(work.ItemId, cancellationToken);

            if (work.ItemId is not null && (item is null || !HasQuestions(item)))
            {
                plan.Skip(MoodleReasons.NoQuestions);

                continue;
            }

            var asked = MoodleAttemptReader.Read(plan.Record);
            var most = MoodleQuizzes.GetMaxPoints(quizzes.GetValueOrDefault(moduleId));

            await contents.OpenAsync(plan.GroupId, moduleId, cancellationToken);

            var mapped = await _answers.MapAsync(contents, asked);

            work.Content = new MoodleAttemptContent(asked, mapped, most);
            plan.SourceHash = GetHash(plan.Record, asked, most);

            var entry = entries.GetValueOrDefault(plan.Record.Id);

            plan.Compare(entry, entry is null ? null : versions.GetValueOrDefault(entry.Target.Id ?? string.Empty));

            if (plan.IsWrite)
            {
                plan.Reason = GetReason(plan.Record, mapped is null && asked.Count > 0);
            }
        }
    }

    /// <inheritdoc />
    protected override async Task<int> CarryAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleActivityWork work, CancellationToken cancellationToken)
    {
        var item = await _items.FindAsync(work.ItemId, cancellationToken);
        var content = (MoodleAttemptContent)work.Content;

        if (!await _items.PublishAsync(item, context.Run.UserId, withChanges: false, cancellationToken))
        {
            plan.Target = default;
            plan.Skip(MoodleReasons.NoQuestions);

            return 0;
        }

        var response = Describe(plan.Record, content, item.Version.Definition);

        if (content.Mapped?.TryApply(response, item.Version.Definition) != true)
        {
            response.Transcript = [.. content.Asked.Select(ToTranscript)];
            plan.Reason = GetReason(plan.Record, content.Asked.Count > 0);
        }

        response.ItemId = plan.Outcome == ImportOutcome.Updated ? plan.Target.Id : null;

        var saved = await _responses.SaveAsync(item, response, work.Learner, cancellationToken);

        plan.Target = new RecordRef(MoodleTargetKinds.SurveyResponse, saved.ItemId);
        plan.TargetVersion = MoodleResponses.GetVersion(saved);

        return saved.AttemptNumber;
    }

    private static ImportReason GetReason(MoodleRecord attempt, bool isText)
        => attempt.Get("state") is not (Finished or Submitted or Abandoned) ? new ImportReason(MoodleReasons.NotFinished)
            : isText ? new ImportReason(MoodleReasons.AnswersAsText)
            : null;

    // A quiz none of whose questions came along can't be published, and nobody can answer it.
    private static bool HasQuestions(MoodleSurveyItem item)
        => item.Version is not null || item.Survey.Draft?.Pages.Any(page => page.Questions.Count > 0 || page.Pools.Count > 0) == true;

    private static SurveyResponse Describe(MoodleRecord attempt, MoodleAttemptContent content, SurveyDefinition definition)
    {
        var started = attempt.GetTimeUtc("timestart") ?? attempt.GetTimeUtc("timemodified") ?? default;
        var state = attempt.Get("state");
        var response = new SurveyResponse
        {
            AttemptNumber = (int)Math.Max(attempt.GetNumber("attempt"), 1),
            StartedUtc = started,
            LastActivityUtc = attempt.GetTimeUtc("timemodified") ?? started,
            CompletedUtc = attempt.GetTimeUtc("timefinish"),
            Completions = state is Finished or Submitted ? 1 : 0,
            Status = state switch
            {
                Finished or Submitted => SurveyResponseStatus.Completed,
                Abandoned => SurveyResponseStatus.Abandoned,
                _ => SurveyResponseStatus.InProgress,
            },
            Grading = GradingStatus.NotScored,
            MaxScore = content.MaxPoints,
        };

        if (response.Status == SurveyResponseStatus.Completed)
        {
            response.CompletedUtc ??= response.LastActivityUtc;
        }

        if (content.MaxPoints is not { } most || response.Status != SurveyResponseStatus.Completed)
        {
            return response;
        }

        // Moodle gives an attempt no total until every answer is graded.
        response.Grading = GradingStatus.Pending;

        if (attempt.GetDecimal("sumgrades") is { } points)
        {
            var percent = points / most * 100m;

            response.Grading = GradingStatus.Graded;
            response.Score = points;
            response.Percent = Math.Round(percent, 2, MidpointRounding.AwayFromZero);
            SurveyScoringEngine.ApplyResult(definition, response, percent);
        }

        return response;
    }

    private SurveyTranscriptEntry ToTranscript(MoodleAttemptQuestion question)
        => new()
        {
            Question = question.Question,
            Answer = question.Answer ?? (question.IsAnswered ? S["It was answered, and Moodle kept no text of it."].Value : null),
            RightAnswer = question.RightAnswer,
            Points = question.Points,
            MaxPoints = question.MaxPoints > 0 ? question.MaxPoints : null,
            Comment = question.Comment,
        };

    private static string GetHash(MoodleRecord attempt, IReadOnlyList<MoodleAttemptQuestion> asked, decimal? most)
        => MoodleHash.Of(
        [
            attempt.Get("attempt"),
            attempt.Get("state"),
            attempt.Get("timestart"),
            attempt.Get("timefinish"),
            attempt.Get("sumgrades"),
            Format(most),
            .. asked.SelectMany(question => new[] { question.QuestionId, question.Question, question.Answer, question.RightAnswer, question.Comment, Format(question.Points), Format(question.MaxPoints) }),
        ]);

    private static string Format(decimal? value)
        => value?.ToString("0.#####", CultureInfo.InvariantCulture);

    private sealed record MoodleAttemptContent(IReadOnlyList<MoodleAttemptQuestion> Asked, MoodleMappedAttempt Mapped, decimal? MaxPoints);
}
