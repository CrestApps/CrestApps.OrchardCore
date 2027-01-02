using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Asks where the courses go and which of them are published.
/// </summary>
internal sealed class MoodleCourseSection : IMoodleMappingSection
{
    private readonly CourseCategoryService _categories;
    private readonly CourseItemKindOptions _kinds;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseSection"/> class.
    /// </summary>
    /// <param name="categories">The course categories.</param>
    /// <param name="kinds">The kinds of course items the site has.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleCourseSection(CourseCategoryService categories, IOptions<CourseItemKindOptions> kinds, IStringLocalizer<MoodleCourseSection> stringLocalizer)
    {
        _categories = categories;
        _kinds = kinds.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "courses";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleCourseSection>("Courses");

    /// <inheritdoc />
    public LocalizedString Description
        => S["Every course is a draft while the run works on it, so learners see it only once it is complete."];

    /// <inheritdoc />
    public int Order => 300;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var questions = new List<MoodleMappingQuestion>();
        var categories = await source.CountAsync(MoodleTables.CourseCategories, cancellationToken);

        if (categories > 0 && await _categories.GetTaxonomyIdAsync() is not null)
        {
            var tree = await _categories.GetTreeAsync();

            questions.Add(new MoodleMappingQuestion(MoodleCourseAnswers.ParentCategory, S["Where the course categories go"])
            {
                Detail = S["A course backup names only the category the course is in, not the ones above it."],
                Count = categories,
                Options =
                [
                    new MoodleMappingOption(MoodleCourseAnswers.Top, S["At the top level"]),
                    .. tree.Nodes.Select(category => new MoodleMappingOption(category.Id, S["Under {0}", tree.GetPathText(category.Id)])),
                ],
                Suggestion = MoodleCourseAnswers.Top,
            });
        }

        if (source.Courses.Count > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodleCourseAnswers.Publish, S["Publish courses at the end of the run"])
            {
                Detail = S["A course that is hidden in Moodle always stays a draft."],
                Count = source.Courses.Count,
                Options =
                [
                    new MoodleMappingOption(MoodleCourseAnswers.Complete, S["Those of which every activity came along"]),
                    new MoodleMappingOption(MoodleCourseAnswers.Visible, S["All that learners can see in Moodle"]),
                    new MoodleMappingOption(MoodleCourseAnswers.None, S["None, I publish them myself"]),
                ],
                Suggestion = MoodleCourseAnswers.Complete,
            });
        }

        await foreach (var (module, count) in CountHomelessAsync(source, cancellationToken))
        {
            var isForum = module == "forum";
            var isCertificate = module == MoodleTables.Certificates;

            questions.Add(new MoodleMappingQuestion(MoodleCourseAnswers.ActivityPrefix + module, S["Courses with the activity '{0}'", MoodleCourseRows.Kind(module, S)])
            {
                Detail = MoodleCourseRows.ItemKinds.ContainsKey(module)
                    ? S["The feature '{0}' is turned off. Turn it on to bring these activities, or choose what happens to their courses without them.", MoodleCourseRows.FeatureName(module, S)]
                    : isForum
                        ? S["The site has no such activity, so it does not come along. What people wrote can go to the archive. Moodle puts a forum for announcements in every course."]
                        : isCertificate
                            ? S["People keep the certificates they received. To give new ones, add the certification to a certification path after the run."]
                            : MoodleActivityArchiveReader.Keeps(module)
                                ? S["The site has no such activity, so learners miss it in the course. Its content can go to the archive, where the staff of the course read it."]
                                : S["The site has no such activity, so it does not come along. Learners miss it in the course."],
                Count = count,
                Options =
                [
                    new MoodleMappingOption(MoodleCourseAnswers.Leave, S["Publish them without it"]),
                    new MoodleMappingOption(MoodleCourseAnswers.Draft, S["Keep them as drafts"]),
                ],
                Suggestion = isForum || isCertificate ? MoodleCourseAnswers.Leave : null,
            });
        }

        return questions;
    }

    // The kinds of activities the site has no item for, with how many there are of each.
    private async IAsyncEnumerable<KeyValuePair<string, int>> CountHomelessAsync(IMoodleRecordSource source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);

        await foreach (var activity in source.ReadAsync(MoodleTables.CourseModules, cancellationToken))
        {
            if (activity.Get("modulename") is { Length: > 0 } module &&
                !MoodleCourseRows.IsPartOfCourse(module) &&
                !(MoodleCourseRows.ItemKinds.TryGetValue(module, out var kind) && _kinds.Find(kind) is not null))
            {
                counts[module] = counts.GetValueOrDefault(module) + 1;
            }
        }

        foreach (var count in counts)
        {
            yield return count;
        }
    }
}
