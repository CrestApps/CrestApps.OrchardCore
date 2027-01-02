using System.Globalization;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Reads and writes the responses that quiz attempts and survey answers become.
/// </summary>
internal sealed class MoodleResponses
{
    private readonly SurveyResponseStore _store;
    private readonly ISurveyResponseImporter _importer;
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleResponses"/> class.
    /// </summary>
    /// <param name="store">The responses.</param>
    /// <param name="importer">Writes past responses.</param>
    /// <param name="session">The session.</param>
    public MoodleResponses(SurveyResponseStore store, ISurveyResponseImporter importer, ISession session)
    {
        _store = store;
        _importer = importer;
        _session = session;
    }

    /// <summary>
    /// Gets how the responses of earlier runs are now.
    /// </summary>
    /// <param name="ids">The responses.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A version for each response that is still there.</returns>
    public async Task<IReadOnlyDictionary<string, string>> GetVersionsAsync(IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var known = ids.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();

        return known.Count == 0
            ? new Dictionary<string, string>()
            : (await _store.GetAsync(known, cancellationToken)).ToDictionary(response => response.ItemId, GetVersion, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets responses.
    /// </summary>
    /// <param name="ids">The responses.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Those that are there, by id.</returns>
    public async Task<IReadOnlyDictionary<string, SurveyResponse>> GetAsync(IEnumerable<string> ids, CancellationToken cancellationToken)
        => (await _store.GetAsync(ids.Distinct(StringComparer.Ordinal).ToList(), cancellationToken)).ToDictionary(response => response.ItemId, StringComparer.Ordinal);

    /// <summary>
    /// Gets the responses of enrollments to one survey.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="enrollmentIds">The enrollments.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The responses by enrollment.</returns>
    public async Task<ILookup<string, SurveyResponse>> ListByEnrollmentsAsync(string surveyId, IEnumerable<string> enrollmentIds, CancellationToken cancellationToken)
    {
        var contexts = enrollmentIds.Distinct(StringComparer.Ordinal).Select(id => LearningSurveyContexts.Enrollment(id).ToString()).ToArray();
        var responses = await _session
            .Query<SurveyResponse, SurveyResponseIndex>(index => index.SurveyId == surveyId && !index.IsTest && index.ContextRef.IsIn(contexts), collection: SurveysConstants.ResponsesCollectionName)
            .ListAsync(cancellationToken);

        return responses.ToLookup(LearningSurveyContexts.EnrollmentIdOf, StringComparer.Ordinal);
    }

    /// <summary>
    /// Writes the response of a learner.
    /// </summary>
    /// <param name="item">The quiz or survey.</param>
    /// <param name="response">The response. Its id is that of an earlier run, or none.</param>
    /// <param name="learner">Who gave it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stored response.</returns>
    public async Task<SurveyResponse> SaveAsync(MoodleSurveyItem item, SurveyResponse response, MoodleLearner learner, CancellationToken cancellationToken)
    {
        response.UserId = learner.UserId;
        response.Context = LearningSurveyContexts.Enrollment(learner.Enrollment.ItemId);
        response.SurveyVersionId = item.Version.ItemId;
        response.VersionNumber = item.Version.Number;
        response.ImportedFrom = MoodleConstants.Importer;

        return (await _importer.ImportAsync(new SurveyResponseImport { Survey = item.Survey, Response = response, CountsTowardLimits = true }, cancellationToken)).Response;
    }

    /// <summary>
    /// Writes the anonymous responses of a survey in place of those an earlier run wrote.
    /// </summary>
    /// <param name="item">The survey.</param>
    /// <param name="responses">The responses.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that represents the work.</returns>
    public async Task ReplaceAnonymousAsync(MoodleSurveyItem item, IReadOnlyList<SurveyResponse> responses, CancellationToken cancellationToken)
    {
        foreach (var earlier in await ListAnonymousAsync(item.Survey.ItemId, cancellationToken))
        {
            await _store.DeleteAsync(earlier, cancellationToken);
        }

        foreach (var response in responses)
        {
            response.SurveyVersionId = item.Version.ItemId;
            response.VersionNumber = item.Version.Number;
            response.ImportedFrom = MoodleConstants.Importer;
            await _importer.ImportAsync(new SurveyResponseImport { Survey = item.Survey, Response = response }, cancellationToken);
        }
    }

    /// <summary>
    /// Gets the anonymous responses that came from Moodle.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The responses.</returns>
    public async Task<IReadOnlyList<SurveyResponse>> ListAnonymousAsync(string surveyId, CancellationToken cancellationToken)
    {
        var context = new RecordRef(LearningSurveyContexts.EnrollmentKind, SurveyAnonymity.HiddenContextId).ToString();
        var responses = await _session
            .Query<SurveyResponse, SurveyResponseIndex>(index => index.SurveyId == surveyId && index.UserId == null && index.ContextRef == context, collection: SurveysConstants.ResponsesCollectionName)
            .ListAsync(cancellationToken);

        return [.. responses.Where(response => response.ImportedFrom == MoodleConstants.Importer)];
    }

    /// <summary>
    /// Gets a text that changes when somebody here changes a response or takes the person out of it.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>The version.</returns>
    public static string GetVersion(SurveyResponse response)
        => MoodleHash.Of(
            response.Status.ToString(),
            response.Grading.ToString(),
            response.Score?.ToString("0.#####", CultureInfo.InvariantCulture),
            response.Feedback,
            response.UserId,
            (response.ScoreHistory?.Count ?? 0).ToString(CultureInfo.InvariantCulture),
            response.AnonymizedUtc?.Ticks.ToString(CultureInfo.InvariantCulture));
}
