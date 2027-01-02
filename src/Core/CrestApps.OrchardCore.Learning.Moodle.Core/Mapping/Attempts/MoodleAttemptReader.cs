using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads the questions of a quiz attempt from the steps Moodle wrote down while it was taken and graded.
/// </summary>
public static class MoodleAttemptReader
{
    private const string NeedsGrading = "needsgrading";

    /// <summary>
    /// Gets the tables that belong to an attempt, each with the column that has its id.
    /// </summary>
    public static IReadOnlyList<(string Table, string Column)> Tables { get; } =
    [
        (MoodleTables.QuestionAttempts, "quizattemptid"),
        (MoodleTables.QuestionAttemptSteps, "quizattemptid"),
        (MoodleTables.QuestionAttemptStepData, "quizattemptid"),
    ];

    /// <summary>
    /// Reads the questions of an attempt, in the order they were asked.
    /// </summary>
    /// <param name="attempt">The attempt, with the rows of <see cref="Tables"/>.</param>
    /// <returns>The questions.</returns>
    public static IReadOnlyList<MoodleAttemptQuestion> Read(MoodleRecord attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        var steps = attempt.ChildrenOf(MoodleTables.QuestionAttemptSteps).ToLookup(step => step.Get("questionattemptid"), StringComparer.Ordinal);
        var values = attempt.ChildrenOf(MoodleTables.QuestionAttemptStepData).ToLookup(value => value.Get("attemptstepid"), StringComparer.Ordinal);

        return
        [
            .. attempt.ChildrenOf(MoodleTables.QuestionAttempts)
                .OrderBy(question => question.GetNumber("slot"))
                .Select(question => Read(question, [.. steps[question.Id].OrderBy(step => step.GetNumber("sequencenumber"))], values)),
        ];
    }

    private static MoodleAttemptQuestion Read(MoodleRecord question, IReadOnlyList<MoodleRecord> steps, ILookup<string, MoodleRecord> values)
    {
        var data = steps.Select(step => ToDictionary(values[step.Id])).ToList();
        var answered = data.FindLastIndex(step => step.Keys.Any(IsOfAnswer));
        var commented = data.FindLast(step => step.ContainsKey("-comment"));
        var graded = steps.LastOrDefault(step => step.GetDecimal("fraction") is not null);
        var state = steps.Count > 0 ? steps[^1].Get("state") : null;
        var most = question.GetDecimal("maxmark") ?? 0;

        return new MoodleAttemptQuestion
        {
            Slot = (int)question.GetNumber("slot"),
            QuestionId = question.Get("questionid"),
            Question = Text(question.Get("questionsummary")),
            Answer = Text(question.Get("responsesummary")),
            RightAnswer = Text(question.Get("rightanswer")),
            MaxPoints = most,
            Points = graded is null || state == NeedsGrading ? null : graded.GetDecimal("fraction") * most,
            NeedsGrading = state == NeedsGrading,
            IsGradedByHand = state?.StartsWith("mangr", StringComparison.Ordinal) == true || data.Any(step => step.ContainsKey("-mark")),
            Comment = commented is null ? null : Text(MoodleQuestionMapper.Lines(commented["-comment"])),
            AnsweredUtc = answered < 0 ? null : steps[answered].GetTimeUtc("timecreated"),
            Setup = data.Count > 0 ? data[0].Where(pair => pair.Key.StartsWith('_')).ToDictionary(StringComparer.Ordinal) : [],
            Response = answered < 0 ? [] : data[answered].Where(pair => IsOfAnswer(pair.Key)).ToDictionary(StringComparer.Ordinal),
        };
    }

    private static Dictionary<string, string> ToDictionary(IEnumerable<MoodleRecord> values)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var value in values)
        {
            data[value.Get("name") ?? string.Empty] = value.Get("value");
        }

        return data;
    }

    // What begins with - is of the way the question is asked, and what begins with _ is kept from the learner.
    private static bool IsOfAnswer(string name)
        => name.Length > 0 && name[0] is not ('-' or '_');

    private static string Text(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
