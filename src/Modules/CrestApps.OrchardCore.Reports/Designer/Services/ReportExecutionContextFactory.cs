using System.Globalization;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reports.Designer.Services;

/// <summary>
/// Creates the context of a designed query run: the principal whose access reads the data, the current time, the
/// tenant time zone conversions, and the configured size limits.
/// </summary>
public sealed class ReportExecutionContextFactory
{
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly ReportQueryLimits _limits;
    private readonly IServiceProvider _serviceProvider;
    private DayOfWeek? _firstDayOfWeek;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportExecutionContextFactory"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The tenant local clock.</param>
    /// <param name="limits">The configured size limits.</param>
    /// <param name="serviceProvider">The services, to find the site's default culture when localization is enabled.</param>
    public ReportExecutionContextFactory(
        IClock clock,
        ILocalClock localClock,
        IOptions<ReportQueryLimits> limits,
        IServiceProvider serviceProvider = null)
    {
        _clock = clock;
        _localClock = localClock;
        _limits = limits.Value;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Creates a run context.
    /// </summary>
    /// <param name="dataUser">The principal whose access reads the data.</param>
    /// <param name="dataSourceContext">An existing data source context to share, such as the one of an outer run.</param>
    /// <returns>The run context.</returns>
    public async Task<ReportQueryExecutionContext> CreateAsync(ClaimsPrincipal dataUser, DataSourceContext dataSourceContext = null)
    {
        var timeZone = await _localClock.GetLocalTimeZoneAsync();
        TimeZoneInfo zone = null;

        if (!string.IsNullOrEmpty(timeZone?.TimeZoneId))
        {
            TimeZoneInfo.TryFindSystemTimeZoneById(timeZone.TimeZoneId, out zone);
        }

        zone ??= TimeZoneInfo.Utc;

        return new ReportQueryExecutionContext
        {
            DataSourceContext = dataSourceContext ?? new DataSourceContext
            {
                User = dataUser,
            },
            UtcNow = _clock.UtcNow,
            ToLocal = value => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), zone), DateTimeKind.Unspecified),
            ToUtc = value => ToUtc(value, zone),
            FirstDayOfWeek = await GetFirstDayOfWeekAsync(),
            Limits = _limits.Clone(),
        };
    }

    // The day weeks start on in the site's default culture, so a report covers the same week on its page, in a workflow
    // email and in a background refresh, whatever culture the request or task runs in.
    private async Task<DayOfWeek> GetFirstDayOfWeekAsync()
    {
        if (_firstDayOfWeek.HasValue)
        {
            return _firstDayOfWeek.Value;
        }

        var localization = _serviceProvider?.GetService<ILocalizationService>();
        var name = localization is null ? null : await localization.GetDefaultCultureAsync();

        try
        {
            _firstDayOfWeek = string.IsNullOrEmpty(name)
                ? CultureInfo.InvariantCulture.DateTimeFormat.FirstDayOfWeek
                : CultureInfo.GetCultureInfo(name).DateTimeFormat.FirstDayOfWeek;
        }
        catch (CultureNotFoundException)
        {
            _firstDayOfWeek = DayOfWeek.Sunday;
        }

        return _firstDayOfWeek.Value;
    }

    private static DateTime ToUtc(DateTime value, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

        if (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        // A skipped time was moved an hour on above, so the conversion cannot throw.
#pragma warning disable RS0030
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(local, zone), DateTimeKind.Utc);
#pragma warning restore RS0030
    }
}
