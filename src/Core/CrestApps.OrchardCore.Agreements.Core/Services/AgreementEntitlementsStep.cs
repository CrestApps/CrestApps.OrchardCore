using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Writes each agreement's earlier hours as one Hours entitlement beside them (plan M09 K; decision D-19), a page of
/// agreements at a time, then compares the balance of every agreement it migrated (now or on an earlier run) on the
/// checked days from its start, read from the hours (before) and from the entitlements (after), and keeps the report
/// (<see cref="IAgreementShapeState"/>) and logs it. An agreement made with entitlements, or whose entitlements were
/// changed since the step wrote them, is not the step's to compare: it reads its entitlements. The step is done only
/// when every balance is the same; until then a migrated agreement keeps reading its hours. An agreement that already
/// has entitlements is never written again, so running the step twice changes nothing. Its observers hear about a run
/// that wrote agreements or first found differences, not again about the same differences on each run after.
/// </summary>
public sealed class AgreementEntitlementsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Agreements.EntitlementsFromHours";

    private const int PageSize = 100;

    private readonly ISession _session;
    private readonly AgreementStore _store;
    private readonly IEnumerable<IAgreementUsageProvider> _providers;
    private readonly IAgreementShapeState _state;
    private readonly IEnumerable<IAgreementShapeReportObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementEntitlementsStep"/> class.
    /// </summary>
    public AgreementEntitlementsStep(
        ISession session,
        AgreementStore store,
        IEnumerable<IAgreementUsageProvider> providers,
        IAgreementShapeState state,
        IEnumerable<IAgreementShapeReportObserver> observers,
        IClock clock,
        ILogger<AgreementEntitlementsStep> logger)
    {
        _session = session;
        _store = store;
        _providers = providers;
        _state = state;
        _observers = observers;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return (await RunAsync(_clock.UtcNow, cancellationToken: cancellationToken)).Verified;
    }

    /// <summary>
    /// Runs the step.
    /// </summary>
    /// <param name="nowUtc">The time it is, in UTC; it decides today and what an open block has used.</param>
    /// <param name="checks">The balances to compare; <see langword="null"/> compares each agreement on today and, for a
    /// monthly allowance, on the 15th of the previous month too.</param>
    /// <param name="providers">The usage providers to read; <see langword="null"/> reads the tenant's.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report.</returns>
    public async Task<AgreementEntitlementsReport> RunAsync(DateTime nowUtc, IReadOnlyList<(string AgreementId, DateOnly Date)> checks = null, IEnumerable<IAgreementUsageProvider> providers = null, CancellationToken cancellationToken = default)
    {
        providers ??= _providers;

        var previous = await _state.GetEntitlementsReportAsync();
        var report = new AgreementEntitlementsReport();
        var ids = (await _session.QueryIndex<AgreementIndex>(collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        foreach (var page in ids.Chunk(PageSize))
        {
            var agreements = (await _session.Query<Agreement, AgreementIndex>(index => index.ItemId.IsIn(page), collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
                .OrderBy(agreement => agreement.ItemId, StringComparer.Ordinal)
                .ToList();

            foreach (var agreement in agreements)
            {
                report.AgreementsRead++;

                if (agreement.Entitlements is { Count: > 0 })
                {
                    report.SkippedAlreadyMigratedIds.Add(agreement.ItemId);
                }
                else if (AgreementEntitlementMapping.FromHours(agreement.Hours, Guid.NewGuid().ToString("n")[..12]) is { } entitlement)
                {
                    agreement.Entitlements = [entitlement];
                    await _store.UpdateAsync(agreement, cancellationToken);
                    report.WrittenIds.Add(agreement.ItemId);
                }
                else
                {
                    report.SkippedNoHoursIds.Add(agreement.ItemId);
                }

                // Only an agreement the step migrated, whose entitlements are still the copy of its hours, is compared,
                // and only from its start: before it, the agreement covers nothing, which the entitlements say and the
                // earlier hours never checked.
                if (!AgreementEntitlementMapping.IsHoursCopy(agreement))
                {
                    continue;
                }

                var dates = checks is null
                    ? DefaultChecks(agreement, nowUtc)
                    : checks.Where(check => string.Equals(check.AgreementId, agreement.ItemId, StringComparison.Ordinal)).Select(check => check.Date);

                foreach (var date in dates.Where(date => date >= agreement.StartDate))
                {
                    var before = AgreementBalanceSnapshot.Of(await AgreementBalanceService.ComputeHoursAsync(agreement, date, nowUtc, providers, _logger, cancellationToken));
                    var after = AgreementBalanceSnapshot.Of(AgreementBalanceService.ToHoursBalance(await AgreementBalanceService.ComputeEntitlementsAsync(agreement, date, nowUtc, providers, _logger, cancellationToken)));

                    report.Balances.Add(new AgreementBalanceCheck
                    {
                        AgreementId = agreement.ItemId,
                        Date = date,
                        Before = before,
                        After = after,
                        Match = AgreementBalanceSnapshot.Same(before, after),
                    });
                }
            }

            await _session.SaveChangesAsync(cancellationToken);
        }

        report.CompletedUtc = _clock.UtcNow;
        await _state.SaveEntitlementsReportAsync(report);

        var summary = $"{report.AgreementsRead} agreements read, {report.WrittenIds.Count} written, {report.SkippedNoHoursIds.Count} without hours, {report.SkippedAlreadyMigratedIds.Count} already migrated; {report.Balances.Count} balances compared, {report.Mismatches} different.";

        if (report.Verified)
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Agreement entitlements written from hours: {Summary}", summary);
            }
        }
        else if (_logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning(
                "Agreement entitlements written from hours are not verified; agreements keep reading their hours. {Summary} Different: {Different}.",
                summary,
                string.Join(", ", report.Balances.Where(check => !check.Match).Select(check => $"{check.AgreementId} on {check.Date:yyyy-MM-dd}")));
        }

        var result = new AgreementShapeStepResult
        {
            Step = StepName,
            Verified = report.Verified,
            Read = report.AgreementsRead,
            Written = report.WrittenIds.Count,
            Different = report.Mismatches,
            Summary = summary,
        };

        // The step runs again every minute until it is verified: the administrators hear about differences once,
        // when they are first found, and again only when a run writes agreements.
        var news = report.WrittenIds.Count > 0 || (!report.Verified && (previous is null || previous.Verified));

        if (news)
        {
            foreach (var observer in _observers)
            {
                await observer.ReportedAsync(result, cancellationToken);
            }
        }

        return report;
    }

    // Today in the agreement's time zone, and for a monthly allowance the 15th of the previous month too, so both the
    // current and a closed period are compared.
    private static IEnumerable<DateOnly> DefaultChecks(Agreement agreement, DateTime nowUtc)
    {
        var today = AgreementPeriods.DayOf(agreement, nowUtc);

        yield return today;

        if (agreement.Hours?.Kind == AgreementHoursKind.MonthlyAllowance)
        {
            var previous = today.AddMonths(-1);

            yield return new DateOnly(previous.Year, previous.Month, 15);
        }
    }
}
