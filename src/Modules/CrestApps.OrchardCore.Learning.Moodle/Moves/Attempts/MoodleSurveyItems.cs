using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// The surveys behind the quizzes, feedback and choices that were moved.
/// </summary>
internal sealed class MoodleSurveyItems
{
    private readonly IContentManager _contentManager;
    private readonly ISurveyManager _surveys;
    private readonly ISurveyPublisher _publisher;
    private readonly ISurveyVersionCache _versions;
    private readonly Dictionary<string, MoodleSurveyItem> _items = new(StringComparer.Ordinal);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSurveyItems"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="surveys">The surveys.</param>
    /// <param name="publisher">Publishes a survey.</param>
    /// <param name="versions">The published versions.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoodleSurveyItems(
        IContentManager contentManager,
        ISurveyManager surveys,
        ISurveyPublisher publisher,
        ISurveyVersionCache versions,
        IStringLocalizer<MoodleSurveyItems> stringLocalizer)
    {
        _contentManager = contentManager;
        _surveys = surveys;
        _publisher = publisher;
        _versions = versions;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the survey of a course item.
    /// </summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The item with its survey, or <see langword="null"/> when it has none.</returns>
    public async Task<MoodleSurveyItem> FindAsync(string itemId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return null;
        }

        if (!_items.TryGetValue(itemId, out var found))
        {
            var item = await _contentManager.GetAsync(itemId, VersionOptions.Latest);
            var surveyId = item is null ? null
                : item.TryGet<QuizPart>(out var quiz) && !string.IsNullOrEmpty(quiz.SurveyId) ? quiz.SurveyId
                : item.TryGet<CourseSurveyPart>(out var course) ? course.SurveyId : null;
            var survey = string.IsNullOrEmpty(surveyId) ? null : await _surveys.FindByIdAsync(surveyId, cancellationToken);

            _items[itemId] = found = survey is null ? null : new MoodleSurveyItem(item, survey)
            {
                Version = string.IsNullOrEmpty(survey.PublishedVersionId) ? null : await _versions.GetPublishedAsync(survey, cancellationToken),
            };
        }

        return found;
    }

    /// <summary>
    /// Publishes the survey of an item that was never published. The course items decide who sees it, so it can be
    /// published before the course is.
    /// </summary>
    /// <param name="item">The item with its survey.</param>
    /// <param name="userId">The person who runs the move.</param>
    /// <param name="withChanges">Whether a survey that was published before is published again when it has changes.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the survey has a published version.</returns>
    public async Task<bool> PublishAsync(MoodleSurveyItem item, string userId, bool withChanges, CancellationToken cancellationToken)
    {
        if (item.Version is null || (withChanges && item.Survey.HasUnpublishedChanges))
        {
            var published = await _publisher.PublishAsync(item.Survey.ItemId, S["Moved from Moodle"], userId, cancellationToken);

            if (published.Succeeded)
            {
                item.Version = published.Version;
            }
        }

        return item.Version is not null;
    }
}
