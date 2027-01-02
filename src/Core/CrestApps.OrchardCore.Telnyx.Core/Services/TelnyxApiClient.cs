using System.Net;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.Telephony;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// The one place that talks to the Telnyx API.
/// <para>
/// Four services each built their own <see cref="HttpClient"/>, set their own base address and bearer header, and
/// read the provider's answer their own way — four places to fix a bug, four chances to disagree about what a 429
/// means, and no retry anywhere, so a rate-limited command was a call that simply did not happen.
/// </para>
/// <para>
/// Commands return a result rather than throwing, because every caller is handling a live call: an exception on a
/// refused command abandons a customer mid-flow, while a result lets the caller fail deliberately and say why.
/// </para>
/// </summary>
public sealed partial class TelnyxApiClient
{
    private static readonly JsonSerializerOptions _serializerOptions = JsonSerializerOptions.Web;

    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<TelnyxOptions> _options;
    private readonly TelnyxApiRetryPolicy _retryPolicy;
    private readonly OutboundLegs _outboundLegs;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxApiClient"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client the commands are sent with.</param>
    /// <param name="options">The Telnyx settings, read again for every request.</param>
    /// <param name="retryPolicy">The policy that decides whether a failed command is repeated.</param>
    /// <param name="outboundLegs">Uses the permit of every leg that reaches a telephone number.</param>
    /// <param name="logger">The logger.</param>
    public TelnyxApiClient(
        HttpClient httpClient,
        IOptionsMonitor<TelnyxOptions> options,
        TelnyxApiRetryPolicy retryPolicy,
        OutboundLegs outboundLegs,
        ILogger<TelnyxApiClient> logger)
    {
        _httpClient = httpClient;
        _options = options;
        _retryPolicy = retryPolicy;
        _outboundLegs = outboundLegs;
        _logger = logger;
    }

    // The settings as they are now. Saving the Telnyx settings does not restart the tenant, and this client used to
    // read them once through IOptions, so a corrected API key was ignored: the rest of the provider saw the new
    // settings and called Telnyx, and this client kept sending the old key until the app restarted. Live, a key a
    // browser had autofilled with the admin's password went on being refused ("Could not find any usable
    // credentials") after the real key was saved.
    private TelnyxOptions CurrentOptions => _options.CurrentValue;

    /// <summary>
    /// Answers a ringing call. Answering an already-answered call is harmless, so this is retried.
    /// </summary>
    /// <param name="callControlId">The provider's identifier for the leg.</param>
    /// <param name="clientState">The opaque state echoed back on every event for the leg.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TelnyxApiResult> AnswerAsync(string callControlId, string clientState = null, CancellationToken cancellationToken = default)
        => PostActionAsync(callControlId, "answer", BuildClientStateBody(clientState), retryable: true, cancellationToken);

    /// <summary>
    /// Hangs a call up. Hanging up a call that has already ended is harmless, so this is retried.
    /// </summary>
    /// <param name="callControlId">The provider's identifier for the leg.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TelnyxApiResult> HangupAsync(string callControlId, CancellationToken cancellationToken = default)
        => PostActionAsync(callControlId, "hangup", new Dictionary<string, object>(), retryable: true, cancellationToken);

    /// <summary>
    /// Places a call.
    /// </summary>
    /// <remarks>
    /// Never retried. Placing a call is not idempotent, and a retry the provider had in fact accepted would dial
    /// the customer twice, which is a worse outcome than the command failing.
    /// </remarks>
    /// <param name="request">What to dial, and as whom.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxCallApiResult> OriginateAsync(TelnyxOriginateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Leg);

        var body = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["to"] = request.Leg.Endpoint,
            ["from"] = request.From,
            ["connection_id"] = request.ConnectionId,
        };

        if (!string.IsNullOrWhiteSpace(request.SipAuthUsername))
        {
            body["sip_auth_username"] = request.SipAuthUsername;
        }

        if (!string.IsNullOrWhiteSpace(request.ClientState))
        {
            body["client_state"] = EncodeClientState(request.ClientState);
        }

        if (request.TimeoutSeconds is > 0)
        {
            body["timeout_secs"] = request.TimeoutSeconds.Value;
        }

        foreach (var field in request.AdditionalFields)
        {
            if (string.Equals(field.Key, "to", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The number to call is the leg's, which carries its permit.", nameof(request));
            }

            body[field.Key] = field.Value;
        }

        if (await _outboundLegs.TryUseAsync(request.Leg, ConsentChannels.Phone, body["from"] as string, cancellationToken) is OutboundPermitProblem problem)
        {
            return new TelnyxCallApiResult
            {
                ErrorBody = $"The call wasn't placed: its outbound permit can't be used ({problem}).",
            };
        }

        var (result, json) = await SendAsync(HttpMethod.Post, "calls", body, retryable: false, cancellationToken);

        var callControlId = ReadDataString(json, "call_control_id");

        await _outboundLegs.ReportAsync(request.Leg, GetAttemptState(result), callControlId, cancellationToken);

        // The new leg's identifier, next to what was dialled. This is the server half of the join key between a
        // browser-side observation (which carries the provider's leg ids) and the leg the platform created.
        if (result.Succeeded && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Telnyx originated a leg to {To} from {From}: CallControlId={CallControlId}.",
                request.Leg.Endpoint,
                request.From,
                callControlId);
        }

        return new TelnyxCallApiResult
        {
            Succeeded = result.Succeeded,
            StatusCode = result.StatusCode,
            ErrorBody = result.ErrorBody,
            Unanswered = result.Unanswered,
            CallControlId = callControlId,
        };
    }

    /// <summary>
    /// Bridges two legs together.
    /// </summary>
    /// <param name="callControlId">The leg the bridge is issued against.</param>
    /// <param name="otherCallControlId">The leg to bridge it to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TelnyxApiResult> BridgeAsync(string callControlId, string otherCallControlId, CancellationToken cancellationToken = default)
        => PostActionAsync(
            callControlId,
            "bridge",
            new Dictionary<string, object>(StringComparer.Ordinal) { ["call_control_id"] = otherCallControlId },
            retryable: true,
            cancellationToken);

    /// <summary>
    /// Transfers a call to another destination.
    /// </summary>
    /// <remarks>
    /// Never retried, for the same reason as originating: a transfer the provider accepted and then failed to
    /// acknowledge would, on retry, move a customer twice.
    /// </remarks>
    /// <param name="callControlId">The leg to transfer.</param>
    /// <param name="leg">The leg to reach: a number with its permit, or the SIP address of somebody's own phone.</param>
    /// <param name="from">The caller identity to present, when it differs from the leg's.</param>
    /// <param name="clientState">The opaque state echoed back on every event for the leg.</param>
    /// <param name="targetLegClientState">The state echoed back on every event for the leg the transfer rings.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxApiResult> TransferAsync(
        string callControlId,
        OutboundLeg leg,
        string from = null,
        string clientState = null,
        string targetLegClientState = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(leg);

        var body = new Dictionary<string, object>(StringComparer.Ordinal) { ["to"] = leg.Endpoint };

        if (!string.IsNullOrWhiteSpace(from))
        {
            body["from"] = from;
        }

        if (!string.IsNullOrWhiteSpace(clientState))
        {
            body["client_state"] = EncodeClientState(clientState);
        }

        if (!string.IsNullOrWhiteSpace(targetLegClientState))
        {
            body["target_leg_client_state"] = EncodeClientState(targetLegClientState);
        }

        if (await _outboundLegs.TryUseAsync(leg, ConsentChannels.Phone, from, cancellationToken) is OutboundPermitProblem problem)
        {
            return new TelnyxApiResult
            {
                ErrorBody = $"The call wasn't transferred: its outbound permit can't be used ({problem}).",
            };
        }

        var result = await PostActionAsync(callControlId, "transfer", body, retryable: false, cancellationToken);

        await _outboundLegs.ReportAsync(leg, GetAttemptState(result), callControlId, cancellationToken);

        return result;
    }

    /// <summary>
    /// Asks the outbound rules again for a number that was decided before, such as the one an agent's phone is connected to
    /// once it answers.
    /// </summary>
    /// <param name="attemptKey">The attempt.</param>
    /// <param name="callerId">The number to show.</param>
    /// <param name="role">What the leg is for, an <see cref="OutboundLegRoles"/> value.</param>
    /// <param name="isRepeat">Whether the same leg is rung again within the attempt.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision, with the permit when the number may still be called.</returns>
    public Task<OutboundConfirmation> ConfirmLegAsync(
        string attemptKey,
        string callerId,
        string role = OutboundLegRoles.Destination,
        bool isRepeat = false,
        CancellationToken cancellationToken = default)
        => _outboundLegs.ConfirmAsync(attemptKey, callerId, role, isRepeat, cancellationToken);

    // A command Telnyx refused reached nobody. One it didn't answer may have.
    private static OutboundAttemptState GetAttemptState(TelnyxApiResult result)
        => result.Succeeded
            ? OutboundAttemptState.Accepted
            : result.Unanswered || (result.StatusCode is { } statusCode && TelephonyProviderResponse.IsAmbiguousStatusCode(statusCode)) ? OutboundAttemptState.Unknown : OutboundAttemptState.NotAccepted;

    /// <summary>
    /// Starts playing audio to the caller, such as hold music.
    /// </summary>
    /// <param name="callControlId">The leg to play on.</param>
    /// <param name="audio">The audio to play: a URL, or the name of a clip already stored on Telnyx.</param>
    /// <param name="loop">Whether to loop until stopped.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>
    /// Telnyx takes either an <c>audio_url</c> it can fetch or a <c>media_name</c> it already holds, and it
    /// rejects the request outright if the wrong one is used. Clips uploaded through the voice media catalog live
    /// in Telnyx's own storage and have no URL at all, so sending their name as a URL fails — silently, from the
    /// caller's point of view, because a refused playback simply produces no sound.
    /// </remarks>
    public Task<TelnyxApiResult> PlaybackAsync(
        string callControlId,
        string audio,
        bool loop = false,
        CancellationToken cancellationToken = default)
    {
        var isUrl = Uri.TryCreate(audio, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        var body = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [isUrl ? "audio_url" : "media_name"] = audio,
        };

        if (loop)
        {
            body["loop"] = "infinity";
        }

        return PostActionAsync(callControlId, "playback_start", body, retryable: false, cancellationToken);
    }

    /// <summary>
    /// Stops whatever is currently playing on the leg.
    /// </summary>
    /// <remarks>
    /// Hold music is started with an infinite loop, so it plays until this is called. Leaving it running meant a
    /// caller heard it over the agent who answered, and over the voicemail greeting that followed them out of the
    /// queue.
    /// </remarks>
    /// <param name="callControlId">The leg to stop playback on.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TelnyxApiResult> StopPlaybackAsync(string callControlId, CancellationToken cancellationToken = default)
        => PostActionAsync(
            callControlId,
            "playback_stop",
            new Dictionary<string, object>(StringComparer.Ordinal) { ["stop"] = "all" },
            retryable: false,
            cancellationToken);

    /// <summary>
    /// Starts recording a call.
    /// </summary>
    /// <param name="callControlId">The leg to record.</param>
    /// <param name="channels">Whether to record a single mixed channel or both separately.</param>
    /// <param name="clientState">The opaque state echoed back on every event for the leg.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TelnyxApiResult> RecordStartAsync(
        string callControlId,
        string channels = "dual",
        string clientState = null,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["format"] = "mp3",
            ["channels"] = channels,
        };

        if (!string.IsNullOrWhiteSpace(clientState))
        {
            body["client_state"] = EncodeClientState(clientState);
        }

        return PostActionAsync(callControlId, "record_start", body, retryable: false, cancellationToken);
    }

    /// <summary>
    /// Reads a call's current provider-side state.
    /// </summary>
    /// <param name="callControlId">The leg to read.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<(TelnyxApiResult Result, JsonElement? Data)> GetCallAsync(string callControlId, CancellationToken cancellationToken = default)
    {
        var (result, json) = await SendAsync(
            HttpMethod.Get,
            $"calls/{Uri.EscapeDataString(callControlId ?? string.Empty)}",
            body: null,
            retryable: true,
            cancellationToken);

        return (result, json);
    }

    /// <summary>
    /// Lists the calls the provider currently has up on a connection.
    /// </summary>
    /// <remarks>
    /// This is the only way to see a call the platform lost track of - one placed just before the process died,
    /// so no interaction was ever written for it. Reconciliation from local records can never find those,
    /// because there is no local record to start from.
    /// </remarks>
    /// <param name="connectionId">The Telnyx connection whose calls to list.</param>
    /// <param name="pageToken">The cursor from a previous page, when continuing a listing.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxActiveCallListResult> ListActiveCallsAsync(
        string connectionId,
        string pageToken = null,
        CancellationToken cancellationToken = default)
    {
        var path = $"connections/{Uri.EscapeDataString(connectionId ?? string.Empty)}/active_calls";

        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            path += $"?page[after]={Uri.EscapeDataString(pageToken)}";
        }

        var (result, json) = await SendAsync(HttpMethod.Get, path, body: null, retryable: true, cancellationToken);

        var calls = new List<TelnyxActiveCall>();
        string nextPageToken = null;

        if (json is JsonElement root && root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in data.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Object ||
                        !element.TryGetProperty("call_control_id", out var id) ||
                        id.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    calls.Add(new TelnyxActiveCall
                    {
                        CallControlId = id.GetString(),
                        ClientState = element.TryGetProperty("client_state", out var state) && state.ValueKind == JsonValueKind.String
                            ? state.GetString()
                            : null,
                        DurationSeconds = element.TryGetProperty("call_duration", out var duration) && duration.ValueKind == JsonValueKind.Number
                            ? duration.GetInt32()
                            : 0,
                    });
                }
            }

            if (root.TryGetProperty("meta", out var meta) && meta.ValueKind == JsonValueKind.Object &&
                meta.TryGetProperty("next_page_token", out var next) && next.ValueKind == JsonValueKind.String)
            {
                nextPageToken = next.GetString();
            }
        }

        return new TelnyxActiveCallListResult
        {
            Succeeded = result.Succeeded,
            StatusCode = result.StatusCode,
            ErrorBody = result.ErrorBody,
            Unanswered = result.Unanswered,
            Calls = calls,
            NextPageToken = nextPageToken,
        };
    }

    /// <summary>
    /// Creates a conference, or reports the conflict when one of that name already exists.
    /// </summary>
    /// <param name="name">The deterministic conference name.</param>
    /// <param name="callControlId">The leg the conference is created around.</param>
    /// <param name="commandId">The caller's idempotency key, which Telnyx uses to collapse a repeated command.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxConferenceApiResult> CreateConferenceAsync(
        string name,
        string callControlId,
        string commandId = null,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = name,
            ["call_control_id"] = callControlId,
        };

        if (!string.IsNullOrWhiteSpace(commandId))
        {
            body["command_id"] = commandId;
        }

        var (result, json) = await SendAsync(HttpMethod.Post, "conferences", body, retryable: false, cancellationToken);

        return new TelnyxConferenceApiResult
        {
            Succeeded = result.Succeeded,
            StatusCode = result.StatusCode,
            ErrorBody = result.ErrorBody,
            Unanswered = result.Unanswered,
            ConferenceId = ReadDataString(json, "id"),
        };
    }

    /// <summary>
    /// Finds an existing conference by its name.
    /// </summary>
    /// <param name="name">The deterministic conference name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxConferenceApiResult> FindConferenceByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        var (result, json) = await SendAsync(
            HttpMethod.Get,
            $"conferences?filter[name]={Uri.EscapeDataString(name ?? string.Empty)}",
            body: null,
            retryable: true,
            cancellationToken);

        return new TelnyxConferenceApiResult
        {
            Succeeded = result.Succeeded,
            StatusCode = result.StatusCode,
            ErrorBody = result.ErrorBody,
            Unanswered = result.Unanswered,
            ConferenceId = ReadFirstArrayItemString(json, "id"),
        };
    }

    /// <summary>
    /// Joins a leg to a conference.
    /// </summary>
    /// <param name="conferenceId">The conference.</param>
    /// <param name="callControlId">The leg to join.</param>
    /// <param name="endConferenceOnExit">Whether the conference ends when this leg leaves.</param>
    /// <param name="commandId">The caller's idempotency key.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxApiResult> JoinConferenceAsync(
        string conferenceId,
        string callControlId,
        bool endConferenceOnExit = false,
        string commandId = null,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["call_control_id"] = callControlId,
        };

        if (endConferenceOnExit)
        {
            body["end_conference_on_exit"] = true;
        }

        if (!string.IsNullOrWhiteSpace(commandId))
        {
            body["command_id"] = commandId;
        }

        var (result, _) = await SendAsync(
            HttpMethod.Post,
            $"conferences/{Uri.EscapeDataString(conferenceId ?? string.Empty)}/actions/join",
            body,
            retryable: false,
            cancellationToken);

        return result;
    }

    /// <summary>
    /// Mints a browser SIP credential.
    /// </summary>
    /// <param name="connectionId">The Telnyx credential connection to mint against.</param>
    /// <param name="name">A name identifying the holder.</param>
    /// <param name="expiresUtc">When the credential should stop working, so an abandoned tab cannot hold one open forever.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxCredentialApiResult> CreateCredentialAsync(
        string connectionId,
        string name,
        DateTime? expiresUtc = null,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["connection_id"] = connectionId,
            ["name"] = name,
        };

        if (expiresUtc is not null)
        {
            body["expires_at"] = expiresUtc.Value.ToString("O");
        }

        var (result, json) = await SendAsync(HttpMethod.Post, "telephony_credentials", body, retryable: false, cancellationToken);

        return new TelnyxCredentialApiResult
        {
            Succeeded = result.Succeeded,
            StatusCode = result.StatusCode,
            ErrorBody = result.ErrorBody,
            Unanswered = result.Unanswered,
            CredentialId = ReadDataString(json, "id"),
            SipUsername = ReadDataString(json, "sip_username"),
            SipPassword = ReadDataString(json, "sip_password"),
        };
    }

    /// <summary>
    /// Revokes a browser SIP credential.
    /// </summary>
    /// <remarks>
    /// A credential the provider has already forgotten is reported as success. Revocation runs on sign-out and on
    /// a cap eviction, both of which can race a credential that already expired provider-side; treating that 404
    /// as failure would leave a local record nobody can ever clean up.
    /// </remarks>
    /// <param name="credentialId">The credential to revoke.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<TelnyxApiResult> DeleteCredentialAsync(string credentialId, CancellationToken cancellationToken = default)
    {
        var (result, _) = await SendAsync(
            HttpMethod.Delete,
            $"telephony_credentials/{Uri.EscapeDataString(credentialId ?? string.Empty)}",
            body: null,
            retryable: true,
            cancellationToken);

        return result.StatusCode == HttpStatusCode.NotFound
            ? TelnyxApiResult.Success(HttpStatusCode.NotFound)
            : result;
    }

    /// <summary>
    /// Posts an arbitrary call action, for the commands that have no named method here yet.
    /// </summary>
    /// <remarks>
    /// Never retried: this cannot know whether the caller's action is safe to repeat, and assuming it is would
    /// eventually repeat one that is not.
    /// </remarks>
    /// <param name="callControlId">The leg to act on.</param>
    /// <param name="action">The Telnyx action name.</param>
    /// <param name="body">The action body.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task<TelnyxApiResult> PostCallActionAsync(
        string callControlId,
        string action,
        IDictionary<string, object> body,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(action, "transfer", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"A transfer reaches a number, so it needs a leg: use {nameof(TransferAsync)}.", nameof(action));
        }

        return PostActionAsync(callControlId, action, body ?? new Dictionary<string, object>(StringComparer.Ordinal), retryable: false, cancellationToken);
    }

    private Task<TelnyxApiResult> PostActionAsync(
        string callControlId,
        string action,
        IDictionary<string, object> body,
        bool retryable,
        CancellationToken cancellationToken)
        => SendAsync(
                HttpMethod.Post,
                $"calls/{Uri.EscapeDataString(callControlId ?? string.Empty)}/actions/{action}",
                body,
                retryable,
                cancellationToken)
            .ContinueWith(task => task.Result.Result, cancellationToken, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private static string ReadDataString(JsonElement? json, string propertyName)
    {
        if (json is null ||
            !json.Value.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty(propertyName, out var value) ||
            value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static string ReadFirstArrayItemString(JsonElement? json, string propertyName)
    {
        if (json is null ||
            !json.Value.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in data.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty(propertyName, out var value) &&
                value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static Dictionary<string, object> BuildClientStateBody(string clientState)
    {
        var body = new Dictionary<string, object>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(clientState))
        {
            body["client_state"] = EncodeClientState(clientState);
        }

        return body;
    }

    private static string EncodeClientState(string clientState)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(clientState));
}
