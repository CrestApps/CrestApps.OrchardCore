using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.Telnyx.Services;

public sealed partial class TelnyxTelephonyProvider
{
    /// <inheritdoc/>
    public ValueTask<string> GetDefaultCallerIdAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult(_options.DefaultOutboundCallerId);

    /// <inheritdoc/>
    public ValueTask<string> GetAudioTestDestinationAsync(CancellationToken cancellationToken = default)
        => ValueTask.FromResult(_options.EchoTestDestination);

    private Dictionary<string, object> CreateDialBody(DialRequest request, string callerId)
    {
        var body = new Dictionary<string, object>
        {
            ["connection_id"] = _options.ConnectionId,
        };

        if (!string.IsNullOrWhiteSpace(callerId))
        {
            body["from"] = callerId;
        }

        if (!string.IsNullOrWhiteSpace(_options.OutboundVoiceProfileId))
        {
            body["outbound_voice_profile_id"] = _options.OutboundVoiceProfileId;
        }

        // A dialer call screened for answering machines: Telnyx reports who answered in its own event a few seconds
        // after the answer, and the agent is connected only when that says a person did.
        if (AnsweringMachineDetectionMode(request.Metadata) is { } detection)
        {
            body["answering_machine_detection"] = detection;

            // The person who answers hears silence while Telnyx listens. Bounded, a call it is still unsure about
            // ends in not_sure, which connects the agent, rather than in up to thirty seconds of dead air.
            if (AnsweringMachineDetectionTimeoutMilliseconds(request.Metadata) is { } analysisMilliseconds)
            {
                body["answering_machine_detection_config"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["total_analysis_time_millis"] = analysisMilliseconds,
                };
            }
        }

        // A dialer call says how long it rings before it is given up; without it Telnyx rings for its own default.
        if (RingTimeoutSeconds(request.Metadata) is { } ringTimeoutSeconds)
        {
            body["timeout_secs"] = ringTimeoutSeconds;
        }

        // Telnyx de-duplicates a repeated command by its command_id, so an idempotency key supplied by the
        // caller becomes the command id: a retried outbound POST after a lost response is then rejected as a
        // duplicate instead of placing a second call.
        if (request.Metadata?.TryGetValue(
            TelephonyConstants.RequestMetadata.IdempotencyKey,
            out var idempotencyKey) == true &&
            !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            body["command_id"] = idempotencyKey;
        }

        return body;
    }
}
