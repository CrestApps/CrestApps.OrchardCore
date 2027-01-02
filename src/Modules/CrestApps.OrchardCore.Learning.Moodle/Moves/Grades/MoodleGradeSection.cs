using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Asks what becomes of the grades that belong to no activity.
/// </summary>
internal sealed class MoodleGradeSection : IMoodleMappingSection
{
    private readonly CourseItemKindOptions _kinds;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleGradeSection"/> class.
    /// </summary>
    /// <param name="kinds">The kinds of course items the site has.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleGradeSection(IOptions<CourseItemKindOptions> kinds, IStringLocalizer<MoodleGradeSection> stringLocalizer)
    {
        _kinds = kinds.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "grades";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleGradeSection>("Grades");

    /// <inheritdoc />
    public LocalizedString Description
        => S["Every final grade comes over as Moodle recorded it. The dry run says for which courses this site would work out another grade from the same scores."];

    /// <inheritdoc />
    public int Order => 500;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var books = await MoodleGradeBooks.GetAsync(source);
        var count = source.Courses.Sum(course => books.GetItems(course.Id).Count(item => item.IsManual && item.HasPoints));

        if (count == 0)
        {
            return [];
        }

        var hasCoursework = _kinds.Find(CourseworkConstants.CourseworkKind) is not null;

        return
        [
            new MoodleMappingQuestion(MoodleGradeAnswers.Manual, S["Grades teachers added without an activity"])
            {
                Detail = hasCoursework
                    ? S["A grade for practical work, for example. As coursework, each keeps its name, its points and the score of every learner."]
                    : S["The feature '{0}' is turned off. Turn it on to keep them as coursework that a teacher signs off.", MoodleCourseRows.FeatureName("assign", S)],
                Count = count,
                Options =
                [
                    .. hasCoursework ? [new MoodleMappingOption(MoodleGradeAnswers.SignOff, S["Make each one coursework that a teacher signs off"])] : Array.Empty<MoodleMappingOption>(),
                    new MoodleMappingOption(MoodleGradeAnswers.Leave, S["Leave them out and keep only the final grade"]),
                ],
                Suggestion = hasCoursework ? MoodleGradeAnswers.SignOff : null,
            },
        ];
    }
}
