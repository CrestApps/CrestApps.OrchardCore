using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// A new-ticket lookup the coverage step compares before and after: the agreement a new ticket of an account, desk and
/// type takes.
/// </summary>
/// <param name="Id">The lookup's name.</param>
/// <param name="AccountId">The account.</param>
/// <param name="DeskId">The desk.</param>
/// <param name="TicketType">The ticket type.</param>
public sealed record TicketCoverageProbe(string Id, string AccountId, string DeskId, string TicketType);

/// <summary>
/// Writes each agreement's ticket terms as coverage rules beside them (plan M09 K; decision D-19): one include rule
/// limited to tickets with the terms' desks and types. Agreements that already have rules and agreements without terms
/// are skipped, so a second run writes nothing. It saves what it wrote, checks in a scope of its own that every rule
/// written reads back from the database as the rules the terms make, compares the agreement new tickets take before (ticket terms, earliest start first) and after (the coverage
/// service, most specific first) and reports the changes, keeps the report and logs it. Existing tickets keep their
/// agreement, so no logged time moves. Its observers hear about a run that wrote agreements or found differences the
/// kept report didn't have, not again about the same differences on a run after.
/// </summary>
public sealed class TicketAgreementCoverageStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Tickets.AgreementCoverageFromTerms";

    /// <summary>
    /// The name of the step in its report.
    /// </summary>
    public const string ReportStepName = "AgreementCoverageFromTicketTerms";

    private readonly AgreementStore _agreements;
    private readonly IAgreementBalanceService _balances;
    private readonly IAgreementCoverageService _coverage;
    private readonly IAgreementShapeState _state;
    private readonly IEnumerable<IAgreementShapeReportObserver> _observers;
    private readonly ISession _session;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketAgreementCoverageStep"/> class.
    /// </summary>
    public TicketAgreementCoverageStep(
        AgreementStore agreements,
        IAgreementBalanceService balances,
        IAgreementCoverageService coverage,
        IAgreementShapeState state,
        IEnumerable<IAgreementShapeReportObserver> observers,
        ISession session,
        IServiceProvider services,
        IClock clock,
        ILogger<TicketAgreementCoverageStep> logger)
    {
        _agreements = agreements;
        _balances = balances;
        _coverage = coverage;
        _state = state;
        _observers = observers;
        _session = session;
        _services = services;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return (await RunAsync(DateOnly.FromDateTime(_clock.UtcNow), null, cancellationToken)).Verified;
    }

    /// <summary>
    /// Runs the step.
    /// </summary>
    /// <param name="workDate">The day the lookups are compared on.</param>
    /// <param name="probes">The lookups to compare; <see langword="null"/> compares, for every account with terms, each
    /// desk and type its terms name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The report.</returns>
    public async Task<AgreementCoverageReport> RunAsync(DateOnly workDate, IReadOnlyList<TicketCoverageProbe> probes, CancellationToken cancellationToken = default)
    {
        var previous = await _state.GetCoverageReportAsync();
        var report = new AgreementCoverageReport { Step = ReportStepName };
        var agreements = (await _agreements.GetAllAsync(cancellationToken)).OrderBy(agreement => agreement.ItemId, StringComparer.Ordinal).ToList();

        foreach (var agreement in agreements)
        {
            report.AgreementsRead++;

            var terms = agreement.TryGet<TicketAgreementTerms>(out var found) ? found : null;

            if (agreement.CoverageRules is { Count: > 0 })
            {
                report.SkippedAlreadyMigratedIds.Add(agreement.ItemId);
            }
            else if (terms is null)
            {
                report.SkippedNoTermsIds.Add(agreement.ItemId);
            }
            else
            {
                agreement.CoverageRules = [.. TicketCoverageFilters.RulesOf(terms)];
                await _agreements.UpdateShapeAsync(agreement, cancellationToken);
                report.WrittenIds.Add(agreement.ItemId);
            }
        }

        if (report.WrittenIds.Count > 0)
        {
            try
            {
                await _session.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException exception)
            {
                // Someone changed an agreement meanwhile, so nothing was written. The step runs again.
                _logger.LogWarning(exception, "The agreements' coverage rules couldn't be saved and are written again later.");
                await _session.CancelAsync();
                report.DifferentIds.AddRange(report.WrittenIds);

                return report;
            }

            // The verification: each rule written reads back as the rules its terms make. This session still has the
            // agreements it changed, so another one reads what is stored.
            await AgreementScopes.RunAsync(_services, async services =>
            {
                var store = services.GetRequiredService<AgreementStore>();

                foreach (var id in report.WrittenIds)
                {
                    if (await store.FindByIdAsync(id, cancellationToken) is not { } agreement
                        || !agreement.TryGet<TicketAgreementTerms>(out var terms)
                        || !Same(agreement.CoverageRules, TicketCoverageFilters.RulesOf(terms)))
                    {
                        report.DifferentIds.Add(id);
                    }
                }
            });
        }

        foreach (var probe in probes ?? DefaultProbes(agreements))
        {
            var before = await FindByTermsAsync(probe, workDate, cancellationToken);
            var decision = await _coverage.ResolveAsync(new CoverageRequest
            {
                AccountId = probe.AccountId,
                WorkDate = workDate,
                Subject = new RecordRef(TicketsConstants.RecordKind, "new"),
                SubjectValues =
                {
                    [TicketCoverageFilters.Desk] = probe.DeskId,
                    [TicketCoverageFilters.TicketType] = probe.TicketType,
                },
            }, cancellationToken);

            report.Probes.Add(new AgreementCoverageProbe
            {
                Probe = probe.Id,
                Before = before,
                After = decision.AgreementId,
                AfterReason = decision.Reason,
            });
        }

        report.CompletedUtc = _clock.UtcNow;
        await _state.SaveCoverageReportAsync(report);

        var summary = $"{report.AgreementsRead} agreements read, {report.WrittenIds.Count} written, {report.SkippedNoTermsIds.Count} without ticket terms, {report.SkippedAlreadyMigratedIds.Count} already migrated, {report.DifferentIds.Count} different; {report.Probes.Count} new-ticket lookups compared, {report.CoverageChanges} choose another agreement.";

        if (_logger.IsEnabled(report.Verified ? LogLevel.Information : LogLevel.Warning))
        {
            _logger.Log(report.Verified ? LogLevel.Information : LogLevel.Warning, "Agreement coverage written from ticket terms: {Summary}", summary);
        }

        var result = new AgreementShapeStepResult
        {
            Step = StepName,
            Verified = report.Verified,
            Read = report.AgreementsRead,
            Written = report.WrittenIds.Count,
            Different = report.DifferentIds.Count + report.CoverageChanges,
            Summary = summary,
        };

        // The administrators hear about differences once, when they are first found, and again only when a run writes
        // agreements.
        if (report.WrittenIds.Count > 0 || !Differences(report).IsSubsetOf(Differences(previous)))
        {
            foreach (var observer in _observers)
            {
                await observer.ReportedAsync(result, cancellationToken);
            }
        }

        return report;
    }

    // What a report found different: the agreements whose rules didn't read back, and the lookups that choose another
    // agreement, with the one they choose.
    private static HashSet<string> Differences(AgreementCoverageReport report)
        => report is null
            ? []
            : [.. report.DifferentIds.Select(id => "agreement:" + id), .. report.Probes.Where(probe => probe.Changed).Select(probe => $"probe:{probe.Probe}:{probe.Before}:{probe.After}")];

    // Today's rule: the earliest agreement in force on the day whose ticket terms cover the desk and type.
    private async Task<string> FindByTermsAsync(TicketCoverageProbe probe, DateOnly workDate, CancellationToken cancellationToken)
    {
        foreach (var agreement in await _balances.ListInForceAsync(probe.AccountId, workDate, cancellationToken))
        {
            if (agreement.TryGet<TicketAgreementTerms>(out var terms) && terms.Covers(probe.DeskId, probe.TicketType))
            {
                return agreement.ItemId;
            }
        }

        return null;
    }

    private static IEnumerable<TicketCoverageProbe> DefaultProbes(IEnumerable<Agreement> agreements)
        => agreements
            .Where(agreement => !string.IsNullOrEmpty(agreement.AccountId) && agreement.TryGet<TicketAgreementTerms>(out _))
            .SelectMany(agreement =>
            {
                agreement.TryGet<TicketAgreementTerms>(out var terms);
                var desks = terms.DeskIds is { Count: > 0 } ? terms.DeskIds : [null];
                var types = terms.TicketTypes is { Count: > 0 } ? terms.TicketTypes : [null];

                return desks.SelectMany(desk => types.Select(type => (agreement.AccountId, Desk: desk, Type: type)));
            })
            .Distinct()
            .Select(probe => new TicketCoverageProbe($"{probe.AccountId}|{probe.Desk}|{probe.Type}", probe.AccountId, probe.Desk, probe.Type));

    private static bool Same(List<CoverageRule> first, IReadOnlyList<CoverageRule> second)
        => (first?.Count ?? 0) == (second?.Count ?? 0)
            && first.Zip(second).All(pair => pair.First.Include == pair.Second.Include
                && (pair.First.SubjectFilters?.Count ?? 0) == (pair.Second.SubjectFilters?.Count ?? 0)
                && pair.First.SubjectFilters.Zip(pair.Second.SubjectFilters).All(filters => string.Equals(filters.First.Kind, filters.Second.Kind, StringComparison.Ordinal)
                    && filters.First.Values.SequenceEqual(filters.Second.Values, StringComparer.Ordinal)));
}
