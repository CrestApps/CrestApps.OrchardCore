using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Turns the answers of a quiz attempt into answers to the questions of the quiz here, when every one of them is
/// understood and gets the points Moodle gave.
/// </summary>
internal sealed class MoodleAttemptAnswers
{
    private const string PageId = "page";
    private const decimal Tolerance = 0.001m;
    private const int Decimals = 6;

    private readonly ISurveyScoringEngine _engine;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAttemptAnswers"/> class.
    /// </summary>
    /// <param name="engine">Scores the answers.</param>
    public MoodleAttemptAnswers(ISurveyScoringEngine engine)
    {
        _engine = engine;
    }

    /// <summary>
    /// Maps the answers of an attempt.
    /// </summary>
    /// <param name="contents">What the quiz asks. It is turned to the quiz.</param>
    /// <param name="asked">What was asked and answered.</param>
    /// <returns>The questions in the order they were asked, with the answers, or <see langword="null"/> when they can only be kept as text.</returns>
    public async Task<MoodleMappedAttempt> MapAsync(MoodleActivityContents contents, IReadOnlyList<MoodleAttemptQuestion> asked)
    {
        var mapped = new MoodleMappedAttempt();

        foreach (var question in asked)
        {
            var (source, target) = contents.FindQuestion(question.QuestionId);

            if (target is null || mapped.Questions.Any(other => other.Id == target.Id) || !MoodleAnswerMapper.TryMap(source, target, question, out var answer))
            {
                return null;
            }

            mapped.Questions.Add(target);

            if (answer is not null)
            {
                answer.AnsweredUtc = question.AnsweredUtc ?? default;
                mapped.Answers[target.Id] = answer;
            }

            if (MoodleAnswerMapper.GetChoiceOrder(source, target, question) is { Count: > 0 } order)
            {
                mapped.ChoiceOrder[target.Id] = [.. order];
            }
        }

        return asked.Count > 0 && await ScoresAlikeAsync(mapped, asked) ? mapped : null;
    }

    // Whether the site gives every answer the points Moodle gave. Points a person gave are kept as theirs.
    private async Task<bool> ScoresAlikeAsync(MoodleMappedAttempt mapped, IReadOnlyList<MoodleAttemptQuestion> asked)
    {
        var definition = new SurveyDefinition
        {
            Pages = [new SurveyPage { Id = PageId, Name = PageId, Questions = [.. mapped.Questions] }],
        };

        definition.Scoring.Enabled = true;
        definition.Scoring.RoundingDecimals = Decimals;

        var response = new SurveyResponse
        {
            Status = SurveyResponseStatus.Completed,
            Answers = mapped.Answers,
            PagePath = [PageId],
            Plan = new SurveyResponsePlan
            {
                PageOrder = [PageId],
                QuestionOrder = { [PageId] = [.. mapped.Questions.Select(question => question.Id)] },
            },
        };

        await _engine.PrepareAsync();
        _engine.Score(definition, response);

        foreach (var (index, question) in asked.Index())
        {
            var target = mapped.Questions[index];

            if (target.ControlType == SurveyControlNames.TextBlock)
            {
                continue;
            }

            if (!mapped.Answers.TryGetValue(target.Id, out var answer))
            {
                if (question.Points is > Tolerance or < -Tolerance)
                {
                    return false;
                }

                continue;
            }

            answer.MaxPoints ??= 0;

            if (Math.Abs(answer.MaxPoints.Value - question.MaxPoints) > Tolerance)
            {
                return false;
            }

            answer.GraderComment = question.Comment;

            if (question.IsGradedByHand || answer.AutoScore is null)
            {
                answer.ManualScore = question.Points;
            }
            else if (question.Points is not { } points)
            {
                // The attempt was never handed in, so nothing was scored.
                answer.AutoScore = null;
            }
            else if (Math.Abs(answer.AutoScore.Value - points) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
