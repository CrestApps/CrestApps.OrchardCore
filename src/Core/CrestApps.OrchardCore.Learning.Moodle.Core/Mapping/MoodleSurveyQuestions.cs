using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Qti;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Makes survey questions of Moodle questions, through the mapping the QTI import uses. The ids of a question, its
/// choices and its rows come from where they came from in Moodle, so a later import keeps the answers given, and the
/// choices earn the share of the points Moodle gives them.
/// </summary>
public static class MoodleSurveyQuestions
{
    /// <summary>
    /// Maps a question.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <param name="question">The question.</param>
    /// <param name="maxMark">The points the quiz gives the question, or <see langword="null"/> for the question's own.</param>
    /// <returns>The question, or <see langword="null"/> when it is one the site can't keep.</returns>
    public static SurveyQuestion Map(MoodleBackup backup, MoodleQuestion question, decimal? maxMark = null)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(question);

        var source = backup.QuestionSource(question.BankEntryId);
        var mapping = MoodleQuestionMapper.Map(question, source, backup.Name + "/questions.xml");

        if (mapping.Refusal is not null || mapping.Item?.Question is null || QtiQuestionMapper.Map(mapping.Item)?.Question is not { } mapped)
        {
            return null;
        }

        mapped.Id = StableId(source);
        UseStableIds(mapped, source);

        if (maxMark is >= 0 && mapped.ControlType != SurveyControlNames.TextBlock && mapped.Scoring.Points is > 0)
        {
            mapped.Scoring.Points = maxMark;
        }

        if (question.Type == "multichoice")
        {
            GivePointsByChoice(mapped, question);
        }

        return mapped;
    }

    /// <summary>
    /// Gets the id something imported from Moodle keeps, from where it came from.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The id, 26 characters as every id of the site.</returns>
    public static string StableId(string source)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source ?? string.Empty)))[..26];

    // A choice is known by the id Moodle gave its answer, a row of a matching question by its text.
    private static void UseStableIds(SurveyQuestion question, string source)
    {
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var choice in question.Choices)
        {
            choices[choice.Id] = StableId($"{source}:choice:{choice.Value}:{(question.Rows.Count > 0 ? choice.Text : null)}");
            choice.Id = choices[choice.Id];
        }

        foreach (var row in question.Rows)
        {
            rows[row.Id] = StableId($"{source}:row:{row.Text}");
            row.Id = rows[row.Id];
        }

        var scoring = question.Scoring;
        scoring.CorrectChoiceIds = [.. scoring.CorrectChoiceIds.Select(id => choices.GetValueOrDefault(id, id))];
        scoring.ChoiceFeedback = scoring.ChoiceFeedback.ToDictionary(entry => choices.GetValueOrDefault(entry.Key, entry.Key), entry => entry.Value, StringComparer.Ordinal);
        scoring.Pairs = scoring.Pairs.ToDictionary(entry => rows.GetValueOrDefault(entry.Key, entry.Key), entry => choices.GetValueOrDefault(entry.Value, entry.Value), StringComparer.Ordinal);
    }

    // Moodle gives each answer a share of the mark, which may take away too. Right or wrong alone says the same only when
    // one answer has the whole mark and the others none.
    private static void GivePointsByChoice(SurveyQuestion mapped, MoodleQuestion question)
    {
        if (mapped.Scoring.Points is not > 0 || (mapped.ControlType == SurveyControlNames.SingleChoice && question.Answers.All(answer => answer.Fraction is <= 0 or 1)))
        {
            return;
        }

        var shares = question.Answers.Where(answer => answer.Id is not null).ToDictionary(answer => answer.Id, answer => answer.Fraction, StringComparer.Ordinal);

        foreach (var choice in mapped.Choices)
        {
            if (shares.TryGetValue(choice.Value, out var share) && share != 0)
            {
                mapped.Scoring.ChoicePoints[choice.Id] = Math.Round(share * mapped.Scoring.Points.Value, 5);
            }
        }
    }
}
