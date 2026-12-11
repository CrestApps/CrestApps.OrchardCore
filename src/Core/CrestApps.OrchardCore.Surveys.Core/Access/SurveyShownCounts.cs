using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Access;

/// <summary>
/// Counts a survey's responses, narrowed by versions, dates, a collector or a context, the way the responses list shows
/// them (<see cref="SurveyAnonymousGroups"/>): an anonymous survey shows no count until enough people completed it, no
/// status too few responses share, and none of the responses of the groups the narrowing would give away. An identified
/// survey counts every response.
/// </summary>
public sealed class SurveyShownCounts
{
    private readonly SurveyResultsQueries _queries;
    private readonly SurveyAnonymousGroups _groups;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyShownCounts"/> class.
    /// </summary>
    /// <param name="queries">The results queries.</param>
    /// <param name="groups">The small-group rule of anonymous surveys.</param>
    public SurveyShownCounts(SurveyResultsQueries queries, SurveyAnonymousGroups groups)
    {
        _queries = queries;
        _groups = groups;
    }

    /// <summary>
    /// Counts the responses a narrowing selects by status.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="narrowing">The narrowing filters (versions, dates, collector, context); its status and test filters
    /// are ignored.</param>
    /// <param name="shown">The statuses counted, or empty for every status.</param>
    /// <param name="includeTest">Whether test responses are counted too.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts, without the statuses the rule hides.</returns>
    public async Task<SurveyShownStatusCounts> CountByStatusAsync(Survey survey, SurveyResultsScope narrowing, IReadOnlyCollection<SurveyResponseStatus> shown, bool includeTest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        shown ??= [];

        var decision = await _groups.DecideAsync(survey, narrowing, shown, cancellationToken);

        if (decision.HidesAll)
        {
            return new SurveyShownStatusCounts { MinimumGroupSize = decision.MinimumGroupSize, HidesAll = true };
        }

        var concealed = await _groups.ConcealedGroupsAsync(survey, narrowing, cancellationToken);

        if (concealed is null)
        {
            return new SurveyShownStatusCounts { MinimumGroupSize = decision.MinimumGroupSize, HidesAll = true };
        }

        var counts = await _queries.CountByStatusAsync(Scope(survey, narrowing, concealed, shown, includeTest), cancellationToken);

        // A status the rule hides is left out whole, test responses and all, so its count can't be worked out from the rest.
        return new SurveyShownStatusCounts
        {
            MinimumGroupSize = decision.MinimumGroupSize,
            HiddenStatuses = decision.HiddenStatuses,
            Counts = counts
                .Where(entry => !decision.HiddenStatuses.Contains(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value),
        };
    }

    /// <summary>
    /// Counts the real (non-test) responses a narrowing selects that the responses list shows, as
    /// <see cref="SurveyAnonymousGroups.CountShownAsync"/> does for the whole survey.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="narrowing">The narrowing filters, or <see langword="null"/> for every response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The count, or <see langword="null"/> when the list shows none of them yet.</returns>
    public async Task<long?> CountShownAsync(Survey survey, SurveyResultsScope narrowing, CancellationToken cancellationToken = default)
    {
        var counts = await CountByStatusAsync(survey, narrowing, [], includeTest: false, cancellationToken);

        return counts.HidesAll ? null : counts.Counts.Values.Sum();
    }

    private static SurveyResultsScope Scope(Survey survey, SurveyResultsScope narrowing, IReadOnlyList<SurveyResponseGroup> concealed, IReadOnlyCollection<SurveyResponseStatus> shown, bool includeTest)
        => new()
        {
            SurveyId = survey.ItemId,
            VersionNumbers = narrowing?.VersionNumbers ?? [],
            FromUtc = narrowing?.FromUtc,
            ToUtc = narrowing?.ToUtc,
            CollectorId = narrowing?.CollectorId,
            ContextKind = narrowing?.ContextKind,
            IncludeTest = includeTest,
            CompletedOnly = false,
            Statuses = [.. shown],
            HiddenGroups = [.. concealed],
        };
}
