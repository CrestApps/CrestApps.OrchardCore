using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.Telephony.Services;

namespace CrestApps.OrchardCore.Telephony.Core.OutboundRules;

/// <summary>
/// Gives what the destination policy says about a number: emergency, premium and blocked numbers can't be called.
/// </summary>
public sealed class DestinationFactSource : IOutboundFactSource
{
    private readonly IDialDestinationPolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="DestinationFactSource"/> class.
    /// </summary>
    /// <param name="policy">The destination policy.</param>
    public DestinationFactSource(IDialDestinationPolicy policy)
    {
        _policy = policy;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.Destination,
    ];

    /// <inheritdoc/>
    public Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var decision = _policy.Evaluate(context.Request.Destination.Value, new DialDestinationContext
        {
            Operation = string.Equals(context.Request.Purpose, ConsentPurposes.ServiceTransfer, StringComparison.OrdinalIgnoreCase)
                ? DialDestinationOperation.Transfer
                : DialDestinationOperation.Dial,
        });

        return Task.FromResult<IReadOnlyCollection<OutboundFact>>(
        [
            OutboundFact.Known(OutboundFactKeys.Destination, new DestinationFact
            {
                IsAllowed = decision.IsAllowed,
                Reason = decision.Outcome.ToString(),
            }),
        ]);
    }
}
