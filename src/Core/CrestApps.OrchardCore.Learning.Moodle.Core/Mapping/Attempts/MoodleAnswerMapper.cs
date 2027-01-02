using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Controls.Boolean;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Turns the answer to a question of a quiz attempt into an answer to the question it became here. What Moodle wrote
/// down as readable text has to say the same, so an answer that is understood wrongly is never kept.
/// </summary>
public static partial class MoodleAnswerMapper
{
    private delegate bool Mapper(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer);

    private static readonly Dictionary<string, Mapper> _mappers = new(StringComparer.Ordinal)
    {
        ["multichoice"] = MapChoices,
        ["truefalse"] = MapTrueFalse,
        ["shortanswer"] = MapShortAnswer,
        ["numerical"] = MapNumber,
        ["essay"] = MapEssay,
        ["match"] = MapPairs,
        ["gapselect"] = MapBlanks,
        ["ddwtos"] = MapBlanks,
    };

    /// <summary>
    /// Maps an answer. An answer without a readable text gets one.
    /// </summary>
    /// <param name="question">The question in Moodle.</param>
    /// <param name="mapped">The question it became.</param>
    /// <param name="asked">The question as it was asked and answered.</param>
    /// <param name="answer">The answer, or <see langword="null"/> when there was none.</param>
    /// <returns>Whether it is known what the learner answered.</returns>
    public static bool TryMap(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, out SurveyAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(mapped);
        ArgumentNullException.ThrowIfNull(asked);

        answer = null;

        if (!asked.IsAnswered)
        {
            return true;
        }

        var given = new SurveyAnswer();

        if (!_mappers.TryGetValue(question.Type ?? string.Empty, out var map) || !map(question, mapped, asked, given))
        {
            return false;
        }

        answer = given;

        return true;
    }

    /// <summary>
    /// Gets the choices of a question in the order the learner saw them.
    /// </summary>
    /// <param name="question">The question in Moodle.</param>
    /// <param name="mapped">The question it became.</param>
    /// <param name="asked">The question as it was asked.</param>
    /// <returns>The ids of the choices, or none when the order isn't known.</returns>
    public static IReadOnlyList<string> GetChoiceOrder(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(mapped);
        ArgumentNullException.ThrowIfNull(asked);

        var order = question.Type switch
        {
            "multichoice" => GetList(asked, "_order").Select(id => mapped.Choices.FirstOrDefault(choice => choice.Value == id)?.Id),
            "match" => GetList(asked, "_choiceorder").Select(id => FindAnswer(question, mapped, id)?.Id),
            _ => [],
        };
        var ids = order.ToList();

        return ids.Count == mapped.Choices.Count && !ids.Contains(null) && ids.Distinct(StringComparer.Ordinal).Count() == ids.Count ? ids : [];
    }

    private static bool MapChoices(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        var order = GetList(asked, "_order");
        var places = mapped.ControlType == SurveyControlNames.MultipleChoice
            ? asked.Response.Where(pair => pair.Key.StartsWith("choice", StringComparison.Ordinal) && pair.Value == "1").Select(pair => GetPlace(pair.Key["choice".Length..])).Order()
            : asked.Response.Where(pair => pair.Key == "answer").Select(pair => GetPlace(pair.Value));
        var chosen = new List<SurveyChoice>();

        foreach (var place in places)
        {
            if (place < 0 || place >= order.Count || mapped.Choices.FirstOrDefault(choice => choice.Value == order[place]) is not { } choice)
            {
                return false;
            }

            chosen.Add(choice);
        }

        answer.Values = [.. chosen.Select(choice => choice.Id)];

        return chosen.Count > 0 && Says(asked, string.Join("; ", chosen.Select(choice => choice.Text)));
    }

    private static bool MapTrueFalse(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        var value = asked.Response.GetValueOrDefault("answer");

        // The readable text is in the language of the learner, so it can't be compared.
        answer.Values = [value == "1" ? BooleanValues.True : BooleanValues.False];
        asked.Answer ??= MoodleQuestionMapper.Plain(question.Answers.FirstOrDefault(other => other.Id == question.Option(value == "1" ? "trueanswer" : "falseanswer"))?.Text);

        return value is "0" or "1";
    }

    private static bool MapShortAnswer(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        var value = asked.Response.GetValueOrDefault("answer");

        answer.Values = [value];

        return !string.IsNullOrWhiteSpace(value) && Says(asked, value);
    }

    private static bool MapNumber(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        // How numbers were written for the learner: the decimal sign, then the one between thousands.
        var signs = (asked.Setup.GetValueOrDefault("_separators") ?? ".$,").Split('$');
        var value = asked.Response.GetValueOrDefault("answer");

        if (string.IsNullOrWhiteSpace(value) || !Says(asked, value))
        {
            return false;
        }

        var plain = WhiteSpacePattern().Replace(value, string.Empty);

        if (signs is [_, { Length: > 0 } thousands] && !string.IsNullOrWhiteSpace(thousands))
        {
            plain = plain.Replace(thousands, string.Empty, StringComparison.Ordinal);
        }

        if (signs[0].Length > 0)
        {
            plain = plain.Replace(signs[0], ".", StringComparison.Ordinal);
        }

        var isNumber = decimal.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out var number);

        answer.Number = number;

        return isNumber;
    }

    private static bool MapEssay(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        var text = MoodleQuestionMapper.Lines(asked.Response.GetValueOrDefault("answer"));

        answer.Values = [text];

        // An essay with files says more than its text.
        return !string.IsNullOrWhiteSpace(text) && Says(asked, text);
    }

    private static bool MapPairs(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        var rows = GetList(asked, "_stemorder");
        var choices = GetList(asked, "_choiceorder");
        var said = new List<string>();

        foreach (var (place, id) in rows.Index())
        {
            if (asked.Response.GetValueOrDefault("sub" + place.ToString(CultureInfo.InvariantCulture)) is not { Length: > 0 } value || value == "0")
            {
                continue;
            }

            var chosen = GetPlace(value) - 1;
            var index = question.MatchIds.IndexOf(id);
            var text = index < 0 ? null : MoodleQuestionMapper.Plain(question.Matches[index].Question);

            if (text is null
                || chosen < 0
                || chosen >= choices.Count
                || mapped.Rows.FirstOrDefault(row => row.Text == text) is not { } row
                || FindAnswer(question, mapped, choices[chosen]) is not { } choice)
            {
                return false;
            }

            answer.Rows[row.Id] = [choice.Id];
            said.Add($"{row.Text} -> {choice.Text}");
        }

        return said.Count > 0 && Says(asked, string.Join("; ", said));
    }

    // The blanks are p1, p2 and so on. The value is the place in the choices of the group of the blank, as they were
    // shuffled, and the order has the number of each within its group.
    private static bool MapBlanks(MoodleQuestion question, SurveyQuestion mapped, MoodleAttemptQuestion asked, SurveyAnswer answer)
    {
        var groups = question.Answers.Select(choice => (Text: MoodleQuestionMapper.Plain(choice.Text), Group: GetGroup(choice))).ToList();
        var blanks = MoodleQuestionMapper.GetBlanks(question);
        var values = new List<string>();

        foreach (var (place, right) in blanks.Index())
        {
            if (right < 0 || right >= groups.Count)
            {
                return false;
            }

            if (asked.Response.GetValueOrDefault("p" + (place + 1).ToString(CultureInfo.InvariantCulture)) is not { Length: > 0 } value || value == "0")
            {
                values.Add(string.Empty);

                continue;
            }

            var group = groups[right].Group;
            var order = GetList(asked, "_choiceorder" + group);
            var choices = groups.Where(choice => choice.Group == group).ToList();
            var chosen = GetPlace(value) - 1;
            var number = chosen >= 0 && chosen < order.Count ? GetPlace(order[chosen]) - 1 : -1;

            if (number < 0 || number >= choices.Count)
            {
                return false;
            }

            values.Add(choices[number].Text);
        }

        answer.Values = values;

        return values.Any(value => value.Length > 0) && Says(asked, string.Join(' ', values.Select(value => "{" + value + "}")));
    }

    // The group is the feedback of the answer: a number, or an object PHP wrote as text.
    private static string GetGroup(MoodleAnswer answer)
        => DragGroupPattern().Match(answer.Feedback ?? string.Empty) is { Success: true } match
            ? match.Groups["group"].Value
            : int.TryParse(answer.Feedback, NumberStyles.None, CultureInfo.InvariantCulture, out var group) ? group.ToString(CultureInfo.InvariantCulture) : "1";

    private static SurveyChoice FindAnswer(MoodleQuestion question, SurveyQuestion mapped, string matchId)
    {
        var index = question.MatchIds.IndexOf(matchId);

        if (index < 0)
        {
            return null;
        }

        var text = MoodleQuestionMapper.Plain(question.Matches[index].Answer);

        return mapped.Choices.FirstOrDefault(choice => choice.Text == text);
    }

    private static List<string> GetList(MoodleAttemptQuestion asked, string name)
        => [.. (asked.Setup.GetValueOrDefault(name) ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static int GetPlace(string value)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var place) ? place : -1;

    // Without a readable text, this is the one that is kept.
    private static bool Says(MoodleAttemptQuestion asked, string mapped)
    {
        asked.Answer ??= mapped;

        return string.Equals(Normalize(asked.Answer), Normalize(mapped), StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string value)
        => WhiteSpacePattern().Replace(value ?? string.Empty, string.Empty);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();

    [GeneratedRegex("\"draggroup\";(?:s:\\d+:\"|i:)(?<group>\\d+)")]
    private static partial Regex DragGroupPattern();
}
