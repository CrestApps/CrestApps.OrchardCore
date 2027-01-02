using System.Security.Claims;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;

/// <summary>
/// Computes the professional services KPIs of a period for a person, over the records they may see, in the site's time zone and, with
/// Exchange Rates on, in its reporting currency.
/// </summary>
public sealed class ProfessionalServicesKpiService
{
    private readonly ProfessionalServicesKpiDataLoader _loader;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;

    public ProfessionalServicesKpiService(ProfessionalServicesKpiDataLoader loader, ILocalClock localClock, IClock clock, IServiceProvider serviceProvider)
    {
        _loader = loader;
        _localClock = localClock;
        _clock = clock;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Gets the site's time zone.
    /// </summary>
    public async Task<TimeZoneInfo> GetTimeZoneAsync()
    {
        var zone = await _localClock.GetLocalTimeZoneAsync();

        return TimeZoneInfo.TryFindSystemTimeZoneById(zone?.TimeZoneId ?? "UTC", out var info) ? info : TimeZoneInfo.Utc;
    }

    /// <summary>
    /// Gets today in the site's time zone.
    /// </summary>
    public async Task<DateOnly> GetTodayAsync()
        => DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(_clock.UtcNow)).DateTime);

    /// <summary>
    /// The local days a UTC range covers; the month so far when the range is open.
    /// </summary>
    public async Task<(KpiPeriod Period, DateOnly AsOf)> ResolveAsync(DateTime? fromUtc, DateTime? toUtc)
    {
        var timeZone = await GetTimeZoneAsync();
        var today = await GetTodayAsync();
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone));

        var end = toUtc is { } to ? Local(to.AddTicks(-1)) : today;
        var start = fromUtc is { } from ? Local(from) : new DateOnly(end.Year, end.Month, 1);

        if (end > today)
        {
            end = today;
        }

        if (start > end)
        {
            start = end;
        }

        return (new KpiPeriod(start, end), end);
    }

    /// <summary>
    /// Loads the records of a period as a person and returns the calculator over them.
    /// </summary>
    /// <param name="user">The person the KPIs are for.</param>
    /// <param name="period">The period.</param>
    /// <param name="options">What to load beside the records every KPI needs; <see langword="null"/> for nothing more.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<ProfessionalServicesKpiCalculator> ComputeAsync(ClaimsPrincipal user, KpiPeriod period, KpiLoadOptions options, CancellationToken cancellationToken = default)
    {
        var timeZone = await GetTimeZoneAsync();
        var currency = _serviceProvider.GetService<IExchangeRateService>() is { } rates ? await rates.GetBaseCurrencyAsync(cancellationToken) : null;
        var data = await _loader.LoadAsync(user, period, timeZone, currency, options, cancellationToken);

        return new ProfessionalServicesKpiCalculator(data, timeZone);
    }
}
