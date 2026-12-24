using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Psa.Analytics.Indexes;
using CrestApps.OrchardCore.Psa.Analytics.Kpis;
using CrestApps.OrchardCore.Psa.Analytics.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Psa.Analytics.Services;

/// <summary>
/// Is told when a snapshot was kept.
/// </summary>
internal interface IPsaKpiSnapshotObserver
{
    Task SnapshotTakenAsync(PsaKpiSnapshot snapshot);
}

/// <summary>
/// Keeps the KPIs of a day, the month to date up to that day, for the whole site: one snapshot per day.
/// </summary>
internal sealed class PsaKpiSnapshotService
{
    private readonly ISession _session;
    private readonly PsaKpiService _kpis;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;

    public PsaKpiSnapshotService(ISession session, PsaKpiService kpis, IClock clock, IServiceProvider serviceProvider)
    {
        _session = session;
        _kpis = kpis;
        _clock = clock;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Computes the values a snapshot keeps.
    /// </summary>
    public static Dictionary<string, decimal?> Values(PsaKpiCalculator calculator, KpiPeriod period, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(calculator);

        var sla = calculator.SlaAttainment(period);
        var times = calculator.ResponseAndResolutionTimes(period);
        var recurring = calculator.RecurringRevenue(period);
        var dso = calculator.Dso(period, asOf);
        decimal? Minutes(long? seconds) => seconds is { } value ? PsaKpiCalculator.Round(value / 60m) : null;

        return new Dictionary<string, decimal?>(StringComparer.Ordinal)
        {
            [PsaKpiNames.UtilizationPercent] = calculator.Utilization(period).Total.Percent,
            [PsaKpiNames.SlaAttainmentPercent] = PsaKpiCalculator.Percent(sla.Sum(row => row.Met), sla.Sum(row => row.Completed)),
            [PsaKpiNames.FirstResponseMedianMinutes] = Minutes(times.FirstResponse.MedianSeconds),
            [PsaKpiNames.ResolutionMedianMinutes] = Minutes(times.Resolution.MedianSeconds),
            [PsaKpiNames.FirstContactResolutionPercent] = calculator.FirstContactResolution(period).Percent,
            [PsaKpiNames.CsatAverage] = calculator.Csat(period).AverageRating,
            [PsaKpiNames.ReopenPercent] = calculator.ReopenRate(period).Percent,
            [PsaKpiNames.OpenTickets] = calculator.BacklogAging(asOf).OpenTickets,
            [PsaKpiNames.TimeApprovalCompliancePercent] = calculator.TimeApprovalCompliance(period).Percent,
            [PsaKpiNames.ChangeSuccessPercent] = calculator.ChangeSuccessRate(period).Percent,
            [PsaKpiNames.RealizationPercent] = calculator.BillableRealization(period, asOf).Percent,
            [PsaKpiNames.Mrr] = recurring.MrrAtEnd,
            [PsaKpiNames.Arr] = recurring.Arr,
            [PsaKpiNames.ChurnPercent] = recurring.ChurnPercent,
            [PsaKpiNames.UnbilledWip] = calculator.UnbilledWip(asOf).Total,
            [PsaKpiNames.Receivables] = dso.Receivables,
            [PsaKpiNames.Dso] = dso.Dso,
        };
    }

    /// <summary>
    /// Keeps the snapshot of a day, computed as the site's super user, replacing the day's snapshot if there is one.
    /// </summary>
    /// <returns>The snapshot, or <see langword="null"/> when the site has no super user to compute it as.</returns>
    public async Task<PsaKpiSnapshot> TakeAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        if (await GetSuperUserAsync(_serviceProvider) is not { } user)
        {
            return null;
        }

        var timeZone = await _kpis.GetTimeZoneAsync();
        var period = new KpiPeriod(new DateOnly(date.Year, date.Month, 1), date);
        var calculator = await _kpis.ComputeAsync(user, period, options: null, cancellationToken);
        var dayStartUtc = DayStartUtc(date, timeZone);

        var snapshot = await _session.Query<PsaKpiSnapshot, PsaKpiSnapshotIndex>(index => index.DayStartUtc == dayStartUtc, collection: PsaAnalyticsConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken)
            ?? new PsaKpiSnapshot { ItemId = IdGenerator.GenerateId() };

        snapshot.Date = date;
        snapshot.DayStartUtc = dayStartUtc;
        snapshot.PeriodStart = period.Start;
        snapshot.CreatedUtc = _clock.UtcNow;
        snapshot.Values = Values(calculator, period, date);

        await _session.SaveAsync(snapshot, collection: PsaAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        foreach (var observer in _serviceProvider.GetServices<IPsaKpiSnapshotObserver>())
        {
            await observer.SnapshotTakenAsync(snapshot);
        }

        return snapshot;
    }

    /// <summary>
    /// Whether the snapshot of a day is kept.
    /// </summary>
    public async Task<bool> ExistsAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var timeZone = await _kpis.GetTimeZoneAsync();
        var dayStartUtc = DayStartUtc(date, timeZone);

        return await _session.QueryIndex<PsaKpiSnapshotIndex>(index => index.DayStartUtc == dayStartUtc, collection: PsaAnalyticsConstants.CollectionName)
            .CountAsync(cancellationToken) > 0;
    }

    /// <summary>
    /// Lists the snapshots of a period, oldest first.
    /// </summary>
    public async Task<IReadOnlyList<PsaKpiSnapshot>> ListAsync(KpiPeriod period, CancellationToken cancellationToken = default)
    {
        var timeZone = await _kpis.GetTimeZoneAsync();
        var from = DayStartUtc(period.Start, timeZone);
        var to = DayStartUtc(period.End, timeZone);

        var snapshots = await _session.Query<PsaKpiSnapshot, PsaKpiSnapshotIndex>(index => index.DayStartUtc >= from && index.DayStartUtc <= to, collection: PsaAnalyticsConstants.CollectionName)
            .OrderBy(index => index.DayStartUtc)
            .Take(PsaAnalyticsConstants.MaxSnapshots)
            .ListAsync(cancellationToken);

        return [.. snapshots];
    }

    // The UTC instant a local day starts; a day that starts in a daylight-saving gap starts when the gap ends.
    private static DateTime DayStartUtc(DateOnly date, TimeZoneInfo timeZone)
        => CalendarTime.ToUtc(date.ToDateTime(TimeOnly.MinValue), timeZone);

    /// <summary>
    /// Gets the site's super user, whom the nightly work is computed as, or <see langword="null"/> when there is none.
    /// </summary>
    internal static async Task<ClaimsPrincipal> GetSuperUserAsync(IServiceProvider serviceProvider)
    {
        var site = await serviceProvider.GetRequiredService<ISiteService>().GetSiteSettingsAsync();

        if (string.IsNullOrEmpty(site.SuperUser) ||
            serviceProvider.GetService<UserManager<IUser>>() is not { } users ||
            serviceProvider.GetService<IUserClaimsPrincipalFactory<IUser>>() is not { } principals ||
            await users.FindByIdAsync(site.SuperUser) is not { } user)
        {
            return null;
        }

        return await principals.CreateAsync(user);
    }
}
