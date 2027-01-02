using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telnyx;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Writes the messages of the simulated carrier as Telnyx does, and signs them with a key made up for the simulator.
/// </summary>
internal static class TelnyxWebhooks
{
    private static readonly Ed25519PrivateKeyParameters _key = new(Encoding.ASCII.GetBytes("a key only the simulator knows.."), 0);

    /// <summary>
    /// Gets the public half of the key, as an administrator enters it.
    /// </summary>
    public static string PublicKey { get; } = Convert.ToBase64String(_key.GeneratePublicKey().GetEncoded());

    /// <summary>
    /// Writes and signs a message.
    /// </summary>
    /// <param name="notice">The message.</param>
    /// <param name="connectionId">The connection the call is on.</param>
    /// <param name="sentAt">The moment it is sent.</param>
    /// <returns>The request.</returns>
    public static HttpRequestMessage CreateRequest(CarrierNotice notice, string connectionId, DateTimeOffset sentAt)
    {
        var body = Create(notice, connectionId).ToJsonString();
        var timestamp = sentAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var request = new HttpRequestMessage(HttpMethod.Post, TelnyxConstants.WebhookPath)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

        request.Headers.Add(TelnyxConstants.TimestampHeaderName, timestamp);
        request.Headers.Add(TelnyxConstants.SignatureHeaderName, Sign($"{timestamp}|{body}"));

        return request;
    }

    /// <summary>
    /// Writes a message.
    /// </summary>
    /// <param name="notice">The message.</param>
    /// <param name="connectionId">The connection the call is on.</param>
    /// <returns>The message.</returns>
    public static JsonObject Create(CarrierNotice notice, string connectionId)
    {
        var leg = notice.Leg;
        var isIncoming = leg.Kind == LegKind.Caller;
        var payload = new JsonObject
        {
            ["call_control_id"] = leg.Id,
            ["call_leg_id"] = $"{leg.Id}-leg",
            ["call_session_id"] = $"{leg.PeerId ?? leg.Id}-session",
            ["connection_id"] = connectionId,
            ["direction"] = isIncoming ? "incoming" : "outgoing",
            ["from"] = isIncoming ? leg.Party : leg.OwnNumber,
            ["to"] = isIncoming ? leg.OwnNumber : leg.Address ?? leg.Party,
            ["start_time"] = Format(leg.CreatedUtc),
        };

        if (leg.ClientState is not null)
        {
            payload["client_state"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(leg.ClientState));
        }

        foreach (var (name, value) in notice.Details ?? new Dictionary<string, string>())
        {
            payload[name] = value;
        }

        if (notice is { Event: null, State: LegState.Initiated })
        {
            payload["state"] = isIncoming ? "parked" : "bridging";
        }
        else if (notice is { Event: null, State: LegState.Ended })
        {
            payload["end_time"] = Format(notice.AtUtc);
            payload["hangup_cause"] = GetCause(notice.Cause);
            payload["hangup_source"] = leg.EndedByParty ? (isIncoming ? "caller" : "callee") : "unknown";
            payload["sip_hangup_cause"] = GetSipCause(leg, notice.Cause);
        }
        else if (notice is { Event: null, Verdict: { } verdict })
        {
            payload["result"] = verdict == AnswerClassification.Human ? "human_residence" : "machine";
        }

        return new JsonObject
        {
            ["data"] = new JsonObject
            {
                ["record_type"] = "event",
                ["event_type"] = GetType(notice),
                ["id"] = notice.Id,
                ["occurred_at"] = Format(notice.AtUtc),
                ["payload"] = payload,
            },
            ["meta"] = new JsonObject { ["attempt"] = 1 },
        };
    }

    private static string GetType(CarrierNotice notice)
        => notice.Event ?? notice switch
        {
            { Verdict: not null } => "call.machine.premium.detection.ended",
            { State: LegState.Initiated } => "call.initiated",
            { State: LegState.Ringing } => "call.ringing",
            { State: LegState.Answered } => "call.answered",
            _ => "call.hangup",
        };

    private static string GetCause(HangupCause? cause)
        => cause switch
        {
            HangupCause.Busy => "user_busy",
            HangupCause.Rejected => "call_rejected",
            HangupCause.NoAnswer => "timeout",
            HangupCause.Canceled => "originator_cancel",
            HangupCause.NotInService => "unallocated_number",
            _ => "normal_clearing",
        };

    private static string GetSipCause(SimulatedLeg leg, HangupCause? cause)
        => leg.IsUnreachable
            ? "480"
            : cause switch
            {
                HangupCause.Busy => "486",
                HangupCause.Rejected => "603",
                HangupCause.NoAnswer => "408",
                HangupCause.Canceled => "487",
                HangupCause.NotInService => "404",
                _ => "200",
            };

    private static string Format(DateTime utc)
        => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

    private static string Sign(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var signer = new Ed25519Signer();
        signer.Init(forSigning: true, _key);
        signer.BlockUpdate(bytes, 0, bytes.Length);

        return Convert.ToBase64String(signer.GenerateSignature());
    }
}
