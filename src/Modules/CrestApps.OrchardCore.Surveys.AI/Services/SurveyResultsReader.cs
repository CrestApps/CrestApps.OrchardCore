using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// Reads the results of a survey for AI tools, through each question type's analyzer, for people who may read its
/// responses, with the filters of the Survey Results report (versions, collector, context, test responses), response
/// counts by status, a comparison across the choices of one question and a trend over time. Every count follows the
/// small-group rule of an anonymous survey exactly as the reports do: nothing shows while fewer completed responses than
/// its minimum group size (never below the site's floor) match the filters, a question too few answered shows nothing,
/// a column of a comparison or a period of a trend too few share is left out and counted, and a trend groups an
/// anonymous survey's responses by whole days in the site's time zone. Written answers are left out unless asked for;
/// when they are given, they are cleaned of links and markdown and labeled as untrusted respondent text, because a
/// respondent could write a prompt injection.
/// </summary>
public sealed class SurveyResultsReader
{
    /// <summary>
    /// The most periods of a trend given back: the most recent ones.
    /// </summary>
    public const int MaxTrendPeriods = 120;

    private const int MaxTextSamples = 10;
    private const string Refused = "Nothing was read";

    private readonly ISurveyManager _surveys;
    private readonly ISurveyVersionCache _versions;
    private readonly ISurveyAuthorizationService _authorization;
    private readonly ISurveyAnswerAggregates _aggregates;
    private readonly ISurveyControlRegistry _registry;
    private readonly ISiteService _siteService;
    private readonly SurveyResultsSelector _selector;
    private readonly SurveyShownCounts _shownCounts;
    private readonly SurveyResultsTrends _trends;
    private readonly SurveyCollectorStore _collectors;
    private readonly SurveyContextKindOptions _contextKinds;
    private readonly SurveyCrossTabulator _crossTabulator;
    private readonly SurveyAudienceParticipation _participation;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResultsReader"/> class.
    /// </summary>
    /// <param name="surveys">The survey manager.</param>
    /// <param name="versions">The version cache.</param>
    /// <param name="authorization">The survey authorization service.</param>
    /// <param name="aggregates">The answer aggregates.</param>
    /// <param name="registry">The question type registry.</param>
    /// <param name="siteService">The site service, for the site's minimum group size floor.</param>
    /// <param name="selector">What the filters select; without it, only the published version is read.</param>
    /// <param name="shownCounts">The response counts by status; without it, none are given.</param>
    /// <param name="trends">The trends; without it, none are given.</param>
    /// <param name="collectors">The collector store, to find a collector by name.</param>
    /// <param name="contextKinds">The kinds of context responses are given in.</param>
    /// <param name="participation">The participation of a user audience; without it, none is given.</param>
    public SurveyResultsReader(
        ISurveyManager surveys,
        ISurveyVersionCache versions,
        ISurveyAuthorizationService authorization,
        ISurveyAnswerAggregates aggregates,
        ISurveyControlRegistry registry,
        ISiteService siteService,
        SurveyResultsSelector selector = null,
        SurveyShownCounts shownCounts = null,
        SurveyResultsTrends trends = null,
        SurveyCollectorStore collectors = null,
        IOptions<SurveyContextKindOptions> contextKinds = null,
        SurveyAudienceParticipation participation = null)
    {
        _surveys = surveys;
        _versions = versions;
        _authorization = authorization;
        _aggregates = aggregates;
        _registry = registry;
        _siteService = siteService;
        _selector = selector;
        _shownCounts = shownCounts;
        _trends = trends;
        _collectors = collectors;
        _contextKinds = contextKinds?.Value;
        _crossTabulator = new SurveyCrossTabulator(aggregates, registry);
        _participation = participation;
    }

    /// <summary>
    /// Finds a survey by id or technical name.
    /// </summary>
    /// <param name="reference">The id or name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or <see langword="null"/>.</returns>
    public async Task<Survey> FindAsync(string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        return await _surveys.FindByIdAsync(reference.Trim(), cancellationToken)
            ?? await _surveys.FindByNameAsync(reference.Trim(), cancellationToken);
    }

    /// <summary>
    /// Reads the results of a survey's published version, without written answers.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results, or a sentence that says why there are none.</returns>
    public Task<object> ReadAsync(ClaimsPrincipal user, Survey survey, CancellationToken cancellationToken)
        => ReadAsync(user, survey, new SurveyResultsRequest(), cancellationToken);

    /// <summary>
    /// Reads the results of a survey's published version.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="includeSamples">Whether a few written answers per question are given, as untrusted respondent text.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results, or a sentence that says why there are none.</returns>
    public Task<object> ReadAsync(ClaimsPrincipal user, Survey survey, bool includeSamples, CancellationToken cancellationToken)
        => ReadAsync(user, survey, new SurveyResultsRequest { IncludeSamples = includeSamples }, cancellationToken);

    /// <summary>
    /// Reads the results of a survey with filters, counts by status, a comparison and a trend.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="request">What is asked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results, or a sentence that says why there are none.</returns>
    public async Task<object> ReadAsync(ClaimsPrincipal user, Survey survey, SurveyResultsRequest request, CancellationToken cancellationToken)
    {
        request ??= new SurveyResultsRequest();

        if (survey is null || !await _authorization.AuthorizeAsync(user, survey, SurveyOperation.ViewResponses, cancellationToken))
        {
            return "The survey was not found, or the user isn't allowed to read its results.";
        }

        var (filter, filterError) = await FilterAsync(survey, request, cancellationToken);

        if (filterError is not null)
        {
            return filterError;
        }

        var selection = await SelectAsync(survey, filter, cancellationToken);

        if (selection?.Definition is null)
        {
            return "The survey has not been published, so it has no results.";
        }

        var missing = request.VersionNumbers.Where(number => !selection.VersionNumbers.Contains(number)).ToList();

        if (missing.Count > 0)
        {
            return $"{Refused}: the survey has no version {string.Join(", ", missing)}. Its versions are {string.Join(", ", selection.VersionNumbers)}.";
        }

        var (shown, statusError) = Statuses(request.Status);

        if (statusError is not null)
        {
            return statusError;
        }

        var questions = AllQuestions(selection.Definition);
        SurveyQuestion crossTabQuestion = null;
        SurveyQuestion trendQuestion = null;

        if (!string.IsNullOrWhiteSpace(request.CrossTab))
        {
            var eligible = questions.Where(_crossTabulator.CanSegmentBy).ToList();
            crossTabQuestion = Find(eligible, request.CrossTab);

            if (crossTabQuestion is null)
            {
                return $"{Refused}: '{request.CrossTab.Trim()}' is not a question with choices (and no rows) of these versions. The answers can be compared across: {Names(eligible)}.";
            }
        }

        if (request.WantsTrend)
        {
            if (_trends is null)
            {
                return $"{Refused}: trends are not available on this site.";
            }

            if (!string.IsNullOrWhiteSpace(request.TrendPeriod) && !SurveyTrendPeriods.IsValid(request.TrendPeriod.Trim().ToLowerInvariant()))
            {
                return $"{Refused}: the trend period must be one of {string.Join(", ", SurveyTrendPeriods.All)}.";
            }

            if (!string.IsNullOrWhiteSpace(request.TrendQuestion))
            {
                var eligible = questions.Where(_trends.CanFollow).ToList();
                trendQuestion = Find(eligible, request.TrendQuestion);

                if (trendQuestion is null)
                {
                    return $"{Refused}: '{request.TrendQuestion.Trim()}' is not a rating, score or number question of these versions. A trend can follow: {Names(eligible)}; or leave trendQuestion out to follow the completed responses.";
                }
            }
        }

        var audience = request.Audience?.Trim();

        if (!string.IsNullOrEmpty(audience))
        {
            // As the Survey Participation report: an anonymous survey records no one. Only the survey's own audiences are
            // read here; the report also opens any audience to a person who may manage user audiences.
            if (selection.IsAnonymous)
            {
                return $"{Refused}: the survey is anonymous, so it does not record who responded.";
            }

            if (_participation?.IsAvailable != true)
            {
                return $"{Refused}: user audiences are not available on this site.";
            }

            var own = SurveyAudiences.Own(survey);

            if (!own.Contains(audience))
            {
                return own.Count == 0
                    ? $"{Refused}: the survey is not for a list of user audiences, so no audience's participation can be read."
                    : $"{Refused}: '{audience}' is not one of the survey's own audiences. They are: {string.Join(", ", own.Order(StringComparer.Ordinal))}.";
            }
        }

        // The completed, real responses the filters select: the answers the questions are read from.
        var responses = await _aggregates.CountResponsesAsync(selection.AnswerFilter, cancellationToken);

        if (selection.IsTooSmall(responses))
        {
            return Narrowed(filter)
                ? "The survey is anonymous and fewer responses than its minimum group size match these filters, so its results are not shown."
                : "The survey is anonymous and has fewer responses than its minimum group size, so its results are not shown yet.";
        }

        var format = new SurveyFormatContext { Definition = selection.Definition, Culture = CultureInfo.CurrentUICulture };
        var context = new SurveyAnalysisContext
        {
            Survey = survey,
            Filter = selection.AnswerFilter,
            Aggregates = _aggregates,
            Culture = CultureInfo.CurrentUICulture,
            Format = format,
            MinimumGroupSize = selection.MinimumGroupSize,
        };

        var results = new List<object>();

        foreach (var question in questions)
        {
            if (_registry.GetAnalyzer(question.ControlType) is not { } analyzer)
            {
                continue;
            }

            var summary = await analyzer.SummarizeAsync(question, context, cancellationToken);
            // The analyzers' rule (SurveyAnalyzerBase.IsTooSmall): a question fewer people answered than the minimum shows
            // nothing, not even how many answered it.
            var tooFew = selection.MinimumGroupSize > 0
                && (summary.Answered < selection.MinimumGroupSize || (summary.Responses > 0 && summary.Responses < selection.MinimumGroupSize));
            // An imported version is not checked for duplicate choice ids, so the first choice of an id names it.
            var choices = SurveyChoiceSource.GetChoices(question, selection.Definition)
                .Where(choice => choice is not null)
                .GroupBy(choice => choice.Id ?? string.Empty, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Text, StringComparer.Ordinal);
            var samples = request.IncludeSamples && !tooFew
                ? (summary.TextSamples ?? []).Select(SurveyRespondentText.Clean).Where(text => text.Length > 0).Take(MaxTextSamples).ToList()
                : null;

            results.Add(new
            {
                name = question.Name,
                title = question.Title,
                type = question.ControlType,
                answered = tooFew ? (long?)null : summary.Answered,
                hidden = tooFew ? "Too few answers to show this question without identifying respondents." : null,
                choices = tooFew ? null : (summary.ChoiceCounts ?? []).Select(pair => new { text = choices.TryGetValue(pair.Key, out var text) ? text : pair.Key, count = pair.Value }),
                numbers = tooFew || summary.Numbers is null ? null : new { count = summary.Numbers.Count, average = summary.Numbers.Average, min = summary.Numbers.Min, max = summary.Numbers.Max, median = summary.Numbers.Median },
                untrustedRespondentAnswers = samples is { Count: > 0 } ? samples : null,
            });
        }

        return new
        {
            survey = survey.Title,
            name = survey.Name,
            version = selection.Versions.Count == 1 ? selection.Versions[0].Number : (int?)null,
            versions = selection.AllVersions ? null : selection.Versions.Select(version => version.Number).ToList(),
            allVersions = selection.AllVersions ? true : (bool?)null,
            filters = Narrowed(filter) || request.IncludeTest || shown.Count > 0
                ? new { collector = filter.CollectorId, context = filter.ContextKind, includeTest = request.IncludeTest, statuses = shown.Select(status => status.ToString()) }
                : null,
            responses,
            note = "Questions count completed responses that are not tests; status, includeTest and the counts by status apply to responsesByStatus only.",
            responsesByStatus = await StatusCountsAsync(survey, selection, shown, request.IncludeTest, cancellationToken),
            anonymous = selection.IsAnonymous ? new { minimumGroupSize = selection.MinimumGroupSize } : null,
            notice = request.IncludeSamples ? SurveyRespondentText.Notice : null,
            questions = results,
            crossTab = crossTabQuestion is null ? null : await CrossTabAsync(selection, crossTabQuestion, cancellationToken),
            trend = request.WantsTrend ? await TrendAsync(selection, trendQuestion, request.TrendPeriod, cancellationToken) : null,
            participation = string.IsNullOrEmpty(audience) ? null : await ParticipationAsync(selection, audience, cancellationToken),
        };
    }

    private async Task<(SurveyResultsFilter Filter, string Error)> FilterAsync(Survey survey, SurveyResultsRequest request, CancellationToken cancellationToken)
    {
        var filter = new SurveyResultsFilter
        {
            Version = string.IsNullOrWhiteSpace(request.Version) ? SurveyResultsFilter.PublishedVersion : request.Version.Trim().ToLowerInvariant(),
            VersionNumbers = request.VersionNumbers ?? [],
            IncludeTest = request.IncludeTest,
        };

        if (filter.Version is not SurveyResultsFilter.PublishedVersion and not SurveyResultsFilter.AllVersions)
        {
            return (null, $"{Refused}: version must be published or all, or give versionNumbers.");
        }

        if (!string.IsNullOrWhiteSpace(request.Collector))
        {
            var collectors = _collectors is null ? [] : await _collectors.ListBySurveyAsync(survey.ItemId, cancellationToken);
            var reference = request.Collector.Trim();
            var collector = collectors.FirstOrDefault(item => string.Equals(item.ItemId, reference, StringComparison.Ordinal))
                ?? collectors.FirstOrDefault(item => string.Equals(item.Name, reference, StringComparison.OrdinalIgnoreCase));

            if (collector is null)
            {
                return (null, collectors.Count == 0
                    ? $"{Refused}: the survey has no collector '{reference}'."
                    : $"{Refused}: the survey has no collector '{reference}'. Its collectors are: {string.Join("; ", collectors.Select(item => $"{item.Name} (id {item.ItemId})"))}.");
            }

            filter.CollectorId = collector.ItemId;
        }

        if (!string.IsNullOrWhiteSpace(request.Context))
        {
            var kinds = _contextKinds?.Kinds.Keys.ToList() ?? [];
            var kind = kinds.FirstOrDefault(item => string.Equals(item, request.Context.Trim(), StringComparison.OrdinalIgnoreCase));

            if (kind is null)
            {
                return (null, kinds.Count == 0
                    ? $"{Refused}: responses on this site are not given in any context."
                    : $"{Refused}: '{request.Context.Trim()}' is not a kind of context. The kinds are: {string.Join(", ", kinds)}.");
            }

            filter.ContextKind = kind;
        }

        return (filter, null);
    }

    private async Task<SurveyResultsSelection> SelectAsync(Survey survey, SurveyResultsFilter filter, CancellationToken cancellationToken)
    {
        if (_selector is not null)
        {
            return await _selector.SelectAsync(survey, filter, cancellationToken);
        }

        // Without the version store only the published version can be read.
        var published = await _versions.GetPublishedAsync(survey, cancellationToken);

        return published is null
            ? null
            : SurveyResultsSelection.Create(survey, [published], filter, await SettingsAsync(), TimeZoneInfo.Utc);
    }

    private async Task<object> StatusCountsAsync(Survey survey, SurveyResultsSelection selection, IReadOnlyList<SurveyResponseStatus> shown, bool includeTest, CancellationToken cancellationToken)
    {
        if (_shownCounts is null)
        {
            return null;
        }

        var counts = await _shownCounts.CountByStatusAsync(survey, selection.ResultsScope, shown, includeTest, cancellationToken);

        if (counts.HidesAll)
        {
            return new { hidden = "Anonymous survey: too few responses match these filters to count them by status." };
        }

        return new
        {
            counts = counts.Counts.OrderBy(entry => entry.Key).ToDictionary(entry => entry.Key.ToString(), entry => entry.Value),
            hiddenStatuses = counts.HiddenStatuses.Count > 0 ? counts.HiddenStatuses.Select(status => status.ToString()) : null,
            hidden = counts.HiddenStatuses.Count > 0 ? "Anonymous survey: the statuses too few responses share are left out." : null,
        };
    }

    private async Task<object> CrossTabAsync(SurveyResultsSelection selection, SurveyQuestion question, CancellationToken cancellationToken)
    {
        var crossTab = await _crossTabulator.TabulateAsync(selection.Definition, selection.AnswerFilter, question, selection.MinimumGroupSize, cancellationToken);

        // A cell joins two answers, which narrows a group further than either question does: in an anonymous survey, a
        // cell fewer responses share than the minimum group size shows nothing (none shows as zero), as a status does in
        // the responses list (SurveyGroupGate.ShowsStatus).
        var hiddenCells = 0;

        long? Cell(long count)
        {
            if (selection.IsAnonymous && count > 0 && selection.IsTooSmall(count))
            {
                hiddenCells++;

                return null;
            }

            return count;
        }

        var tables = crossTab.Segments.Count == 0
            ? new List<object>()
            : crossTab.Tables.Select(table => new
            {
                question = table.Question.Name,
                title = table.Question.Title,
                rows = table.Rows.Select(row => new { answer = row.Label, counts = row.Counts.Select(Cell).ToList() }).ToList(),
            }).ToList<object>();

        return new
        {
            question = question.Name,
            title = question.Title,
            columns = crossTab.Segments.Select(segment => new { answer = segment.Label, responses = segment.Responses }),
            hiddenColumns = crossTab.HiddenSegments,
            hidden = crossTab.HiddenSegments > 0
                ? $"{crossTab.HiddenSegments} answers of this question are left out because fewer than {selection.MinimumGroupSize} responses chose them."
                : null,
            tables,
            hiddenCells = hiddenCells > 0 ? hiddenCells : (int?)null,
            hiddenCellsNote = hiddenCells > 0 ? $"Anonymous survey: {hiddenCells} counts fewer than {selection.MinimumGroupSize} responses share are left out (null)." : null,
        };
    }

    private async Task<object> TrendAsync(SurveyResultsSelection selection, SurveyQuestion question, string requestedPeriod, CancellationToken cancellationToken)
    {
        var period = string.IsNullOrWhiteSpace(requestedPeriod) ? SurveyTrendPeriods.Week : requestedPeriod.Trim().ToLowerInvariant();
        var buckets = question is null
            ? await _trends.CompletedTrendAsync(selection, period, cancellationToken)
            : await _trends.NumberTrendAsync(selection, question.Id, period, cancellationToken);
        var shown = buckets.Where(bucket => !selection.IsTooSmall(bucket.Count)).ToList();
        var hidden = buckets.Count - shown.Count;
        var left = Math.Max(0, shown.Count - MaxTrendPeriods);

        return new
        {
            follows = question is null ? "completed responses" : question.Name,
            title = question?.Title,
            period,
            // The days are the user's own for an identified survey and the site's for an anonymous one, whose times show
            // by whole days only.
            days = selection.IsAnonymous ? "site time zone" : "user time zone",
            points = shown.Skip(left).Select(bucket => new
            {
                start = bucket.Start.ToString(period == SurveyTrendPeriods.Month ? "yyyy-MM" : "yyyy-MM-dd", CultureInfo.InvariantCulture),
                count = bucket.Count,
                average = question is null ? null : bucket.Average is { } average ? Math.Round(average, 2, MidpointRounding.AwayFromZero) : (decimal?)null,
            }),
            hiddenPoints = hidden,
            hidden = hidden > 0 ? $"{hidden} periods are left out because they have fewer than {selection.MinimumGroupSize} answers." : null,
            earlierPointsLeftOut = left > 0 ? left : (int?)null,
        };
    }

    private async Task<object> ParticipationAsync(SurveyResultsSelection selection, string audience, CancellationToken cancellationToken)
    {
        var members = await _participation.ReadAsync(audience, selection.ResultsScope, cancellationToken);

        if (members is null)
        {
            return null;
        }

        return new
        {
            audience,
            members = members.Count,
            membersRead = members.Members.Count < members.Count ? members.Members.Count : (int?)null,
            completed = members.CompletedMembers,
            rate = members.Members.Count == 0 ? (decimal?)null : Math.Round((decimal)members.CompletedMembers / members.Members.Count, 4, MidpointRounding.AwayFromZero),
        };
    }

    private static (IReadOnlyList<SurveyResponseStatus> Shown, string Error) Statuses(string status)
    {
        var value = status?.Trim();

        if (string.IsNullOrEmpty(value) || string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
        {
            return ([], null);
        }

        if (string.Equals(value, "completed", StringComparison.OrdinalIgnoreCase))
        {
            return ([SurveyResponseStatus.Completed], null);
        }

        if (string.Equals(value, "finished", StringComparison.OrdinalIgnoreCase))
        {
            return ([SurveyResponseStatus.Completed, SurveyResponseStatus.ScreenedOut], null);
        }

        return Enum.TryParse<SurveyResponseStatus>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? ([parsed], null)
            : ([], $"{Refused}: status must be all, completed, finished or one of {string.Join(", ", Enum.GetNames<SurveyResponseStatus>())}.");
    }

    private static List<SurveyQuestion> AllQuestions(SurveyDefinition definition)
        => definition?.Pages?
            .SelectMany(page => page?.Questions ?? [])
            .Where(question => question is not null)
            .ToList() ?? [];

    private static SurveyQuestion Find(List<SurveyQuestion> questions, string reference)
    {
        var value = reference.Trim();

        return questions.FirstOrDefault(question => string.Equals(question.Id, value, StringComparison.Ordinal))
            ?? questions.FirstOrDefault(question => string.Equals(question.Name, value, StringComparison.OrdinalIgnoreCase));
    }

    private static string Names(List<SurveyQuestion> questions)
        => questions.Count == 0 ? "none" : string.Join(", ", questions.Select(question => question.Name));

    private static bool Narrowed(SurveyResultsFilter filter)
        => !string.IsNullOrEmpty(filter.CollectorId) || !string.IsNullOrEmpty(filter.ContextKind) || filter.VersionNumbers.Count > 0 || filter.Version == SurveyResultsFilter.AllVersions;

    private async Task<SurveySettings> SettingsAsync()
        => _siteService is null ? null : await _siteService.GetSettingsAsync<SurveySettings>();
}
