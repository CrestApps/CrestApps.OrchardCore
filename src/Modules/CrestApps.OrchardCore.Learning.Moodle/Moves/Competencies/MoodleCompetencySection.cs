using System.Globalization;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Asks what becomes of competencies and learning plans.
/// </summary>
internal sealed class MoodleCompetencySection : IMoodleMappingSection
{
    private readonly IEnumerable<ISkillManager> _skills;
    private readonly IEnumerable<ILearningPathImporter> _paths;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCompetencySection"/> class.
    /// </summary>
    /// <param name="skills">The skills of the site.</param>
    /// <param name="paths">The learning paths of the site.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleCompetencySection(
        IEnumerable<ISkillManager> skills,
        IEnumerable<ILearningPathImporter> paths,
        IStringLocalizer<MoodleCompetencySection> stringLocalizer)
    {
        _skills = skills;
        _paths = paths;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "competencies";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleCompetencySection>("Competencies and learning plans");

    /// <inheritdoc />
    public LocalizedString Description
        => S["A competency becomes a skill, its framework the category of the skill, and a template of learning plans a learning path. The features 'Skills' and 'Learning paths' have to be on."];

    /// <inheritdoc />
    public int Order => 700;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var questions = new List<MoodleMappingQuestion>();
        var competencies = await CountAsync(source, MoodleTables.Competencies, cancellationToken);
        var ratings = await CountAsync(source, MoodleTables.UserCompetencies, cancellationToken);
        var courses = await CountAsync(source, MoodleTables.CourseCompetencies, cancellationToken);
        var templates = await CountAsync(source, MoodleTables.PlanTemplates, cancellationToken);

        if (_skills.Any() && competencies + courses > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodleCompetencyAnswers.Competencies, S["Competencies"])
            {
                Detail = competencies > 0
                    ? S["Skills are in one list. A competency that is part of another one stands on its own."]
                    : S["A course backup names competencies by their number alone. A package of the whole site has their names."],
                Count = Math.Max(competencies, courses),
                Options =
                [
                    new MoodleMappingOption(MoodleCompetencyAnswers.Bring, S["Make skills of them"]),
                    new MoodleMappingOption(MoodleCompetencyAnswers.None, S["Leave them out"]),
                ],
                Suggestion = competencies > 0 ? MoodleCompetencyAnswers.Bring : MoodleCompetencyAnswers.None,
            });
        }

        if (_skills.Any() && ratings > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodleCompetencyAnswers.Level, S["Level of people who are proficient"])
            {
                Detail = S["Moodle says only whether a person is proficient. People who are not get no skill."],
                Count = ratings,
                Options = [.. Enumerable.Range(SkillProficiency.Minimum, SkillProficiency.Maximum).Select(level => new MoodleMappingOption(level.ToString(CultureInfo.InvariantCulture), S["Level {0} of {1}", level, SkillProficiency.Maximum]))],
                Suggestion = SkillProficiency.Default.ToString(CultureInfo.InvariantCulture),
            });
        }

        if (_skills.Any() && courses > 0 && competencies > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodleCompetencyAnswers.Courses, S["Skills that completing a course earns"])
            {
                Count = courses,
                Options =
                [
                    new MoodleMappingOption(MoodleCompetencyAnswers.Complete, S["Those that Moodle completes with the course"]),
                    new MoodleMappingOption(MoodleCompetencyAnswers.All, S["All that are linked to the course"]),
                    new MoodleMappingOption(MoodleCompetencyAnswers.None, S["None"]),
                ],
                Suggestion = MoodleCompetencyAnswers.Complete,
            });
        }

        if (_paths.Any() && templates > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodleCompetencyAnswers.Plans, S["Learning plan templates"])
            {
                Detail = S["A path asks for a course of each competency. A template whose competencies have no courses can't become one."],
                Count = templates,
                Options =
                [
                    new MoodleMappingOption(MoodleCompetencyAnswers.Bring, S["Make learning paths of them"]),
                    new MoodleMappingOption(MoodleCompetencyAnswers.None, S["Leave them out"]),
                ],
                Suggestion = MoodleCompetencyAnswers.Bring,
            });
        }

        return questions;
    }

    private static Task<long> CountAsync(IMoodleRecordSource source, string table, CancellationToken cancellationToken)
        => source.Tables.Contains(table) ? source.CountAsync(table, cancellationToken) : Task.FromResult(0L);
}
