using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Gives the contacts already made to the person, from the stored decisions.
/// </summary>
public sealed class AttemptsFactSource : IOutboundFactSource
{
    private readonly IOutboundDecisionStore _decisions;
    private readonly IEnumerable<IRelatedNumberSource> _relatedNumbers;
    private readonly OutboundRulesSettingsReader _settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="AttemptsFactSource"/> class.
    /// </summary>
    /// <param name="decisions">The stored decisions.</param>
    /// <param name="relatedNumbers">The sources of the person's other numbers.</param>
    /// <param name="settings">The settings reader.</param>
    public AttemptsFactSource(
        IOutboundDecisionStore decisions,
        IEnumerable<IRelatedNumberSource> relatedNumbers,
        OutboundRulesSettingsReader settings)
    {
        _decisions = decisions;
        _relatedNumbers = relatedNumbers;
        _settings = settings;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.Attempts,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;
        var settings = await _settings.GetAsync();

        var hours = context.RuleSet.Definitions
            .Where(definition => definition.Family == OutboundRuleFamilies.Frequency)
            .SelectMany(definition => definition.Versions)
            .Select(version => version.GetParameters<FrequencyParameters>().WindowHours)
            .Append(settings.MaximumAttempts is null ? 0 : settings.AttemptWindowHours)
            .Max();

        var since = context.NowUtc.AddHours(-hours);
        var numbers = new HashSet<string>(StringComparer.Ordinal);

        if (request.Destination.HasValue)
        {
            numbers.Add(request.Destination.Value);
        }

        foreach (var source in _relatedNumbers)
        {
            numbers.UnionWith((await source.GetNumbersAsync(context, cancellationToken)).Where(number => number.HasValue).Select(number => number.Value));
        }

        var attempts = await _decisions.ListAttemptsAsync(
            numbers,
            request.Party is { IsEmpty: false } party ? party.ToString() : null,
            since,
            context.NowUtc,
            request.AttemptKey,
            cancellationToken);

        return
        [
            OutboundFact.Known(OutboundFactKeys.Attempts, new AttemptsFact
            {
                SinceUtc = since,
                Attempts = [.. attempts],
            }),
        ];
    }
}
