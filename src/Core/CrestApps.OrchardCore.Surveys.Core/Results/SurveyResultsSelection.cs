using System.Globalization;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// What a survey's results read, worked out from their filters (<see cref="SurveyResultsFilter"/>): the versions and the
/// definition whose questions are listed, the filter of the answer aggregates, the scope of the response queries and
/// the small-group rule of an anonymous survey. The results report and the AI results tool share it.
/// </summary>
public sealed class SurveyResultsSelection
{
    /// <summary>
    /// Gets the survey.
    /// </summary>
    public Survey Survey { get; init; }

    /// <summary>
    /// Gets the versions read, newest first.
    /// </summary>
    public IReadOnlyList<SurveyVersion> Versions { get; init; } = [];

    /// <summary>
    /// Gets whether every version is read.
    /// </summary>
    public bool AllVersions { get; init; }

    /// <summary>
    /// Gets the numbers of every version of the survey, newest first.
    /// </summary>
    public IReadOnlyList<int> VersionNumbers { get; init; } = [];

    /// <summary>
    /// Gets the definition whose questions the results list: the newest version read.
    /// </summary>
    public SurveyDefinition Definition { get; init; }

    /// <summary>
    /// Gets the filter of the answer aggregates: completed responses in the date range.
    /// </summary>
    public SurveyAnswerFilter AnswerFilter { get; init; } = new();

    /// <summary>
    /// Gets the scope of the response queries: responses in the date range (finished ones by when they finished,
    /// unfinished ones by when they started).
    /// </summary>
    public SurveyResultsScope ResultsScope { get; init; } = new();

    /// <summary>
    /// Gets whether the survey is anonymous.
    /// </summary>
    public bool IsAnonymous { get; init; }

    /// <summary>
    /// Gets the fewest responses a group may show: the survey's minimum, never below the site's floor, or 0 for an
    /// identified survey.
    /// </summary>
    public int MinimumGroupSize { get; init; }

    /// <summary>
    /// Gets whether a group of a size is too small to show.
    /// </summary>
    /// <param name="size">The size.</param>
    /// <returns><see langword="true"/> when the group must be hidden.</returns>
    public bool IsTooSmall(long size)
        => MinimumGroupSize > 0 && size < MinimumGroupSize;

    /// <summary>
    /// Works out a selection. The versions of a survey are read newest first; a scope that matches none reads the newest
    /// one. The date range of an anonymous survey selects whole days in the site's time zone: the times of its responses
    /// show by the day only, so stepping the filter's time of day can't tell, minute by minute, when a response came in.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="versions">Every version of the survey, newest first.</param>
    /// <param name="filter">The filters, or <see langword="null"/> for the published version and no other filter.</param>
    /// <param name="settings">The site settings of Surveys, for the floor of the minimum group size, or <see langword="null"/>.</param>
    /// <param name="siteTimeZone">The site's time zone, which the days of anonymous responses are read in.</param>
    /// <returns>The selection.</returns>
    public static SurveyResultsSelection Create(Survey survey, IReadOnlyList<SurveyVersion> versions, SurveyResultsFilter filter, SurveySettings settings, TimeZoneInfo siteTimeZone)
    {
        ArgumentNullException.ThrowIfNull(survey);

        versions ??= [];
        filter ??= new SurveyResultsFilter();

        var all = filter.VersionNumbers is not { Count: > 0 } && filter.Version == SurveyResultsFilter.AllVersions;
        IReadOnlyList<SurveyVersion> selected = filter.VersionNumbers is { Count: > 0 } numbersAsked
            ? versions.Where(version => numbersAsked.Contains(version.Number)).ToList()
            : filter.Version switch
            {
                SurveyResultsFilter.AllVersions => versions,
                _ when int.TryParse(filter.Version, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => versions.Where(version => version.Number == number).ToList(),
                _ => versions.Where(version => version.Number == survey.PublishedVersionNumber).ToList(),
            };

        if (selected.Count == 0)
        {
            selected = versions.Take(1).ToList();
        }

        var numbers = all ? new List<int>() : selected.Select(version => version.Number).ToList();
        var from = filter.FromUtc;
        var to = filter.ToUtc;
        var anonymous = SurveyAnonymity.IsAnonymous(survey);

        if (anonymous)
        {
            (from, to) = SurveyAnonymity.WholeDays(from, to, siteTimeZone);
        }

        return new SurveyResultsSelection
        {
            Survey = survey,
            Versions = selected,
            AllVersions = all,
            VersionNumbers = versions.Select(version => version.Number).Distinct().ToList(),
            Definition = selected.Count > 0 ? selected[0].Definition : null,
            IsAnonymous = anonymous,
            MinimumGroupSize = SurveyAnonymity.MinimumGroupSize(survey, settings),
            AnswerFilter = new SurveyAnswerFilter
            {
                SurveyId = survey.ItemId,
                VersionNumbers = numbers,
                CompletedFromUtc = from,
                CompletedToUtc = to,
                CollectorId = filter.CollectorId,
                ContextKind = filter.ContextKind,
            },
            ResultsScope = new SurveyResultsScope
            {
                SurveyId = survey.ItemId,
                VersionNumbers = [.. numbers],
                FromUtc = from,
                ToUtc = to,
                CollectorId = filter.CollectorId,
                ContextKind = filter.ContextKind,
                IncludeTest = filter.IncludeTest,
            },
        };
    }
}
