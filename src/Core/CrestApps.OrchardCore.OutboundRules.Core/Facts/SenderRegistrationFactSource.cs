using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Says how the number a text is sent from is registered.
/// </summary>
public sealed class SenderRegistrationFactSource : IOutboundFactSource
{
    private readonly IEnumerable<ISenderRegistrationProvider> _providers;

    /// <summary>
    /// Initializes a new instance of the <see cref="SenderRegistrationFactSource"/> class.
    /// </summary>
    /// <param name="providers">The providers.</param>
    public SenderRegistrationFactSource(IEnumerable<ISenderRegistrationProvider> providers)
    {
        _providers = providers;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.SenderRegistration,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.Equals(context.Request.Channel, ConsentChannels.Sms, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var provider in _providers.OrderBy(provider => provider.Order))
            {
                if (await provider.FindAsync(context.Request.CallerId, cancellationToken) is { } registration)
                {
                    return [OutboundFact.Known(OutboundFactKeys.SenderRegistration, registration, provider.GetType().Name)];
                }
            }
        }

        return [OutboundFact.Unknown(OutboundFactKeys.SenderRegistration, "No provider knows the number's registration.")];
    }
}
