using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Lists the rules as they stand for this site today.
/// </summary>
public sealed class OutboundRuleCatalog
{
    private readonly IOutboundRuleSetProvider _ruleSets;
    private readonly OutboundRuleConfirmationStore _confirmations;
    private readonly IClock _clock;
    private readonly OutboundRulesOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleCatalog"/> class.
    /// </summary>
    /// <param name="ruleSets">The rules.</param>
    /// <param name="confirmations">The reviews stated on this site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The host's settings.</param>
    public OutboundRuleCatalog(
        IOutboundRuleSetProvider ruleSets,
        OutboundRuleConfirmationStore confirmations,
        IClock clock,
        IOptions<OutboundRulesOptions> options)
    {
        _ruleSets = ruleSets;
        _confirmations = confirmations;
        _clock = clock;
        _options = options.Value;
    }

    /// <summary>
    /// Lists every rule, and every place that has none of its own, by place.
    /// </summary>
    public async Task<IReadOnlyList<OutboundRuleEntry>> GetRulesAsync()
    {
        var ruleSet = _ruleSets.GetRuleSet();
        var day = DateOnly.FromDateTime(_clock.UtcNow);
        var confirmations = (await _confirmations.ListAsync()).ToDictionary(item => item.RuleId, StringComparer.Ordinal);
        var site = new SiteRulesFact
        {
            Confirmations = [.. confirmations.Values.Select(item => item.ToFact())],
        };
        var entries = new List<OutboundRuleEntry>();

        foreach (var place in ruleSet.Jurisdictions
            .Where(place => place.Coverage != OutboundJurisdictionCoverage.NotResearched)
            .OrderBy(place => place.Code.Contains('-', StringComparison.Ordinal))
            .ThenBy(place => place.Name, StringComparer.CurrentCulture))
        {
            foreach (var definition in ruleSet.GetDefinitions(place.Code))
            {
                var (status, due) = OutboundReviewStates.Get(definition, site, day);

                entries.Add(new OutboundRuleEntry
                {
                    Id = definition.Id,
                    Definition = definition,
                    Place = place,
                    Version = definition.GetVersion(day),
                    Hash = definition.Hash,
                    Status = status,
                    ReviewDue = due,
                    Confirmation = confirmations.GetValueOrDefault(definition.Id),
                    IsRecordedOnly = !OutboundRuleEvaluator.IsAlwaysEnforced(definition.Family) &&
                        (_options.RecordOnlyFamilies ?? []).Contains(definition.Family, StringComparer.OrdinalIgnoreCase),
                });
            }

            if (place.Coverage == OutboundJurisdictionCoverage.CountryOnly)
            {
                var (status, due) = OutboundReviewStates.Get(place, site, day);
                var id = OutboundReviewStates.GetId(place);

                entries.Add(new OutboundRuleEntry
                {
                    Id = id,
                    Place = place,
                    Hash = place.Hash,
                    Status = status,
                    ReviewDue = due,
                    Confirmation = confirmations.GetValueOrDefault(id),
                });
            }
        }

        return entries;
    }

    /// <summary>
    /// Returns a rule, or <see langword="null"/>.
    /// </summary>
    /// <param name="id">The entry's id.</param>
    public async Task<OutboundRuleEntry> FindAsync(string id)
        => string.IsNullOrEmpty(id) ? null : (await GetRulesAsync()).FirstOrDefault(entry => string.Equals(entry.Id, id, StringComparison.Ordinal));
}
