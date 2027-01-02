using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Says whose the number to show is, from every list of numbers the site has.
/// </summary>
public sealed class CallerIdFactSource : IOutboundFactSource
{
    private readonly IEnumerable<IOutboundCallerIdSource> _sources;
    private readonly OutboundRulesSettingsReader _settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallerIdFactSource"/> class.
    /// </summary>
    /// <param name="sources">The lists of numbers.</param>
    /// <param name="settings">The settings reader.</param>
    public CallerIdFactSource(
        IEnumerable<IOutboundCallerIdSource> sources,
        OutboundRulesSettingsReader settings)
    {
        _sources = sources;
        _settings = settings;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.CallerId,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var callerId = context.Request.CallerId;

        if (!callerId.HasValue)
        {
            return [OutboundFact.Known(OutboundFactKeys.CallerId, new CallerIdFact())];
        }

        var fact = new CallerIdFact
        {
            IsGiven = true,
        };

        foreach (var source in _sources)
        {
            var answer = await source.FindAsync(callerId, cancellationToken);

            if (answer is null)
            {
                continue;
            }

            fact.HasNumberList = true;

            if (answer.Ownership is CallerIdOwnership.Owned or CallerIdOwnership.Verified)
            {
                fact.Ownership = answer.Ownership;
                fact.CanBeCalledBack |= answer.CanBeCalledBack;

                break;
            }
        }

        if (fact.Ownership == CallerIdOwnership.NotOwned)
        {
            var verified = (await _settings.GetAsync()).VerifiedCallerIds;
            fact.HasNumberList |= verified.Length > 0;

            if (verified.Contains(callerId.Value, StringComparer.Ordinal))
            {
                fact.Ownership = CallerIdOwnership.Verified;
                fact.CanBeCalledBack = true;
            }
            else if (context.Request.OriginalCallerId.HasValue && context.Request.OriginalCallerId == callerId)
            {
                fact.Ownership = CallerIdOwnership.OriginalCaller;
            }
        }

        return [OutboundFact.Known(OutboundFactKeys.CallerId, fact)];
    }
}
