using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Gives the stops on record for calls and texts. The do-not-call lists have a fact of their own, so they are left out
/// here and asked once.
/// </summary>
public sealed class OptOutFactSource : IOutboundFactSource
{
    private static readonly string[] _channels = [ConsentChannels.Phone, ConsentChannels.Sms];

    private readonly IConsentService _consent;
    private readonly IStopRequestService _stopRequests;

    /// <summary>
    /// Initializes a new instance of the <see cref="OptOutFactSource"/> class.
    /// </summary>
    /// <param name="consent">The consent service.</param>
    /// <param name="stopRequests">The messages that may be a stop.</param>
    public OptOutFactSource(
        IConsentService consent,
        IStopRequestService stopRequests)
    {
        _consent = consent;
        _stopRequests = stopRequests;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.OptOut,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;
        var stops = new List<OptOutEntry>();

        foreach (var channel in _channels)
        {
            var status = await _consent.GetAsync(new ConsentQuery
            {
                Channel = channel,
                Address = request.Destination.Value,
                ContactKind = request.Party?.Kind,
                ContactId = request.Party?.Id,
                Purpose = request.Purpose,
                ExcludedSources = [ConsentSourceNames.DoNotCallLists],
            }, cancellationToken);

            if (status.HasOptedOut)
            {
                stops.Add(new OptOutEntry
                {
                    Channel = channel,
                    Purpose = request.Purpose,
                    Source = status.Source,
                });
            }
            else if (status.IsUnknown)
            {
                // Somebody may have said stop where the source can't look.
                return [OutboundFact.Unavailable(OutboundFactKeys.OptOut, string.Join(", ", status.UnknownSources))];
            }
        }

        return
        [
            OutboundFact.Known(OutboundFactKeys.OptOut, new OptOutFact
            {
                Stops = [.. stops],
                IsWaitingToBeRead = await _stopRequests.IsWaitingAsync(request.Destination.Value, cancellationToken),
            }),
        ];
    }
}
