using CrestApps.Core.Support;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Telnyx.Services;

public sealed partial class TelnyxOutboundBridgeOrchestrator
{
    private async Task<string> DialDestinationAsync(
        OutboundLeg destination,
        string agentLegCallControlId,
        TelnyxOutboundBridgeState agentState,
        CancellationToken cancellationToken,
        bool redelivered = false)
    {
        var body = new Dictionary<string, object>
        {
            ["connection_id"] = _options.ConnectionId,
            // Correlate the destination leg back to the agent leg so its call.answered can bridge the two, and
            // carry the voicemail recipient so a no-answer destination hangup can send the caller to voicemail.
            ["client_state"] = new TelnyxOutboundBridgeState
            {
                Intent = TelnyxOutboundBridgeState.DestinationLegIntent,
                PeerCallControlId = agentLegCallControlId,
                VoicemailRecipientUserId = agentState.VoicemailRecipientUserId,
                DialedByUserId = agentState.DialedByUserId,
                // A consult's number names the call being consulted about, so its answer and its hang-up are read as
                // the consult's.
                TransferOfCallControlId = agentState.ConsultOfCallControlId,
                Redelivered = redelivered ? true : null,
            }.ToClientState(),
            // Telnyx de-duplicates by command_id, so a redelivered agent-answered webhook cannot place a
            // second destination call. The one leg rung again after a refusal has an id of its own.
            ["command_id"] = redelivered ? $"ob-dest-again-{agentLegCallControlId}" : $"ob-dest-{agentLegCallControlId}",
        };

        if (!string.IsNullOrWhiteSpace(agentState.CallerId))
        {
            body["from"] = agentState.CallerId;
        }

        // Present the caller's name to the destination so a callee ringing on an internal extension call sees who
        // is calling instead of just the caller-id number.
        if (!string.IsNullOrWhiteSpace(agentState.CallerDisplayName))
        {
            body["from_display_name"] = agentState.CallerDisplayName;
        }

        // A PSTN destination is terminated through the outbound voice profile, but an internal SIP destination
        // -- an extension call to another registered browser credential (sip:{cred}@...) -- must NOT carry one:
        // with an outbound voice profile Telnyx routes the leg as an outbound/PSTN call and never delivers it to
        // the registered credential, so it clears immediately without ringing. The agent leg reaches the caller's
        // own credential the same way (no voice profile), which is why it connects and this one did not.
        var destinationIsInternalSip = destination.IsInternal &&
            destination.Endpoint.StartsWith("sip:", StringComparison.OrdinalIgnoreCase);

        if (!destinationIsInternalSip && !string.IsNullOrWhiteSpace(_options.OutboundVoiceProfileId))
        {
            body["outbound_voice_profile_id"] = _options.OutboundVoiceProfileId;
        }

        // A colleague's soft phone is rung on this leg, and must ring it rather than answer it as a leg of its own. The
        // SDK may hand the phone no client state, so the leg says what it is in a SIP header too.
        if (destinationIsInternalSip)
        {
            body["custom_headers"] = new[]
            {
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["name"] = TelnyxTransferCommands.DestinationLegSipHeader,
                    ["value"] = "1",
                },
            };
        }

        // Bound the ring so an unanswered internal extension call is released and can fall to voicemail rather
        // than ringing indefinitely.
        if (agentState.RingTimeoutSeconds is > 0)
        {
            body["timeout_secs"] = agentState.RingTimeoutSeconds.Value;
        }

        try
        {
            var originate = new TelnyxOriginateRequest
            {
                Leg = destination,
            };

            // The body was already assembled above in the provider's own shape, so it is carried straight
            // through rather than unpacked into named fields and packed again.
            foreach (var field in body)
            {
                originate.AdditionalFields[field.Key] = field.Value;
            }

            var result = await _apiClient.OriginateAsync(originate, cancellationToken);

            if (!result.Succeeded)
            {
                _logger.LogError(
                    "Telnyx rejected the destination leg of an outbound bridge with status code {StatusCode}. Response: {Response}",
                    result.StatusCode,
                    result.ErrorBody.SanitizeLogValue());

                return null;
            }

            return result.CallControlId;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while dialing the destination leg of a Telnyx outbound bridge.");

            return null;
        }
    }
}
