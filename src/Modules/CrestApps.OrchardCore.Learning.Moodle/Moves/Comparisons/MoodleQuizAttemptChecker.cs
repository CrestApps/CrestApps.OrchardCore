using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the attempts of quizzes: whether each was finished, when, and its score.
/// </summary>
internal sealed class MoodleQuizAttemptChecker : MoodleRecordChecker
{
    private readonly MoodleResponses _responses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleQuizAttemptChecker"/> class.
    /// </summary>
    /// <param name="responses">The responses.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleQuizAttemptChecker(
        MoodleResponses responses,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _responses = responses;
    }

    /// <inheritdoc />
    public override string Kind => MoodleTables.QuizAttempts;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Attempts;

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var quizzes = await MoodleQuizzes.GetAsync(context.Source);
        var responses = await _responses.GetAsync(checks.Select(check => check.Target.Id), cancellationToken);

        foreach (var check in checks)
        {
            if (!responses.TryGetValue(check.Target.Id, out var response))
            {
                check.Miss();

                continue;
            }

            var isFinished = check.Record.Get("state") is "finished" or "submitted";
            var most = MoodleQuizzes.GetMaxPoints(quizzes.GetValueOrDefault(check.Record.Get("coursemoduleid") ?? string.Empty));

            check.Comparison.Text(MoodleComparedFields.State, isFinished ? MoodleComparedValues.Completed : MoodleComparedValues.NotFinished, Describe(response.Status));

            if (isFinished)
            {
                check.Comparison.Date(MoodleComparedFields.CompletedOn, check.Record.GetTimeUtc("timefinish") ?? check.Record.GetTimeUtc("timemodified"), response.CompletedUtc);
                check.Comparison.Percent(MoodleComparedFields.Score, check.Record.GetDecimal("sumgrades") / most * 100m, response.Percent);
            }

            check.Settle();
        }
    }

    private static string Describe(SurveyResponseStatus status)
        => status switch
        {
            SurveyResponseStatus.Completed => MoodleComparedValues.Completed,
            SurveyResponseStatus.Abandoned or SurveyResponseStatus.InProgress => MoodleComparedValues.NotFinished,
            _ => status.ToString(),
        };
}
