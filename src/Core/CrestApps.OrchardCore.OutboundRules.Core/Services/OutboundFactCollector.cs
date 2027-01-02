using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Collects the facts of one decision from every source. A source that fails makes its facts unavailable, and the
/// rules that need them refuse.
/// </summary>
public sealed class OutboundFactCollector
{
    private readonly IOutboundFactSource[] _sources;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundFactCollector"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="logger">The logger.</param>
    public OutboundFactCollector(
        IEnumerable<IOutboundFactSource> sources,
        ILogger<OutboundFactCollector> logger)
    {
        _sources = sources.ToArray();
        _logger = logger;
    }

    /// <summary>
    /// Returns the facts a decision needs.
    /// </summary>
    /// <param name="request">The contact.</param>
    /// <param name="ruleSet">The rules in force.</param>
    /// <param name="keys">The keys of the facts.</param>
    /// <param name="nowUtc">The time the contact is judged for.</param>
    /// <param name="isPreview">Whether nothing will be stored or sent.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundFacts> CollectAsync(
        OutboundContactRequest request,
        OutboundRuleSet ruleSet,
        IReadOnlyCollection<string> keys,
        DateTime nowUtc,
        bool isPreview,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var facts = new Dictionary<string, OutboundFact>(StringComparer.Ordinal);
        var asked = new HashSet<IOutboundFactSource>();
        OutboundFactContext context = null;
        context = new OutboundFactContext(request, ruleSet, nowUtc, isPreview, GetAsync);

        // One after the other: the sources share the site's database session.
        foreach (var key in keys)
        {
            await GetAsync(key, cancellationToken);
        }

        return new OutboundFacts(facts.Values.Where(fact => keys.Contains(fact.Key, StringComparer.Ordinal)));

        async Task<OutboundFact> GetAsync(string key, CancellationToken token)
        {
            if (facts.TryGetValue(key, out var known))
            {
                return known;
            }

            var source = _sources.LastOrDefault(source => source.Keys.Contains(key, StringComparer.Ordinal));

            // A source that asks for a fact of its own would ask itself for ever.
            if (source is null || !asked.Add(source))
            {
                return OutboundFact.Unavailable(key, "No source gave this fact.");
            }

            await AskAsync(source, token);

            return facts.GetValueOrDefault(key) ?? OutboundFact.Unavailable(key, "The source didn't give this fact.");
        }

        async Task AskAsync(IOutboundFactSource source, CancellationToken token)
        {
            var name = source.GetType().Name;

            try
            {
                foreach (var fact in await source.CollectAsync(context, token))
                {
                    fact.Source ??= name;
                    fact.ReadUtc = nowUtc;
                    facts[fact.Key] = fact;
                }
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                _logger.LogError(exception, "The outbound fact source '{Source}' failed, so the contact can't be allowed now.", name);

                foreach (var key in source.Keys)
                {
                    var fact = OutboundFact.Unavailable(key, exception.GetType().Name, name);
                    fact.ReadUtc = nowUtc;
                    facts[key] = fact;
                }
            }
        }
    }
}
