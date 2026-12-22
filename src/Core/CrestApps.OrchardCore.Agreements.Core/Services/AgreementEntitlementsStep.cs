using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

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

    private const string PassKey = "PassUtc";
    private const string ReportKey = "Report";
    private const string NextPassKey = "NextPassUtc";

    private static readonly TimeSpan _longestRun = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _betweenPasses = TimeSpan.FromHours(1);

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

        var now = _clock.UtcNow;

        // A pass that found differences is made again after a while, not each minute.
        if (context.Data.TryGetValue(NextPassKey, out var next))
        {
            if (Time(next) > now)
            {
                return false;
            }

            context.Data.Remove(NextPassKey);
        }

        // The whole pass reads the balances at one time, however many runs it takes.
        if (!context.Data.TryGetValue(PassKey, out var pass))
        {
            context.Cursor = null;
            context.Data[PassKey] = pass = now.ToString("O", CultureInfo.InvariantCulture);
        }

        var report = context.Data.TryGetValue(ReportKey, out var kept) ? JsonSerializer.Deserialize<AgreementEntitlementsReport>(kept) : new AgreementEntitlementsReport();
        var started = Stopwatch.GetTimestamp();

        foreach (var page in (await ListIdsAsync(context.Cursor, cancellationToken)).Chunk(PageSize))
        {
            try
            {
                await RunPageAsync(report, page, Time(pass), null, _providers, cancellationToken);
            }
            catch (ConcurrencyException)
            {
                // Someone changed an agreement of the page meanwhile: the page is read again on the next run.
                await _session.CancelAsync();
                _logger.LogInformation("An agreement changed while its hours were written as an entitlement; its page runs again.");

                return false;
            }

            context.Cursor = page[^1];
            context.Data[ReportKey] = JsonSerializer.Serialize(report);

            // A run stops well before the 15 minutes the steps' lock lasts, and goes on from its cursor a minute later.
            if (Stopwatch.GetElapsedTime(started) > _longestRun)
            {
                return false;
            }
        }

        await CompleteAsync(report, cancellationToken);
        context.Cursor = null;
        context.Data.Remove(PassKey);
        context.Data.Remove(ReportKey);

        if (!report.Verified)
        {
            context.Data[NextPassKey] = now.Add(_betweenPasses).ToString("O", CultureInfo.InvariantCulture);
        }

        return report.Verified;
    }

    /// <summary>
    /// Runs the step over every agreement at once.
    /// </summary>
    /// <param name="nowUtc">The time it is, in UTC; it decides today and what an open block has used.</param>
    /// <param name="checks">The balances to compare; <see langword="null"/> compares each agreement on today and, for a
    /// monthly allowance, on the 15th of the previous month too.</param>
    /// <param name="providers">The usage providers to read; <see langword="null"/> reads the tenant's.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report.</returns>
    public async Task<AgreementEntitlementsReport> RunAsync(DateTime nowUtc, IReadOnlyList<(string AgreementId, DateOnly Date)> checks = null, IEnumerable<IAgreementUsageProvider> providers = null, CancellationToken cancellationToken = default)
    {
        var report = new AgreementEntitlementsReport();

        foreach (var page in (await ListIdsAsync(null, cancellationToken)).Chunk(PageSize))
        {
            await RunPageAsync(report, page, nowUtc, checks, providers ?? _providers, cancellationToken);
        }

        await CompleteAsync(report, cancellationToken);

        return report;
    }

    private static DateTime Time(string value)
        => DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private async Task<IReadOnlyList<string>> ListIdsAsync(string after, CancellationToken cancellationToken)
        => [.. (await _session.QueryIndex<AgreementIndex>(collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .Where(id => string.CompareOrdinal(id, after) > 0)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private async Task RunPageAsync(AgreementEntitlementsReport total, string[] page, DateTime nowUtc, IReadOnlyList<(string AgreementId, DateOnly Date)> checks, IEnumerable<IAgreementUsageProvider> providers, CancellationToken cancellationToken)
    {
        var agreements = (await _store.GetAsync(page, cancellationToken)).OrderBy(agreement => agreement.ItemId, StringComparer.Ordinal).ToList();
        var report = new AgreementEntitlementsReport();

        foreach (var agreement in agreements)
        {
            report.AgreementsRead++;

            if (agreement.Entitlements is { Count: > 0 })
            {
                report.SkippedAlreadyMigratedIds.Add(agreement.ItemId);
            }
            else if (AgreementEntitlementMapping.FromHours(agreement.Hours) is { } entitlement)
            {
                // The entitlement keeps the id its hours were read under, so nothing that names it changes.
                agreement.Entitlements = [entitlement];
                await _store.UpdateShapeAsync(agreement, cancellationToken);
                report.WrittenIds.Add(agreement.ItemId);
            }
            else
            {
                report.SkippedNoHoursIds.Add(agreement.ItemId);
            }

            // Only an agreement the step migrated, whose entitlements are still the copy of its hours, is compared, and
            // only from its start: before it, the agreement covers nothing, which the entitlements say and the earlier
            // hours never checked.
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

        // Counted only once the page is saved, so a page that runs again isn't counted twice.
        await _session.SaveChangesAsync(cancellationToken);
        Add(total, report);
    }

    private static void Add(AgreementEntitlementsReport total, AgreementEntitlementsReport page)
    {
        total.AgreementsRead += page.AgreementsRead;
        total.Written += page.WrittenIds.Count;
        total.SkippedNoHours += page.SkippedNoHoursIds.Count;
        total.SkippedAlreadyMigrated += page.SkippedAlreadyMigratedIds.Count;
        total.BalancesCompared += page.Balances.Count;
        total.Mismatches += page.Balances.Count(check => !check.Match);
        total.WrittenIds.AddRange(page.WrittenIds);
        total.SkippedNoHoursIds.AddRange(page.SkippedNoHoursIds);
        total.SkippedAlreadyMigratedIds.AddRange(page.SkippedAlreadyMigratedIds);
        total.Balances.AddRange(page.Balances);
        total.Differences.AddRange(page.Balances.Where(check => !check.Match).Take(AgreementEntitlementsReport.MaxDifferences - total.Differences.Count));
    }

    // Keeps and tells the report of a whole pass.
    private async Task CompleteAsync(AgreementEntitlementsReport report, CancellationToken cancellationToken)
    {
        var previous = await _state.GetEntitlementsReportAsync();

        report.CompletedUtc = _clock.UtcNow;
        await _state.SaveEntitlementsReportAsync(report);

        var summary = $"{report.AgreementsRead} agreements read, {report.Written} written, {report.SkippedNoHours} without hours, {report.SkippedAlreadyMigrated} already migrated; {report.BalancesCompared} balances compared, {report.Mismatches} different.";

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
                string.Join(", ", report.Differences.Select(check => $"{check.AgreementId} on {check.Date:yyyy-MM-dd}")));
        }

        // The step runs again until it is verified: the administrators hear about differences once, when they are first
        // found, and again only when a pass writes agreements.
        if (report.Written == 0 && (report.Verified || previous is { Verified: false }))
        {
            return;
        }

        var result = new AgreementShapeStepResult
        {
            Step = StepName,
            Verified = report.Verified,
            Read = report.AgreementsRead,
            Written = report.Written,
            Different = report.Mismatches,
            Summary = summary,
        };

        foreach (var observer in _observers)
        {
            await observer.ReportedAsync(result, cancellationToken);
        }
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
