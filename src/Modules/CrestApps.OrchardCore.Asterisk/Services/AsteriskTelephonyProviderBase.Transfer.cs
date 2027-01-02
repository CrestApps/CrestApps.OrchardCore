using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.Asterisk.Services;

internal abstract partial class AsteriskTelephonyProviderBase
{
    public async Task<TelephonyResult> TransferAsync(TransferRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.CallId) || string.IsNullOrWhiteSpace(request.To))
        {
            return TelephonyResult.Failed(S["A call ID and destination are required to transfer the call."].Value);
        }

        // A colleague's extension is reached inside the switch. A number comes with the leg the outbound rules allowed.
        var leg = request.Leg;

        if (leg is null && (!request.IsExtension || !OutboundLeg.TryInternal(request.To, out leg)))
        {
            return TelephonyResult.Failed(S["The call isn't transferred, because the outbound rules weren't asked about it."].Value, TelephonyConstants.ErrorCodes.NotAllowed);
        }

        var settings = await GetResolvedSettingsAsync(cancellationToken);

        if (!IsConfigured(settings))
        {
            return NotConfigured();
        }

        var endpoint = AsteriskSettingsUtilities.ResolveEndpoint(settings.EndpointTemplate, leg.Endpoint);

        if (!AsteriskSettingsUtilities.TryGetImmediateConnectionRoute(endpoint, out var extension, out var context))
        {
            return TelephonyResult.Failed(S["Blind transfers require a Local endpoint template such as Local/{number}@default."].Value);
        }

        if (await _outboundLegs.TryUseAsync(leg, ConsentChannels.Phone, settings.OutboundCallerId, cancellationToken) is not null)
        {
            return TelephonyResult.Failed(S["The outbound rules' permit for this transfer ended before it was made. Try again."].Value, TelephonyConstants.ErrorCodes.NotAllowed);
        }

        var result = await ExecuteCallActionAsync(
            request.CallId,
            HttpMethod.Post,
            "channels/{callId}/continue",
            new Dictionary<string, string>
            {
                ["context"] = context,
                ["extension"] = extension,
                ["priority"] = "1",
            },
            null,
            () => BuildCall(request.CallId, CallState.Disconnected),
            S["The call could not be transferred."].Value,
            S["A call ID is required to transfer the call."].Value,
            cancellationToken);

        await _outboundLegs.ReportAsync(
            leg,
            result.Succeeded ? OutboundAttemptState.Accepted : result.OutcomeUnknown ? OutboundAttemptState.Unknown : OutboundAttemptState.NotAccepted,
            request.CallId,
            cancellationToken);

        return result;
    }

    /// <inheritdoc/>
    public async ValueTask<string> GetDefaultCallerIdAsync(CancellationToken cancellationToken = default)
        => (await GetResolvedSettingsAsync(cancellationToken))?.OutboundCallerId;
}
