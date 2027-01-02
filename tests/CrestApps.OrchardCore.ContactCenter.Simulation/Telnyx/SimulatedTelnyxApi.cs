using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Telnyx.Services;
using Microsoft.AspNetCore.WebUtilities;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The Telnyx API in front of the simulated carrier. A request it doesn't know is answered with an error and breaks the run, so
/// an adapter can't start to use something nobody simulates without anybody noticing.
/// </summary>
internal sealed class SimulatedTelnyxApi
{
    private const string PhoneNumberId = "sim-number-1";

    private readonly SimulatedCarrier _carrier;
    private readonly Func<string, string> _findUser;
    private readonly Dictionary<string, TelnyxConference> _conferences = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _agentLegs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _commands = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _recordings = new(StringComparer.Ordinal);
    private int _credentials;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulatedTelnyxApi"/> class.
    /// </summary>
    /// <param name="carrier">The carrier.</param>
    /// <param name="findUser">Finds whose phone is registered with a SIP user name now.</param>
    public SimulatedTelnyxApi(SimulatedCarrier carrier, Func<string, string> findUser)
    {
        _carrier = carrier;
        _findUser = findUser;
    }

    /// <summary>
    /// Gets the requests nobody simulates.
    /// </summary>
    public List<string> Unknown { get; } = [];

    /// <summary>
    /// Answers a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: TelnyxFace.ApiKey })
        {
            return Refuse(HttpStatusCode.Unauthorized, "10009", "Authentication failed");
        }

        var path = request.RequestUri.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).Skip(1).ToArray();
        var body = request.Content is null ? [] : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))?.AsObject() ?? [];

        try
        {
            var answer = await RouteAsync(request, path, body, cancellationToken);

            if (answer is not null)
            {
                return Answer(HttpStatusCode.OK, answer);
            }
        }
        catch (CarrierRefusedException exception)
        {
            return Refuse(HttpStatusCode.UnprocessableEntity, exception.Reason switch
            {
                CarrierRefusal.CallOver => "90018",
                CarrierRefusal.NotAnswered => "90034",
                _ => "90006",
            }, exception.Message);
        }
        catch (CarrierUnreachableException exception)
        {
            throw new HttpRequestException(exception.Message, exception);
        }

        Unknown.Add($"{request.Method} {request.RequestUri.PathAndQuery}");

        return Refuse(HttpStatusCode.NotImplemented, "10007", "Nobody simulates this.");
    }

    private async Task<JsonObject> RouteAsync(HttpRequestMessage request, string[] path, JsonObject body, CancellationToken cancellationToken)
    {
        var isGet = request.Method == HttpMethod.Get;

        if (isGet && !_carrier.IsReachable)
        {
            throw new CarrierUnreachableException("The carrier is down.");
        }

        return path switch
        {
            ["calls"] when request.Method == HttpMethod.Post => await DialAsync(body, cancellationToken),
            ["calls", var id] when isGet => GetCall(id),
            ["calls", var id, "actions", var action] => await ActAsync(id, action, body, cancellationToken),
            ["connections", _, "active_calls"] when isGet => ListCalls(),
            ["conferences"] when isGet => FindConferences(request.RequestUri.Query),
            ["conferences"] => await OpenConferenceAsync(body),
            ["conferences", var id] when isGet => Data(Describe(GetConference(id))),
            ["conferences", var id, "participants"] when isGet => ListParticipants(GetConference(id)),
            ["conferences", var id, "actions", var action] => await ActAsync(GetConference(id), action, body),
            ["telephony_credentials"] when request.Method == HttpMethod.Post => CreateCredential(),
            ["telephony_credentials", _] when request.Method == HttpMethod.Delete => Done(),
            ["phone_numbers"] when isGet => List(new JsonObject
            {
                ["id"] = PhoneNumberId,
                ["phone_number"] = SimulatedVoiceProvider.OwnNumber,
                ["status"] = "active",
                ["connection_id"] = TelnyxFace.ConnectionId,
            }),

            // No number of the site is registered for texts.
            ["10dlc", ..] or ["messaging_tollfree", ..] when isGet => List(),
            _ => null,
        };
    }

    private async Task<JsonObject> DialAsync(JsonObject body, CancellationToken cancellationToken)
    {
        var to = Read(body, "to");
        var clientState = Decode(Read(body, "client_state"));
        var commandId = Read(body, "command_id");
        var limit = body["timeout_secs"] is { } seconds ? TimeSpan.FromSeconds(seconds.GetValue<int>()) : (TimeSpan?)null;

        if (body.ContainsKey("supervise_call_control_id"))
        {
            return null;
        }

        if (!to.StartsWith("sip:", StringComparison.OrdinalIgnoreCase))
        {
            return Data(Describe(await _carrier.DialAsync(new CarrierDial
            {
                Number = to,
                From = Read(body, "from"),
                CommandId = commandId,
                DetectsMachines = Read(body, "answering_machine_detection") is not (null or "disabled"),
                RingLimit = limit,
                ClientState = clientState,
            }, cancellationToken)));
        }

        if (commandId is not null && _agentLegs.TryGetValue(commandId, out var known))
        {
            return Data(Describe(_carrier.Find(known)));
        }

        TelnyxOutboundBridgeState.TryParse(clientState, out var state);
        var sipUserName = to["sip:".Length..].Split('@')[0];
        var userId = state?.RingUserId ?? state?.TargetUserId ?? _findUser(sipUserName) ?? sipUserName;

        // The browser answers by itself whatever it isn't asked about: only the leg of an offer waits for the click.
        var isOffer = state is { Intent: TelnyxOutboundBridgeState.ContactCenterPreDialedAgentLegIntent, AnswersOnArrival: not true };
        var leg = await _carrier.RingAgentAsync(
            userId,
            state?.PeerCallControlId,
            state?.Intent == TelnyxOutboundBridgeState.ContactCenterPreDialedAgentLegIntent ? state.ReservationId : null,
            answersByItself: !isOffer,
            joinsOnAnswer: false,
            limit,
            clientState,
            isKnown: _findUser(sipUserName) == userId,
            cancellationToken);

        leg.Address = to;

        if (commandId is not null)
        {
            _agentLegs[commandId] = leg.Id;
        }

        return Data(Describe(leg));
    }

    private async Task<JsonObject> ActAsync(string legId, string action, JsonObject body, CancellationToken cancellationToken)
    {
        // A command that came before isn't carried out again.
        if (Read(body, "command_id") is { } commandId && !_commands.Add($"{legId} {action} {commandId}"))
        {
            return Done();
        }

        var leg = _carrier.Find(legId);

        // What is written on the leg stays there, and comes back with what happens from now on.
        if (leg is { IsLive: true } && Decode(Read(body, "client_state")) is { } clientState)
        {
            leg.ClientState = clientState;
        }

        switch (action)
        {
            case "answer":
                await _carrier.AnswerAsync(legId);

                return Done();

            case "hangup" or "reject":
                await _carrier.HangUpAsync(legId);

                return Done();

            case "bridge":
                await BridgeAsync(legId, Read(body, "call_control_id"), parks: Read(body, "park_after_unbridge") == "self");

                return Done();

            case "transfer":
                await _carrier.TransferAsync(legId, new CarrierDial
                {
                    Kind = LegKind.Transfer,
                    Number = Read(body, "to"),
                    From = Read(body, "from"),
                    ClientState = Decode(Read(body, "target_leg_client_state")),
                }, interactionId: null, cancellationToken);

                return Done();

            case "playback_start":
                await PlayAsync(leg, legId, body);

                return Done();

            case "playback_stop":
                await _carrier.PlayAsync(legId, "silence");

                return Done();

            case "speak":
                await SpeakAsync(leg, legId, Read(body, "payload"), "call.speak.ended", details: null);

                return Done();

            case "gather_using_speak" or "gather_using_audio":
                // Nobody presses a key.
                await SpeakAsync(leg, legId, Read(body, "payload"), "call.gather.ended", new Dictionary<string, string> { ["status"] = "timeout", ["digits"] = string.Empty });

                return Done();

            case "record_start":
                _recordings[legId] = $"recording-{(_recordings.Count + 1).ToString(CultureInfo.InvariantCulture)}";

                return Done();

            case "record_stop":
                EndRecording(leg);

                return Done();

            case "client_state_update":
                return leg is { IsLive: true } ? Done() : throw new CarrierRefusedException("The call is over.", CarrierRefusal.CallOver);

            case "record_pause" or "record_resume" or "send_dtmf" or "suppression_start" or "suppression_stop":
                return Done();

            default:
                return null;
        }
    }

    private async Task BridgeAsync(string legId, string otherId, bool parks)
    {
        await _carrier.JoinAsync(legId, otherId, moves: true);

        var leg = _carrier.Find(legId);
        var other = _carrier.Find(otherId);
        leg.EndsWithPeer = !parks;
        other.EndsWithPeer = true;
        _carrier.Tell(leg, "call.bridged");
        _carrier.Tell(other, "call.bridged");
    }

    private async Task PlayAsync(SimulatedLeg leg, string legId, JsonObject body)
    {
        var loops = body.ContainsKey("loop");
        await _carrier.PlayAsync(legId, loops ? "music" : "clip");
        _carrier.Tell(leg, "call.playback.started");

        if (!loops)
        {
            _carrier.Tell(leg, "call.playback.ended", new Dictionary<string, string> { ["status"] = "completed" }, TimeSpan.FromSeconds(5), () => leg.Audio = null);
        }
    }

    // What played before goes on once everything is said.
    private async Task SpeakAsync(SimulatedLeg leg, string legId, string text, string ends, Dictionary<string, string> details)
    {
        var before = leg?.Audio;
        await _carrier.PlayAsync(legId, "speech");
        _carrier.Tell(leg, "call.speak.started");
        var duration = TimeSpan.FromMilliseconds(Math.Clamp((text?.Length ?? 0) * 60, 1_000, 20_000));
        _carrier.Tell(leg, ends, details ?? new Dictionary<string, string> { ["status"] = "completed" }, duration, () => leg.Audio = leg.Audio == "speech" ? before : leg.Audio);
    }

    /// <summary>
    /// Ends the recording of a leg, if there is one.
    /// </summary>
    /// <param name="leg">The leg.</param>
    public void EndRecording(SimulatedLeg leg)
    {
        if (leg is not null && _recordings.Remove(leg.Id, out var recording))
        {
            _carrier.Tell(leg, "call.recording.saved", new Dictionary<string, string>
            {
                ["recording_id"] = recording,
                ["channels"] = "dual",
                ["recording_started_at"] = leg.CreatedUtc.ToString("O", CultureInfo.InvariantCulture),
            });
        }
    }

    private async Task<JsonObject> OpenConferenceAsync(JsonObject body)
    {
        var name = Read(body, "name");

        if (_conferences.Values.Any(item => item.Name == name && !item.HasEnded))
        {
            throw new CarrierRefusedException("There is a conference with this name.");
        }

        var conference = new TelnyxConference($"conference-{(_conferences.Count + 1).ToString(CultureInfo.InvariantCulture)}", name);
        await EnterAsync(conference, body);
        _conferences.Add(conference.Id, conference);

        return Data(Describe(conference));
    }

    private async Task EnterAsync(TelnyxConference conference, JsonObject body)
    {
        var legId = Read(body, "call_control_id");
        await _carrier.EnterAsync(legId, [.. conference.Participants.Except(conference.Held)]);
        var leg = _carrier.Find(legId);
        leg.EndsWithPeer = false;
        leg.ClientState = Decode(Read(body, "client_state")) ?? leg.ClientState;
        conference.Participants.Remove(legId);
        conference.Participants.Add(legId);

        if (body["end_conference_on_exit"]?.GetValue<bool>() == true)
        {
            conference.EndsWith.Add(legId);
        }

        _carrier.Tell(leg, "conference.participant.joined", new Dictionary<string, string> { ["conference_id"] = conference.Id });
    }

    private async Task<JsonObject> ActAsync(TelnyxConference conference, string action, JsonObject body)
    {
        switch (action)
        {
            case "join":
                await EnterAsync(conference, body);

                return Done();

            case "leave":
                var left = Read(body, "call_control_id");
                await _carrier.ParkAsync(left);
                await LeaveAsync(conference, left);

                return Done();

            case "hold" or "unhold":
                foreach (var legId in body["call_control_ids"]?.AsArray().Select(item => item.GetValue<string>()).ToArray() ?? [.. conference.Participants])
                {
                    if (action == "hold")
                    {
                        conference.Held.Add(legId);
                        await _carrier.ParkAsync(legId);
                        await _carrier.PlayAsync(legId, body.ContainsKey("audio_url") || body.ContainsKey("media_name") ? "music" : "hold");
                    }
                    else if (conference.Held.Remove(legId))
                    {
                        await _carrier.EnterAsync(legId, [.. conference.Participants.Except(conference.Held)]);
                    }
                }

                return Done();

            case "end":
                await EndAsync(conference);

                return Done();

            // Who hears a supervisor makes no difference to a leg.
            case "update":
                return Done();

            default:
                return null;
        }
    }

    /// <summary>
    /// Takes a leg that is over out of the conference it was in.
    /// </summary>
    /// <param name="legId">The leg.</param>
    public async Task LeaveAsync(string legId)
    {
        foreach (var conference in _conferences.Values.Where(item => !item.HasEnded && item.Participants.Contains(legId)).ToArray())
        {
            await LeaveAsync(conference, legId);
        }
    }

    private async Task LeaveAsync(TelnyxConference conference, string legId)
    {
        conference.Participants.Remove(legId);
        conference.Held.Remove(legId);

        if (_carrier.Find(legId) is { } leg)
        {
            _carrier.Tell(leg, "conference.participant.left", new Dictionary<string, string> { ["conference_id"] = conference.Id });
        }

        if (conference.EndsWith.Contains(legId))
        {
            await EndAsync(conference);
        }
        else if (conference.Participants.Count == 0)
        {
            conference.HasEnded = true;
        }
    }

    private async Task EndAsync(TelnyxConference conference)
    {
        conference.HasEnded = true;

        foreach (var legId in conference.Participants.ToArray())
        {
            if (_carrier.Find(legId) is { IsLive: true })
            {
                await _carrier.HangUpAsync(legId);
            }
        }

        conference.Participants.Clear();
    }

    private TelnyxConference GetConference(string id)
        => _conferences.TryGetValue(id, out var conference) && !conference.HasEnded
            ? conference
            : throw new CarrierRefusedException("The conference is over, or there never was one.");

    private JsonObject GetCall(string id)
        => _carrier.Find(id) is { } leg
            ? Data(Describe(leg))
            : throw new CarrierRefusedException("There is no such call.", CarrierRefusal.CallOver);

    private JsonObject ListCalls()
        => List([.. _carrier.Legs.Where(leg => leg.IsLive).Select(Describe)]);

    private JsonObject FindConferences(string query)
    {
        var name = QueryHelpers.ParseQuery(query).TryGetValue("filter[name]", out var value) ? value.ToString() : null;

        return List([.. _conferences.Values.Where(item => !item.HasEnded && (name is null || item.Name == name)).Select(Describe)]);
    }

    private static JsonObject ListParticipants(TelnyxConference conference)
        => List([.. conference.Participants.Select(id => new JsonObject
        {
            ["call_control_id"] = id,
            ["status"] = "joined",
            ["muted"] = false,
            ["on_hold"] = conference.Held.Contains(id),
        })]);

    private JsonObject CreateCredential()
    {
        var id = (++_credentials).ToString(CultureInfo.InvariantCulture);

        return Data(new JsonObject { ["id"] = $"credential-{id}", ["sip_username"] = $"simulated{id}", ["sip_password"] = "simulated" });
    }

    private static JsonObject Describe(SimulatedLeg leg)
        => new()
        {
            ["call_control_id"] = leg.Id,
            ["call_leg_id"] = $"{leg.Id}-leg",
            ["call_session_id"] = $"{leg.PeerId ?? leg.Id}-session",
            ["is_alive"] = leg.IsLive,
            ["call_duration"] = 0,
            ["client_state"] = leg.ClientState is null ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(leg.ClientState)),
        };

    private static JsonObject Describe(TelnyxConference conference)
        => new() { ["id"] = conference.Id, ["name"] = conference.Name, ["status"] = "in_progress" };

    private static string Read(JsonObject body, string name)
        => body[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    private static string Decode(string clientState)
        => string.IsNullOrEmpty(clientState) ? null : Encoding.UTF8.GetString(Convert.FromBase64String(clientState));

    private static JsonObject Done()
        => Data(new JsonObject { ["result"] = "ok" });

    private static JsonObject Data(JsonObject data)
        => new() { ["data"] = data };

    private static JsonObject List(params JsonObject[] items)
        => new() { ["data"] = new JsonArray([.. items]), ["meta"] = new JsonObject { ["total_pages"] = 1 } };

    private static HttpResponseMessage Refuse(HttpStatusCode status, string code, string detail)
        => Answer(status, new JsonObject { ["errors"] = new JsonArray(new JsonObject { ["code"] = code, ["title"] = detail, ["detail"] = detail }) });

    private static HttpResponseMessage Answer(HttpStatusCode status, JsonObject body)
        => new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}
