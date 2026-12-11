using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The responses of a survey as staff see them: the responses list with its filters and the small-group rule of an
/// anonymous survey, whether one response opens on its own, who may void or delete a response, and the responses
/// background upkeep stopped trying. The responses page, the API of the responses and the AI tools all go through it,
/// so they can't drift apart.
/// </summary>
public sealed class SurveyResponseList
{
    private readonly ISession _session;
    private readonly SurveyAnonymousGroups _groups;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResponseList"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="groups">The small-group rule of anonymous surveys.</param>
    /// <param name="serviceProvider">The services, for the respondent names, the score change checks, the response
    /// store and the response service, resolved when used.</param>
    public SurveyResponseList(ISession session, SurveyAnonymousGroups groups, IServiceProvider serviceProvider)
    {
        _session = session;
        _groups = groups;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Lists a page of the responses of a survey as the responses list does. On an anonymous survey nothing lists until
    /// the completed, non-test responses reach the minimum group size, a status too few real responses share is left out,
    /// a response in a group (collector, version, context kind) too small to show is left out, the search matches the
    /// label the list shows (never a response number), and the responses are ordered by their random ids.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="filter">The filters, or <see langword="null"/> for none.</param>
    /// <param name="skip">The responses to skip.</param>
    /// <param name="take">The responses to take.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    public async Task<SurveyResponseListPage> ListAsync(Survey survey, SurveyResponseListFilter filter, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        filter ??= new SurveyResponseListFilter();

        var surveyId = survey.ItemId;
        var query = _session.Query<SurveyResponse, SurveyResponseIndex>(index => index.SurveyId == surveyId, collection: SurveysConstants.ResponsesCollectionName);

        if (Enum.TryParse<SurveyResponseStatus>(filter.Status, out var status))
        {
            var statusName = status.ToString();
            query = query.Where(index => index.Status == statusName);
        }

        var filtersVersion = int.TryParse(filter.Version, out var versionNumber);

        if (filtersVersion)
        {
            query = query.Where(index => index.VersionNumber == versionNumber);
        }

        if (!string.IsNullOrEmpty(filter.CollectorId))
        {
            var collectorId = filter.CollectorId;
            query = query.Where(index => index.CollectorId == collectorId);
        }

        if (!filter.IncludeTest)
        {
            query = query.Where(index => !index.IsTest);
        }

        var anonymous = SurveyAnonymity.IsAnonymous(survey);
        IReadOnlyList<string> labelMatches = anonymous && !string.IsNullOrWhiteSpace(filter.Search)
            ? await _serviceProvider.GetRequiredService<SurveyRespondentNames>().FindByLabelAsync(survey, filter.Search, cancellationToken)
            : [];

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            query = Search(query, filter.Search, anonymous, labelMatches);
        }

        if (filter.UpkeepStopped)
        {
            query = query.Where(index => index.UpkeepFailures >= SurveyMaintenanceService.MaxUpkeepFailures);
        }

        // The shared small-group rule (SurveyGroupGate), counted on the narrowing filters (version, collector, search,
        // upkeep) without the status filter: nothing lists until the completed, non-test responses reach the minimum
        // group size, and a status too few real responses share is left out (all of the list when it is the status
        // filtered to), so filtering to Abandoned can't single out the one person who gave up.
        //
        // A response whose joint key (collector, version, context kind) is in a group too small to show isn't listed, as
        // Details refuses it (SurveyAnonymousAttributes); it leaves the query, so the count and pages leave it out. With a
        // Collector or Version filter, a masked response (shown as "Other") leaves too, or the filter would tell its real
        // collector or version (SurveyAnonymousGroups.ConcealedGroupsAsync). The status counts leave out the same groups.
        var filtersStatus = Enum.TryParse<SurveyResponseStatus>(filter.Status, out var shown);
        var narrowing = new SurveyResultsScope
        {
            CollectorId = filter.CollectorId,
            VersionNumbers = filtersVersion ? [versionNumber] : [],
        };

        IReadOnlyList<SurveyResponseGroup> concealed = anonymous
            ? await _groups.ConcealedGroupsAsync(survey, narrowing, cancellationToken)
            : [];

        SurveyGroupDecision decision;

        if (concealed is null)
        {
            decision = new SurveyGroupDecision { MinimumGroupSize = await _groups.MinimumGroupSizeAsync(survey), HidesAll = true };
        }
        else
        {
            decision = await SurveyGroupGate.DecideAsync(survey, await _groups.SettingsAsync(), filtersStatus ? [shown] : [], async other => await CountRealAsync(surveyId, filter, filtersVersion, versionNumber, other, anonymous, labelMatches, concealed, cancellationToken));
            query = query.Excluding(concealed);
        }

        var page = new SurveyResponseListPage { IsAnonymous = anonymous };

        if (decision.HidesAll)
        {
            page.HiddenBelow = decision.MinimumGroupSize;

            return page;
        }

        if (decision.HiddenStatuses.Count > 0)
        {
            var hidden = decision.HiddenStatuses.Select(value => value.ToString()).ToArray();

            // Test rows are previews by staff, not people, so they stay.
            query = query.Where(index => index.Status.IsNotIn(hidden) || index.IsTest);
            page.HidesSmallStatusGroups = true;
        }

        page.Count = await query.CountAsync(cancellationToken);

        // Response numbers and start times order the responses of the whole site, so an anonymous survey lists by its
        // random ids instead, which order nothing.
        page.Items = (anonymous
            ? await query.OrderBy(index => index.ItemId).Skip(Math.Max(0, skip)).Take(Math.Max(1, take)).ListAsync(cancellationToken)
            : await query.OrderByDescending(index => index.StartedUtc).Skip(Math.Max(0, skip)).Take(Math.Max(1, take)).ListAsync(cancellationToken)).ToList();

        return page;
    }

    /// <summary>
    /// Decides whether one response of a survey opens on its own, as the Details page decides: a test response or a
    /// response of an identified survey always; a real response of an anonymous survey only when its status may show
    /// among the survey's responses and its group (collector, version, context kind) isn't too small. Both refusals are
    /// one answer, so a refusal doesn't tell which of the response's groups is small.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision, with the attributes the response may show when it opens.</returns>
    public async Task<SurveyResponseOpening> OpenAsync(Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentNullException.ThrowIfNull(response);

        if (response.IsTest || !SurveyAnonymity.IsAnonymous(survey))
        {
            return new SurveyResponseOpening { Shows = true, Attributes = SurveyRowAttributes.All };
        }

        if (!await _groups.ShowsAsync(survey, response, cancellationToken))
        {
            return new SurveyResponseOpening { MinimumGroupSize = await _groups.MinimumGroupSizeAsync(survey) };
        }

        return new SurveyResponseOpening
        {
            Shows = true,
            Attributes = (await _groups.AttributesAsync(survey, cancellationToken)).Of(response),
        };
    }

    /// <summary>
    /// Gets whether a user may void or delete one response, on top of the right to delete the survey's responses: nobody
    /// voids or deletes their own response, which would give a failed attempt back, and voiding or deleting a completed,
    /// scored response changes a given grade, so every score change check must allow it (with Learning Assessments,
    /// Override grades on a survey a course item owns).
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public async Task<bool> MayRemoveAsync(ClaimsPrincipal user, Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
        => !SurveyOwnWork.IsOwn(user, response)
            && (!SurveyScoreChangeChecks.RemovingChangesGivenScore(response)
            || _serviceProvider.GetService<SurveyScoreChangeChecks>() is not { } checks
            || await checks.AllowAsync(user, survey, response, cancellationToken));

    /// <summary>
    /// Voids or deletes responses of a survey, as the responses list's bulk action does: at most a page of them, only the
    /// ones of the survey, and only those the user may remove (<see cref="MayRemoveAsync"/>). A response being changed
    /// elsewhere stops the run, since the session takes no more after a refused save; the rest are left for another try.
    /// The caller checks the right to delete the survey's responses first.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="responseIds">The responses.</param>
    /// <param name="kind">Void or delete, or <see langword="null"/> to change nothing.</param>
    /// <param name="reason">Why the responses are voided.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done.</returns>
    public async Task<SurveyResponseRemovalResult> RemoveAsync(
        ClaimsPrincipal user,
        Survey survey,
        IEnumerable<string> responseIds,
        SurveyResponseRemovalKind? kind,
        string reason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var store = _serviceProvider.GetRequiredService<SurveyResponseStore>();
        var responses = _serviceProvider.GetRequiredService<ISurveyResponseService>();
        var actor = SurveyUserIds.Of(user);
        var result = new SurveyResponseRemovalResult();

        foreach (var responseId in responseIds?.Take(SurveysConstants.PageSize) ?? [])
        {
            var response = string.IsNullOrEmpty(responseId) ? null : await store.FindByIdAsync(responseId, cancellationToken);

            if (response is null || response.SurveyId != survey.ItemId)
            {
                result.NotFound.Add(responseId);

                continue;
            }

            // Nobody voids or deletes their own response, which would give a failed attempt back; a given grade changes
            // only for whoever may change scores.
            if (!await MayRemoveAsync(user, survey, response, cancellationToken))
            {
                result.Refused.Add(responseId);

                continue;
            }

            var outcome = kind switch
            {
                SurveyResponseRemovalKind.Void => await responses.VoidAsync(responseId, actor, reason, cancellationToken),
                SurveyResponseRemovalKind.Delete => await responses.DeleteAsync(responseId, actor, cancellationToken),
                _ => null,
            };

            if (outcome?.Succeeded == true)
            {
                result.Done.Add(responseId);
            }
            else if (outcome?.Error == SurveyErrorCode.Busy)
            {
                // A response being changed elsewhere refused the save, and after a refused save the request's session
                // takes no more: the rest are left for another try.
                result.Busy = true;

                break;
            }
            else if (outcome is not null)
            {
                result.Failed.Add(responseId);
            }
        }

        return result;
    }

    /// <summary>
    /// Counts the responses of a survey background upkeep stopped trying after too many failures in a row.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The count.</returns>
    public Task<int> CountUpkeepStoppedAsync(string surveyId, CancellationToken cancellationToken = default)
        => _session.QueryIndex<SurveyResponseIndex>(index => index.SurveyId == surveyId && index.UpkeepFailures >= SurveyMaintenanceService.MaxUpkeepFailures, collection: SurveysConstants.ResponsesCollectionName)
            .CountAsync(cancellationToken);

    /// <summary>
    /// Has background upkeep try again, on its next run, a page of the responses of a survey it stopped trying: their
    /// failure counts are cleared under each response's lock. A response being changed right now is left for another
    /// try, and stops the run, since the session takes no more after a refused save. The caller checks the right to
    /// retry the upkeep of the survey first.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The responses cleared.</returns>
    public async Task<int> RetryUpkeepAsync(string surveyId, CancellationToken cancellationToken = default)
    {
        var responses = _serviceProvider.GetRequiredService<SurveyResponseService>();
        var stopped = await _session.QueryIndex<SurveyResponseIndex>(index => index.SurveyId == surveyId && index.UpkeepFailures >= SurveyMaintenanceService.MaxUpkeepFailures, collection: SurveysConstants.ResponsesCollectionName)
            .Take(SurveysConstants.PageSize)
            .ListAsync(cancellationToken);
        var cleared = 0;

        foreach (var row in stopped)
        {
            var result = await responses.ClearUpkeepFailuresAsync(row.ItemId, cancellationToken);

            // A response being changed right now is left for another try: after a refused save the session takes no more.
            if (result.Error == SurveyErrorCode.Busy)
            {
                break;
            }

            if (result.Succeeded)
            {
                cleared++;
            }
        }

        return cleared;
    }

    private async Task<long> CountRealAsync(
        string surveyId,
        SurveyResponseListFilter filter,
        bool filtersVersion,
        int versionNumber,
        SurveyResponseStatus status,
        bool anonymous,
        IReadOnlyList<string> labelMatches,
        IReadOnlyList<SurveyResponseGroup> concealed,
        CancellationToken cancellationToken)
    {
        var statusName = status.ToString();
        var query = _session.Query<SurveyResponse, SurveyResponseIndex>(index => index.SurveyId == surveyId && index.Status == statusName && !index.IsTest, collection: SurveysConstants.ResponsesCollectionName);

        if (filtersVersion)
        {
            query = query.Where(index => index.VersionNumber == versionNumber);
        }

        if (!string.IsNullOrEmpty(filter.CollectorId))
        {
            var collectorId = filter.CollectorId;
            query = query.Where(index => index.CollectorId == collectorId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            query = Search(query, filter.Search, anonymous, labelMatches);
        }

        if (filter.UpkeepStopped)
        {
            query = query.Where(index => index.UpkeepFailures >= SurveyMaintenanceService.MaxUpkeepFailures);
        }

        // The groups the list leaves out don't count towards a status either, or a status would show on responses the
        // list can't list.
        return await query.Excluding(concealed).CountAsync(cancellationToken);
    }

    // An anonymous survey shows no response number (see SurveyAnonymity.ResponseLabel), so it can't be searched by one
    // either: searching another survey's number would tell whether that person's next response is here. It searches the
    // label it shows, a keyed hash of the id, matched whole within the survey (labelMatches, from
    // SurveyRespondentNames.FindByLabelAsync).
    private static IQuery<SurveyResponse, SurveyResponseIndex> Search(IQuery<SurveyResponse, SurveyResponseIndex> query, string text, bool anonymous, IReadOnlyList<string> labelMatches)
    {
        var search = text.Trim();

        if (anonymous)
        {
            var ids = labelMatches is { Count: > 0 } ? labelMatches.ToArray() : [string.Empty];

            return query.Where(index => index.ItemId.IsIn(ids));
        }

        return query.Where(index => index.Number.Contains(search));
    }
}

/// <summary>
/// The filters of the responses list.
/// </summary>
public sealed class SurveyResponseListFilter
{
    /// <summary>
    /// Gets or sets the status, as a <see cref="SurveyResponseStatus"/> name, or <see langword="null"/> for all.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the version number, as text, or <see langword="null"/> for all.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or sets the collector id, or <see langword="null"/> for all.
    /// </summary>
    public string CollectorId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether test responses (previews by staff) are listed.
    /// </summary>
    public bool IncludeTest { get; set; }

    /// <summary>
    /// Gets or sets the search: a response number on an identified survey, the whole label on an anonymous one.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only the responses background upkeep stopped trying are listed.
    /// </summary>
    public bool UpkeepStopped { get; set; }
}

/// <summary>
/// A page of the responses list.
/// </summary>
public sealed class SurveyResponseListPage
{
    /// <summary>
    /// Gets or sets the responses the filters select, on every page.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the responses of the page.
    /// </summary>
    public IReadOnlyList<SurveyResponse> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the minimum group size when nothing lists because too few responses are completed, otherwise 0.
    /// </summary>
    public int HiddenBelow { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether statuses too few responses share are left out.
    /// </summary>
    public bool HidesSmallStatusGroups { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the survey is anonymous.
    /// </summary>
    public bool IsAnonymous { get; set; }
}

/// <summary>
/// Whether one response opens on its own.
/// </summary>
public sealed class SurveyResponseOpening
{
    /// <summary>
    /// Gets or sets a value indicating whether it opens.
    /// </summary>
    public bool Shows { get; set; }

    /// <summary>
    /// Gets or sets the minimum group size of the survey, when it doesn't open.
    /// </summary>
    public int MinimumGroupSize { get; set; }

    /// <summary>
    /// Gets or sets the attributes (collector, version, context kind) the response may show, when it opens.
    /// </summary>
    public SurveyRowAttributes Attributes { get; set; } = SurveyRowAttributes.All;
}

/// <summary>
/// How responses are removed.
/// </summary>
public enum SurveyResponseRemovalKind
{
    /// <summary>
    /// Voided: kept, but they stop counting.
    /// </summary>
    Void,

    /// <summary>
    /// Deleted for good.
    /// </summary>
    Delete,
}

/// <summary>
/// What a removal of responses did.
/// </summary>
public sealed class SurveyResponseRemovalResult
{
    /// <summary>
    /// Gets the responses voided or deleted.
    /// </summary>
    public List<string> Done { get; } = [];

    /// <summary>
    /// Gets the responses left as they were: the user's own, or with a grade the user may not change.
    /// </summary>
    public List<string> Refused { get; } = [];

    /// <summary>
    /// Gets the ids that are not responses of the survey.
    /// </summary>
    public List<string> NotFound { get; } = [];

    /// <summary>
    /// Gets the responses the change failed on, for another reason than being busy.
    /// </summary>
    public List<string> Failed { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether a response being changed elsewhere stopped the run.
    /// </summary>
    public bool Busy { get; set; }
}
