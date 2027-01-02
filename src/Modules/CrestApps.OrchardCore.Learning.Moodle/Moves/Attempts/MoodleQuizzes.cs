using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// The settings of the quizzes of a source that scores need.
/// </summary>
internal static class MoodleQuizzes
{
    /// <summary>
    /// Gets the quizzes of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>For each course module of a quiz, its row.</returns>
    public static Task<Dictionary<string, MoodleRecord>> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("quizzes", async source =>
        {
            var quizzes = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);

            await foreach (var quiz in source.ReadAsync(MoodleTables.Quizzes))
            {
                quizzes.TryAdd(quiz.Get("coursemoduleid") ?? string.Empty, quiz);
            }

            return quizzes;
        });

    /// <summary>
    /// Gets the most points the questions of a quiz give together.
    /// </summary>
    /// <param name="quiz">The quiz.</param>
    /// <returns>The points, or <see langword="null"/> when nothing in it gives points.</returns>
    public static decimal? GetMaxPoints(MoodleRecord quiz)
        => quiz?.GetDecimal("sumgrades") is > 0 and var points ? points : null;
}
