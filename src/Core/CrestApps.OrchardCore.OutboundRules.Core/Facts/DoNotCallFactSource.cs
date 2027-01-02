using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Facts;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Asks each do-not-call list once: the site's own lists for every contact, and a country's national registry only for
/// the contacts its rules are about, because asking costs time and often money.
/// </summary>
public sealed class DoNotCallFactSource : IOutboundFactSource
{
    private readonly IEnumerable<INationalDoNotCallRegistry> _registries;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DoNotCallFactSource"/> class.
    /// </summary>
    /// <param name="registries">The do-not-call lists the site has; none when the site has no such feature.</param>
    /// <param name="logger">The logger.</param>
    public DoNotCallFactSource(
        IEnumerable<INationalDoNotCallRegistry> registries,
        ILogger<DoNotCallFactSource> logger)
    {
        _registries = registries;
        _logger = logger;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.DoNotCall,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var numberCountry = (await context.GetFactAsync(OutboundFactKeys.Location, cancellationToken)).As<LocationFact>()?.NumberCountry;
        var answers = new List<DoNotCallListAnswer>();

        foreach (var registry in _registries)
        {
            if (registry.CountryCode is null || IsNeeded(context, registry.CountryCode, numberCountry))
            {
                answers.Add(await AskAsync(registry, context, cancellationToken));
            }
        }

        return
        [
            OutboundFact.Known(OutboundFactKeys.DoNotCall, new DoNotCallFact
            {
                Lists = [.. answers],
            }),
        ];
    }

    private async Task<DoNotCallListAnswer> AskAsync(INationalDoNotCallRegistry registry, OutboundFactContext context, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await registry.CheckAsync(context.Request.Destination, cancellationToken);
            answer.AsOfUtc ??= context.NowUtc;

            return answer;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "The do-not-call list '{Registry}' couldn't be asked, so contacts it applies to wait.", registry.Key);

            return new DoNotCallListAnswer
            {
                Name = registry.Key,
                Country = registry.CountryCode,
                State = DoNotCallListState.CouldNotCheck,
            };
        }
    }

    // A country registers its own numbers only.
    private static bool IsNeeded(OutboundFactContext context, string country, string numberCountry)
        => (string.IsNullOrEmpty(numberCountry) || string.Equals(numberCountry, country, StringComparison.OrdinalIgnoreCase)) &&
            context.RuleSet.Definitions.Any(definition =>
                string.Equals(definition.Family, OutboundRuleFamilies.Registry, StringComparison.Ordinal) &&
                string.Equals(OutboundRuleSet.GetCountry(definition.Jurisdiction), country, StringComparison.OrdinalIgnoreCase) &&
                definition.AppliesTo.Includes(context.Request.Channel, context.Request.Purpose, context.Request.Technology));
}
