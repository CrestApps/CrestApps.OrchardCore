using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Finds the courses and course items the importer made, by where they came from.
/// </summary>
internal sealed class MoodleCourseItems
{
    private const int BatchSize = 200;

    private readonly IStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseItems"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    public MoodleCourseItems(IStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Finds the items of sources.
    /// </summary>
    /// <param name="sources">The sources, as the importer writes them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The id of the item of each source that has one.</returns>
    public async Task<IReadOnlyDictionary<string, string>> FindAsync(IEnumerable<string> sources, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);

        // The import works in sessions of its own, and what this one read before may be out of date.
        await using var session = _store.CreateSession();

        foreach (var batch in sources.Select(LearningSourceIndexProvider.Truncate).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            foreach (var index in (await session.QueryIndex<LearningSourceIndex>(index => index.SourceIdentifier.IsIn(batch)).ListAsync(cancellationToken)).OrderBy(index => index.Id))
            {
                found.TryAdd(index.SourceIdentifier, index.ContentItemId);
            }
        }

        return found;
    }

    /// <summary>
    /// Gets the version of the items of courses, with the questions of quizzes and surveys.
    /// </summary>
    /// <param name="itemIds">The ids of the items.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The version of each item that is still there, as <see cref="MoodleItemVersion"/> gives it.</returns>
    public async Task<IReadOnlyDictionary<string, string>> GetItemVersionsAsync(IEnumerable<string> itemIds, CancellationToken cancellationToken)
    {
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var session = _store.CreateSession();

        foreach (var batch in itemIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            var items = (await session.Query<ContentItem, ContentItemIndex>(index => index.ContentItemId.IsIn(batch) && index.Latest).ListAsync(cancellationToken)).ToList();
            var surveyIds = items.Select(GetSurveyId).Where(id => !string.IsNullOrEmpty(id)).ToArray();
            var surveys = surveyIds.Length == 0
                ? []
                : (await session.Query<Survey, SurveyIndex>(index => index.ItemId.IsIn(surveyIds), collection: SurveysConstants.CollectionName).ListAsync(cancellationToken))
                    .ToDictionary(survey => survey.ItemId, StringComparer.Ordinal);

            foreach (var item in items)
            {
                versions[item.ContentItemId] = MoodleItemVersion.Of(item, Describe(surveys.GetValueOrDefault(GetSurveyId(item) ?? string.Empty)));
            }
        }

        return versions;
    }

    /// <summary>
    /// Gets the version of a course as the import left it.
    /// </summary>
    /// <param name="courseId">The id of the course.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The version, or <see langword="null"/> when there is no such course.</returns>
    public async Task<string> GetCourseVersionAsync(string courseId, CancellationToken cancellationToken)
    {
        await using var session = _store.CreateSession();

        return GetVersion(await session.Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == courseId && index.Latest).FirstOrDefaultAsync(cancellationToken));
    }

    /// <summary>
    /// Gets the id of the survey an item owns.
    /// </summary>
    /// <param name="item">The item, or <see langword="null"/>.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    public static string GetSurveyId(ContentItem item)
        => item is null ? null
            : item.TryGet<QuizPart>(out var quiz) && !string.IsNullOrEmpty(quiz.SurveyId) ? quiz.SurveyId
            : item.TryGet<CourseSurveyPart>(out var course) ? course.SurveyId
            : null;

    private static JsonObject Describe(Survey survey)
        => survey is null ? null : new JsonObject
        {
            ["draft"] = JsonSerializer.SerializeToNode(survey.Draft),
            ["access"] = JsonSerializer.SerializeToNode(survey.Access),
        };

    /// <summary>
    /// Gets what tells one state of an item from another.
    /// </summary>
    /// <param name="item">The latest version of the item.</param>
    /// <returns>The version, or <see langword="null"/> without an item.</returns>
    public static string GetVersion(ContentItem item)
        => item is null ? null : $"{item.ContentItemVersionId}/{item.ModifiedUtc?.Ticks}";
}
