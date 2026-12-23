using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Finds the agreement that covers work (<see cref="AgreementCoverageEngine"/>): reads the account's active agreements,
/// their coverage rules (or, until the migration of other modules' terms is verified, the rules those terms make), the
/// subject's values from the registered subject filters, and the time windows from Business Hours.
/// </summary>
public sealed class AgreementCoverageService : IAgreementCoverageService
{
    private readonly ISession _session;
    private readonly IEnumerable<ICoverageSubjectFilter> _filters;
    private readonly IEnumerable<IAgreementCoverageFallback> _fallbacks;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementCoverageService"/> class.
    /// </summary>
    public AgreementCoverageService(ISession session, IEnumerable<ICoverageSubjectFilter> filters, IEnumerable<IAgreementCoverageFallback> fallbacks, IServiceProvider services)
    {
        _session = session;
        _filters = filters;
        _fallbacks = fallbacks;
        _services = services;
    }

    /// <inheritdoc/>
    public async Task<CoverageDecision> ResolveAsync(CoverageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrEmpty(request.AccountId) || request.WorkDate is null)
        {
            return AgreementCoverageEngine.Decide(request, [], null, null, null);
        }

        var accountId = request.AccountId;
        var active = nameof(AgreementStatus.Active);
        var agreements = await _session.Query<Agreement, AgreementIndex>(index => index.AccountId == accountId && index.Status == active, collection: AgreementsConstants.CollectionName)
            .ListAsync(cancellationToken);
        var candidates = new List<CoverageCandidate>();

        foreach (var agreement in agreements)
        {
            candidates.Add(new CoverageCandidate(agreement, await GetRulesAsync(agreement, cancellationToken)));
        }

        // The subject's values the rules need and the caller didn't give.
        var kinds = candidates
            .SelectMany(candidate => candidate.Rules)
            .SelectMany(rule => rule.SubjectFilters ?? [])
            .Where(filter => filter.Values is { Count: > 0 } && !string.IsNullOrEmpty(filter.Kind))
            .Select(filter => filter.Kind)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(kind => !request.SubjectValues.ContainsKey(kind))
            .ToList();

        if (kinds.Count > 0 && !request.Subject.IsEmpty)
        {
            foreach (var filter in _filters.Where(filter => kinds.Contains(filter.Kind, StringComparer.OrdinalIgnoreCase)))
            {
                if (await filter.GetValueAsync(request.Subject, cancellationToken) is { } value)
                {
                    request.SubjectValues[filter.Kind] = value;
                }
            }
        }

        // Whether the work starts inside each schedule a rule names.
        var windows = new Dictionary<string, bool?>(StringComparer.Ordinal);

        if (request.WorkStartUtc is { } start && _services.GetService<IAgreementTimeWindow>() is { } timeWindow)
        {
            foreach (var scheduleId in candidates.SelectMany(candidate => candidate.Rules).Select(rule => rule.TimeWindow?.HoursScheduleId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
            {
                windows[scheduleId] = await timeWindow.IsInsideAsync(scheduleId, start, cancellationToken);
            }
        }

        var accountDefault = candidates.FirstOrDefault(candidate => candidate.Agreement.IsAccountDefault)?.Agreement.ItemId;

        return AgreementCoverageEngine.Decide(request, candidates, accountDefault, windows, IgnoresCase);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CoverageRule>> GetRulesAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        // Once the rules written from other modules' terms are verified, an agreement covers what its rules say: without
        // rules, nothing, whatever terms it still keeps.
        var state = _services.GetService<IAgreementShapeState>();

        if (state is not null && await state.CoverageVerifiedAsync())
        {
            return agreement.CoverageRules ?? [];
        }

        var fallback = _fallbacks.SelectMany(source => source.GetRules(agreement) ?? []).ToList();

        if (agreement.CoverageRules is not { Count: > 0 } rules)
        {
            return fallback;
        }

        // An agreement that still has terms reads them until the step that wrote its rules is verified (D-19).
        return fallback.Count == 0 || state is null ? rules : fallback;
    }

    private bool IgnoresCase(string kind)
        => _filters.FirstOrDefault(filter => string.Equals(filter.Kind, kind, StringComparison.OrdinalIgnoreCase))?.IgnoreCase == true;
}
