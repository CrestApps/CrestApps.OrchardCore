using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.Telephony.Core.OutboundRules;

/// <summary>
/// Asks the call screeners other modules registered before there were outbound rules, so they keep working and apply to
/// every call.
/// </summary>
public sealed class CallScreenersFactSource : IOutboundFactSource
{
    private readonly IOutboundCallScreeningService _screeningService;

    /// <summary>
    /// Initializes a new instance of the <see cref="CallScreenersFactSource"/> class.
    /// </summary>
    /// <param name="screeningService">Runs the registered screeners.</param>
    public CallScreenersFactSource(IOutboundCallScreeningService screeningService)
    {
        _screeningService = screeningService;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        CallScreenersFact.Key,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;

        if (!CallScreenersRule.AppliesTo(request))
        {
            return
            [
                OutboundFact.Unknown(CallScreenersFact.Key, OutboundReasonCodes.NotApplicable),
            ];
        }

        var result = await _screeningService.ScreenAsync(
            new OutboundCallScreeningContext
            {
                Request = new DialRequest
                {
                    To = request.Destination.Value,
                    From = request.CallerId.HasValue ? request.CallerId.Value : null,
                },
                Origin = request.Technology.IsAutomated() ? OutboundCallOrigin.AutomatedVoice : OutboundCallOrigin.SoftPhone,
            },
            cancellationToken);

        return
        [
            result is null
                ? OutboundFact.Unavailable(CallScreenersFact.Key, "no-decision")
                : OutboundFact.Known(CallScreenersFact.Key, new CallScreenersFact
                {
                    IsAllowed = result.IsAllowed,
                    Reason = result.Reason,
                }),
        ];
    }
}
