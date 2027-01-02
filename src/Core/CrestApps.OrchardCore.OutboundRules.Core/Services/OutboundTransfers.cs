using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using OrchardCore;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Gives the leg of a transfer, a consult or a side call: an address of the site's own phone system is an internal leg,
/// and a telephone number needs a permit.
/// </summary>
public sealed class OutboundTransfers
{
    private readonly IOutboundRulesGate _gate;
    private readonly IOutboundDecisionDescriber _describer;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundTransfers"/> class.
    /// </summary>
    /// <param name="gate">The gate.</param>
    /// <param name="describer">Describes a refusal.</param>
    public OutboundTransfers(
        IOutboundRulesGate gate,
        IOutboundDecisionDescriber describer)
    {
        _gate = gate;
        _describer = describer;
    }

    /// <summary>
    /// Asks whether the call may be connected to the target now. Ask it immediately before the carrier.
    /// </summary>
    /// <param name="contact">The transfer.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundTransferPermission> AuthorizeAsync(OutboundTransferContact contact, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var target = contact.Target?.Trim();

        if (!PhoneNumber.TryFromE164(target, out var number))
        {
            return OutboundLeg.TryInternal(target, out var leg)
                ? new OutboundTransferPermission { Leg = leg }
                : new OutboundTransferPermission
                {
                    ReasonCode = OutboundReasonCodes.NoDestination,
                    Reason = _describer.DescribeReason(OutboundReasonCodes.NoDestination),
                };
        }

        // Every transfer is an attempt of its own: nothing repeats one under the same key.
        var confirmation = await _gate.AuthorizeAsync(
            new OutboundContactRequest
            {
                SourceKey = contact.SourceKey,
                Destination = number,
                CallerId = ToNumber(contact.CallerId),
                OriginalCallerId = ToNumber(contact.OriginalCallerId),
                ConversationId = contact.ConversationId,
                SubjectKind = contact.SubjectKind,
                SubjectId = contact.SubjectId,
                ActorUserId = contact.ActorUserId,
                AttemptKey = $"transfer:{IdGenerator.GenerateId()}",
            },
            new OutboundConfirmOptions
            {
                LegRole = OutboundLegRoles.Transfer,
            },
            cancellationToken);

        return confirmation.IsAllowed
            ? new OutboundTransferPermission
            {
                Leg = confirmation.ToLeg(OutboundLegRoles.Transfer),
            }
            : new OutboundTransferPermission
            {
                ReasonCode = confirmation.Decision.ReasonCode,
                Reason = await _describer.DescribeAsync(confirmation.Decision, cancellationToken),
            };
    }

    private static PhoneNumber ToNumber(string value)
        => PhoneNumber.TryFromE164(value?.Trim(), out var number) ? number : default;
}
