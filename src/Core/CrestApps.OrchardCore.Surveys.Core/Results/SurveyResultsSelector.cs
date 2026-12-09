using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// Works out what a survey's results read from their filters (<see cref="SurveyResultsSelection.Create"/>), reading the
/// survey's versions, the site's floor of the minimum group size and the site's time zone.
/// </summary>
public sealed class SurveyResultsSelector
{
    private readonly SurveyVersionStore _versions;
    private readonly IServiceProvider _serviceProvider;
    private readonly SurveyAnonymousDays _days;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResultsSelector"/> class.
    /// </summary>
    /// <param name="versions">The version store.</param>
    /// <param name="serviceProvider">The services, for the site settings when the site service is there.</param>
    /// <param name="days">The days of anonymous responses, or <see langword="null"/> to read them from the services.</param>
    public SurveyResultsSelector(SurveyVersionStore versions, IServiceProvider serviceProvider, SurveyAnonymousDays days = null)
    {
        _versions = versions;
        _serviceProvider = serviceProvider;
        _days = days ?? new SurveyAnonymousDays(serviceProvider);
    }

    /// <summary>
    /// Works out what a survey's results read.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="filter">The filters, or <see langword="null"/> for the published version.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The selection.</returns>
    public async Task<SurveyResultsSelection> SelectAsync(Survey survey, SurveyResultsFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var versions = await _versions.ListBySurveyAsync(survey.ItemId, cancellationToken);
        var settings = _serviceProvider?.GetService<ISiteService>() is { } siteService ? await siteService.GetSettingsAsync<SurveySettings>() : null;

        return SurveyResultsSelection.Create(survey, versions, filter, settings, await _days.TimeZoneAsync());
    }

    /// <summary>
    /// Gets the site's time zone, which the days of anonymous responses are read in.
    /// </summary>
    /// <returns>The time zone.</returns>
    public Task<TimeZoneInfo> SiteTimeZoneAsync()
        => _days.TimeZoneAsync();
}
