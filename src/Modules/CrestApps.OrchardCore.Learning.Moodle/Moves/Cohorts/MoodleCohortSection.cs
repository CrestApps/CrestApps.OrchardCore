using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;

/// <summary>
/// Asks what becomes of cohorts and of the groups of courses.
/// </summary>
internal sealed class MoodleCohortSection : IMoodleMappingSection
{
    private readonly IEnumerable<ICohortService> _cohorts;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCohortSection"/> class.
    /// </summary>
    /// <param name="cohorts">The cohorts of the site.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleCohortSection(IEnumerable<ICohortService> cohorts, IStringLocalizer<MoodleCohortSection> stringLocalizer)
    {
        _cohorts = cohorts;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "cohorts";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleCohortSection>("Cohorts and groups");

    /// <inheritdoc />
    public LocalizedString Description
        => _cohorts.Any()
            ? S["A cohort here is a named group of people. Courses, reports and mailings can use it."]
            : S["Cohorts are off on this site, so these are left out. Enable the feature 'Cohorts' first if you want them."];

    /// <inheritdoc />
    public int Order => 200;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var questions = new List<MoodleMappingQuestion>();

        if (_cohorts.FirstOrDefault() is { } cohorts)
        {
            var same = 0;

            await foreach (var cohort in source.ReadAsync(MoodleTables.Cohorts, cancellationToken))
            {
                same += await cohorts.FindByNameAsync(cohort.Get("name"), cancellationToken) is null ? 0 : 1;
            }

            if (same > 0)
            {
                questions.Add(new MoodleMappingQuestion(MoodleCohortAnswers.SameName, S["Cohorts with the name of one you have"])
                {
                    Detail = S["People who join a cohort get the courses it is linked to."],
                    Count = same,
                    Options =
                    [
                        new MoodleMappingOption(MoodleCohortAnswers.Match, S["Put the people in the cohort you have"]),
                        new MoodleMappingOption(MoodleCohortAnswers.New, S["Make another cohort, with a number in its name"]),
                    ],
                    Suggestion = MoodleCohortAnswers.Match,
                });
            }
        }

        var groups = await source.CountAsync(MoodleTables.Groups, cancellationToken);

        if (groups > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodleCohortAnswers.Groups, S["Groups of courses"])
            {
                Detail = S["Courses here have no groups of their own. A cohort named after the course and the group keeps who was together, for reports and mailings."],
                Count = groups,
                Options =
                [
                    new MoodleMappingOption(MoodleCohortAnswers.Cohort, S["Make a cohort of each group"]),
                    new MoodleMappingOption(MoodleCohortAnswers.None, S["Leave them out"]),
                ],
                Suggestion = _cohorts.Any() ? MoodleCohortAnswers.Cohort : MoodleCohortAnswers.None,
            });
        }

        return questions;
    }
}
