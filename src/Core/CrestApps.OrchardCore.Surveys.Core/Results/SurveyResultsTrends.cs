using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// The trends of a survey's results by local day, week or month (<see cref="SurveyTrendPeriods"/>): the answers to a
/// number question, as the Satisfaction Trend report shows them, or the completed responses. The days are the viewer's
/// (<see cref="ILocalClock"/>) for an identified survey and the site's for an anonymous one.
/// </summary>
public sealed class SurveyResultsTrends
{
    private readonly SurveyResultsQueries _queries;
    private readonly ISurveyWeekStartProvider _weekStart;
    private readonly ILocalClock _localClock;
    private readonly ISurveyControlRegistry _registry;
    private readonly SurveyAnonymousDays _days;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResultsTrends"/> class.
    /// </summary>
    /// <param name="queries">The results queries.</param>
    /// <param name="weekStart">The site's first day of the week.</param>
    /// <param name="localClock">The local clock.</param>
    /// <param name="registry">The question type registry.</param>
    /// <param name="serviceProvider">The services, for the site's time zone.</param>
    public SurveyResultsTrends(SurveyResultsQueries queries, ISurveyWeekStartProvider weekStart, ILocalClock localClock, ISurveyControlRegistry registry, IServiceProvider serviceProvider)
    {
        _queries = queries;
        _weekStart = weekStart;
        _localClock = localClock;
        _registry = registry;
        _days = new SurveyAnonymousDays(serviceProvider);
    }

    /// <summary>
    /// Gets whether a trend can follow a question's answers: it collects an answer that is a whole or a decimal number,
    /// such as a rating, a Net Promoter Score or a number, as the Satisfaction Trend report offers.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public bool CanFollow(SurveyQuestion question)
        => question is not null
            && _registry.GetControl(question.ControlType)?.Has(SurveyControlCapabilities.Answerable) == true
            && _registry.GetHandler(question.ControlType)?.GetFormulaType(question, null) is DataFieldType.Integer or DataFieldType.Decimal;

    /// <summary>
    /// Groups the answers to a number question of the selected completed responses by period.
    /// </summary>
    /// <param name="selection">The selection.</param>
    /// <param name="questionId">The question.</param>
    /// <param name="period">The period.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The periods that have answers, oldest first.</returns>
    public async Task<IReadOnlyList<SurveyTrendBucket>> NumberTrendAsync(SurveyResultsSelection selection, string questionId, string period, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var values = await _queries.ListNumberValuesAsync(selection.AnswerFilter, questionId, cancellationToken);

        return await SurveyTrendPeriods.BucketAsync(values, period, await _weekStart.GetFirstDayOfWeekAsync(), LocalDay(selection.IsAnonymous));
    }

    /// <summary>
    /// Groups the selected completed, real responses by the period they were completed in.
    /// </summary>
    /// <param name="selection">The selection.</param>
    /// <param name="period">The period.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The periods that have responses, oldest first; each value is 1.</returns>
    public async Task<IReadOnlyList<SurveyTrendBucket>> CompletedTrendAsync(SurveyResultsSelection selection, string period, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);

        var scope = selection.ResultsScope;
        var rows = await _queries.ListRowsAsync(new SurveyResultsScope
        {
            SurveyId = scope.SurveyId,
            VersionNumbers = scope.VersionNumbers,
            FromUtc = scope.FromUtc,
            ToUtc = scope.ToUtc,
            CollectorId = scope.CollectorId,
            ContextKind = scope.ContextKind,
            IncludeTest = false,
            CompletedOnly = true,
        }, cancellationToken);

        var values = rows
            .Where(row => row.CompletedUtc is not null && row.Status == nameof(SurveyResponseStatus.Completed))
            .Select(row => (row.CompletedUtc.Value, 1m));

        return await SurveyTrendPeriods.BucketAsync(values, period, await _weekStart.GetFirstDayOfWeekAsync(), LocalDay(selection.IsAnonymous));
    }

    private Func<DateTime, Task<DateTime>> LocalDay(bool anonymous)
        => anonymous
            ? async utc => SurveyAnonymity.Day(utc, await _days.TimeZoneAsync()).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified)
            : async utc => (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).DateTime.Date;
}
