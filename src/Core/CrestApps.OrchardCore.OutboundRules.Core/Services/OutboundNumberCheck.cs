using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Answers what would happen if somebody were contacted now, and when they could be. Nothing is stored, and nobody is
/// contacted.
/// </summary>
public sealed class OutboundNumberCheck
{
    /// <summary>
    /// The source of a checked call.
    /// </summary>
    public const string CallSourceKey = "check-call";

    /// <summary>
    /// The source of a checked text.
    /// </summary>
    public const string TextSourceKey = "check-text";

    // A wait can end where another one starts, such as a pause that ends at night. A few steps find the end of them all.
    private const int MaximumSteps = 10;

    private readonly IOutboundRulesGate _gate;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundNumberCheck"/> class.
    /// </summary>
    /// <param name="gate">The gate.</param>
    public OutboundNumberCheck(IOutboundRulesGate gate)
    {
        _gate = gate;
    }

    /// <summary>
    /// Checks a number.
    /// </summary>
    /// <param name="request">The number and how it would be contacted.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public Task<OutboundNumberCheckResult> CheckAsync(OutboundNumberCheckRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var isText = string.Equals(request.Channel, ConsentChannels.Sms, StringComparison.OrdinalIgnoreCase);

        return CheckAsync(
            new OutboundContactRequest
            {
                SourceKey = isText ? TextSourceKey : CallSourceKey,
                Channel = isText ? ConsentChannels.Sms : ConsentChannels.Phone,
                Purpose = request.Purpose,
                Technology = request.Technology,
                Destination = request.Number,
                CallerId = request.CallerId,
            },
            asIfEnforced: false,
            cancellationToken);
    }

    /// <summary>
    /// Checks a contact that is planned.
    /// </summary>
    /// <param name="request">The contact.</param>
    /// <param name="asIfEnforced">Whether the rules that only write down what they would refuse count too.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundNumberCheckResult> CheckAsync(
        OutboundContactRequest request,
        bool asIfEnforced,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = await _gate.PreviewAsync(request, new OutboundPreviewOptions { AsIfEnforced = asIfEnforced }, cancellationToken);
        var result = new OutboundNumberCheckResult
        {
            Decision = now,
            FirstAllowedUtc = now.IsAllowed ? now.DecidedUtc : null,
        };
        var next = now;

        // A check that couldn't be made now says nothing about later.
        for (var step = 0;
            step < MaximumSteps && next.ReasonCode is not OutboundReasonCodes.EvidenceUnavailable && next.NotBeforeUtc is DateTime notBeforeUtc;
            step++)
        {
            next = await _gate.PreviewAsync(request, new OutboundPreviewOptions { AsIfEnforced = asIfEnforced, AtUtc = notBeforeUtc }, cancellationToken);

            if (next.IsAllowed)
            {
                result.FirstAllowedUtc = notBeforeUtc;
            }
        }

        return result;
    }
}
