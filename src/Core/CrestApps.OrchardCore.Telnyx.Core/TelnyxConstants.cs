namespace CrestApps.OrchardCore.Telnyx;

/// <summary>
/// Contains constant values used by the Telnyx telephony provider.
/// </summary>
public static class TelnyxConstants
{
    /// <summary>
    /// The technical name used to register and resolve the Telnyx provider.
    /// </summary>
    public const string ProviderTechnicalName = "Telnyx";

    /// <summary>
    /// The name of the browser media adapter the Telnyx soft phone registers against. Telnyx ships its own
    /// WebRTC SDK (window.TelnyxWebRTC), so the provider uses the dedicated Telnyx browser media adapter,
    /// which speaks Verto to Telnyx's tuned media gateway instead of driving a raw SIP.js session.
    /// </summary>
    public const string BrowserMediaAdapterName = "telnyx-webrtc";

    /// <summary>
    /// The name of the data protector used to protect the Telnyx API key.
    /// </summary>
    public const string ProtectorName = "Telnyx";

    /// <summary>
    /// The name of the data protector used to protect the Telnyx webhook Ed25519 public key.
    /// </summary>
    public const string WebhookProtectorName = "Telnyx.Webhook";

    /// <summary>
    /// The default Telnyx REST API base address.
    /// </summary>
    public const string DefaultApiBaseUrl = "https://api.telnyx.com/v2/";

    /// <summary>
    /// The egress-guarded HTTP client call recordings are downloaded with.
    /// </summary>
    public const string RecordingDownloadHttpClientName = "CrestApps.Telnyx.RecordingDownload";

    /// <summary>
    /// The default Telnyx SIP-over-WebSocket signaling endpoint used by the browser WebRTC soft phone. Telnyx
    /// serves SIP over WebSocket on port 7443 (the default 443 does not accept the upgrade and closes with
    /// code 1006), so the port is explicit here.
    /// </summary>
    public const string DefaultSipWebSocketUrl = "wss://sip.telnyx.com:7443";

    /// <summary>
    /// The default Telnyx SIP domain browser credentials register under.
    /// </summary>
    public const string DefaultSipDomain = "sip.telnyx.com";

    /// <summary>
    /// The default STUN server used for browser WebRTC ICE negotiation when no TURN is configured.
    /// </summary>
    public const string DefaultStunUrl = "stun:stun.telnyx.com:3478";

    /// <summary>
    /// The HTTP header carrying the Telnyx Ed25519 webhook signature (base64).
    /// </summary>
    public const string SignatureHeaderName = "telnyx-signature-ed25519";

    /// <summary>
    /// The HTTP header carrying the Telnyx webhook signing timestamp (Unix seconds).
    /// </summary>
    public const string TimestampHeaderName = "telnyx-timestamp";

    /// <summary>
    /// The relative path of the Telnyx call-event webhook endpoint exposed by this module.
    /// </summary>
    public const string WebhookPath = "api/telnyx/webhook/call";

    /// <summary>
    /// The error code of a dial that Telnyx didn't answer, so nobody knows whether the call was placed. A dial that Telnyx
    /// answered with a status that doesn't tell either, such as a 502, has no code.
    /// </summary>
    public const string UnansweredDialErrorCode = "dial_unanswered";

    /// <summary>
    /// The stable work-admission partition key that guards in-flight Telnyx Contact Center voice work so it can
    /// be quiesced and drained across shell reloads. It is not an Orchard feature: the Telnyx Contact Center
    /// voice adapter is now integration glue that activates whenever the Telnyx provider and Contact Center Voice
    /// are both enabled. The value is intentionally kept equal to the former feature identifier so partitioned
    /// leases and provider-command recovery survive the upgrade.
    /// </summary>
    public const string ContactCenterVoiceWorkPartition = "CrestApps.OrchardCore.Telnyx.ContactCenterVoice";

    /// <summary>
    /// The stable work-admission partition key that guards in-flight Telnyx Contact Center bidirectional media work
    /// so it can be quiesced and drained across shell reloads. Like the voice partition it is not an Orchard feature:
    /// the Telnyx media adapter is integration glue that activates whenever the Telnyx provider and Contact Center
    /// Voice Media are both enabled.
    /// </summary>
    public const string ContactCenterMediaWorkPartition = "CrestApps.OrchardCore.Telnyx.ContactCenterMedia";

    /// <summary>
    /// The relative path of the Telnyx media-streaming WebSocket endpoint exposed by this module. Telnyx dials this
    /// endpoint after a <c>streaming_start</c> command, so it must be reachable at the tenant's public base URL.
    /// </summary>
    public const string MediaStreamPath = "api/telnyx/media/stream";

    /// <summary>
    /// The media-session metadata key that overrides the public base URL used to build the Telnyx media-stream
    /// <c>stream_url</c>. When absent, the tenant site base URL is used.
    /// </summary>
    public const string MediaStreamPublicUrlMetadataKey = "mediaStreamPublicUrl";

    /// <summary>
    /// The SIP header a pre-dialed Contact Center agent leg carries the offer (reservation) identifier in, so the
    /// agent's browser can tie the incoming leg to the offer it is showing. The same value travels in the leg's
    /// <c>client_state</c>; the header is what a browser SDK that does not surface client state still sees.
    /// </summary>
    public const string OfferIdSipHeader = "X-Offer-Id";

    /// <summary>
    /// The SIP header the leg of an agent claimed for an answered over-dialed call carries the claim (reservation)
    /// identifier in. An agent's phone standing by for an over-dialing campaign answers a leg carrying it at once, without
    /// waiting to be told of the claim. Only the platform rings a soft phone, and only that leg carries the header.
    /// </summary>
    public const string StandbyReservationSipHeader = "X-CC-Reservation";

    /// <summary>
    /// The SIP header that names, next to <see cref="StandbyReservationSipHeader"/>, the user the claim was made for, so a
    /// phone answers the leg only when it is that user's.
    /// </summary>
    public const string StandbyAgentUserSipHeader = "X-CC-Agent-User";

    /// <summary>
    /// The SIP header on the leg a supervisor's own soft phone is rung on to listen to a call. Its value is the one-off
    /// token the phone was told to expect, so the phone answers that leg by itself and never another; the same token
    /// travels in the leg's <c>client_state</c> for an SDK that surfaces it.
    /// </summary>
    public const string MonitorLegSipHeader = "X-Monitor-Leg";

    /// <summary>
    /// Contains constants for Telnyx bidirectional media streaming over WebSockets, the equivalent of Asterisk ARI
    /// External Media used by the Contact Center voice-media provider boundary.
    /// </summary>
    public static class MediaStreaming
    {
        /// <summary>
        /// The Telnyx codec used for both the streamed call audio and the injected bidirectional audio. G.711 mu-law
        /// at 8 kHz matches the format the Contact Center voice-media session advertises.
        /// </summary>
        public const string Codec = "PCMU";

        /// <summary>
        /// The webhook Telnyx sends when a media stream broke and it could not reconnect it.
        /// </summary>
        public const string FailedEventType = "streaming.failed";

        /// <summary>
        /// The call track streamed to the WebSocket. The inbound track carries the audio arriving from the far end.
        /// </summary>
        public const string Track = "inbound_track";

        /// <summary>
        /// The bidirectional streaming mode. RTP mode delivers raw base64 codec payloads in both directions, which the
        /// session exchanges directly as <see cref="ContactCenter.Models.ContactCenterVoiceMediaFrame"/> data.
        /// </summary>
        public const string BidirectionalMode = "rtp";

        /// <summary>
        /// The call legs the injected bidirectional audio is played into. "self" plays it into the leg the stream is
        /// attached to, so audio written to the session is heard by the party on that call.
        /// </summary>
        public const string BidirectionalTargetLegs = "self";
    }

    /// <summary>
    /// What a phone menu is played and collected with. See the Telnyx Call Control reference for
    /// <c>gather_using_speak</c>, <c>gather_using_audio</c> and the <c>call.gather.ended</c> webhook.
    /// </summary>
    public static class Gather
    {
        /// <summary>
        /// The webhook Telnyx sends when a digit collection ends, carrying <c>digits</c> and <c>status</c>.
        /// </summary>
        public const string EndedEventType = "call.gather.ended";

        /// <summary>
        /// How long the caller has to press a key after the menu finishes. Telnyx waits a minute by default, which
        /// is a minute of silence for a caller who did not hear the options.
        /// </summary>
        public const int TimeoutMillis = 8000;
    }

    /// <summary>
    /// What the platform's spoken prompts (phone menus, the voicemail greeting, a queue's callback offer and its
    /// confirmation) are said in when the tenant has not chosen otherwise on the Telnyx settings page. Telnyx
    /// requires a <c>voice</c> on every <c>speak</c> and <c>gather_using_speak</c> and refuses the command without
    /// one, which the caller hears as silence.
    /// </summary>
    public static class Speech
    {
        /// <summary>
        /// The default text-to-speech voice.
        /// </summary>
        public const string DefaultVoice = "female";

        /// <summary>
        /// The default text-to-speech language.
        /// </summary>
        public const string DefaultLanguage = "en-US";
    }

    /// <summary>
    /// Contains constants for Telnyx call recording and its secure ingestion into the encrypted media store.
    /// </summary>
    public static class Recording
    {
        /// <summary>
        /// The Telnyx webhook event type raised once a recording has finished and is available to download.
        /// </summary>
        public const string SavedEventType = "call.recording.saved";

        /// <summary>
        /// How a call recording lays out its audio: each party on a channel of its own, so the agent's level and the
        /// customer's can be told apart when a call is reviewed. The call recordings player mixes the two back down,
        /// so a recording still sounds like the call. A voicemail has one speaker and stays single.
        /// </summary>
        public const string CallChannels = "dual";

        /// <summary>
        /// The <c>client_state</c> intent that marks a recording started for a Contact Center interaction, so the
        /// saved-recording webhook can be correlated back to the interaction that owns it.
        /// </summary>
        public const string ClientStateIntent = "cc-rec";

        /// <summary>
        /// The <c>client_state</c> intent set on the voicemail greeting (the <c>speak</c> or <c>playback_start</c>
        /// that plays "leave your message"). It is echoed on the greeting's <c>call.speak.ended</c> /
        /// <c>call.playback.ended</c> webhook, which is the signal to start the beep-and-record only after the
        /// greeting has finished playing, so the greeting is never captured inside the caller's message.
        /// </summary>
        public const string VoicemailGreetingClientStateIntent = "cc-vmg";

        /// <summary>
        /// The Telnyx webhook event type raised once a spoken (text-to-speech) prompt has finished playing.
        /// </summary>
        public const string SpeakEndedEventType = "call.speak.ended";

        /// <summary>
        /// The Telnyx webhook event type raised once an audio playback has finished playing.
        /// </summary>
        public const string PlaybackEndedEventType = "call.playback.ended";

        /// <summary>
        /// The recording format requested from Telnyx and used as the stored media format.
        /// </summary>
        public const string Format = "mp3";

        /// <summary>
        /// The maximum number of due ingest jobs processed per background sweep.
        /// </summary>
        public const int IngestBatchSize = 25;

        /// <summary>
        /// The maximum number of ingest attempts before a recording is dead-lettered.
        /// </summary>
        public const int IngestMaxAttempts = 10;

        /// <summary>
        /// The base back-off, in seconds, between failed ingest attempts (grows exponentially).
        /// </summary>
        public const int IngestBaseBackoffSeconds = 30;

        /// <summary>
        /// The upper bound, in minutes, on the exponential ingest back-off.
        /// </summary>
        public const int IngestMaxBackoffMinutes = 60;
    }

    /// <summary>
    /// The relative path of the Telnyx messaging (SMS/MMS) webhook endpoint exposed by the Telnyx SMS feature.
    /// It receives inbound messages and outbound delivery receipts, and is registered against a Telnyx
    /// messaging profile in the Telnyx portal.
    /// </summary>
    public const string SmsWebhookPath = "api/telnyx/webhook/sms";

    /// <summary>
    /// The appsettings/configuration section that supplies the Telnyx SMS provider's default (config-driven)
    /// credentials, mirroring OrchardCore's <c>OrchardCore_Sms_Twilio</c> convention.
    /// </summary>
    public const string SmsConfigurationSection = "OrchardCore_Sms_Telnyx";

    /// <summary>
    /// The data protector used to protect the Telnyx SMS API key stored in the UI settings.
    /// </summary>
    public const string SmsApiKeyProtectorName = "Telnyx.Sms.ApiKey";

    /// <summary>
    /// The data protector used to protect the Telnyx SMS webhook public key stored in the UI settings.
    /// </summary>
    public const string SmsWebhookProtectorName = "Telnyx.Sms.Webhook";

    /// <summary>
    /// The relative path (against the v2 API base) of the Telnyx Messaging API used to send outbound messages.
    /// </summary>
    public const string MessagesPath = "messages";

    /// <summary>
    /// Contains the Telnyx messaging (SMS/MMS) webhook event types.
    /// </summary>
    public static class SmsEvents
    {
        /// <summary>
        /// Raised when an inbound message is received.
        /// </summary>
        public const string MessageReceived = "message.received";

        /// <summary>
        /// Raised as an outbound message progresses toward the carrier.
        /// </summary>
        public const string MessageSent = "message.sent";

        /// <summary>
        /// Raised when an outbound message reaches a terminal delivery state.
        /// </summary>
        public const string MessageFinalized = "message.finalized";
    }

    /// <summary>
    /// Contains the feature identifiers exposed by the Telnyx module.
    /// </summary>
    public static class Feature
    {
        /// <summary>
        /// The identifier of the Telnyx provider feature.
        /// </summary>
        public const string Area = "CrestApps.OrchardCore.Telnyx";

        /// <summary>
        /// The identifier of the Telnyx SMS provider feature: the outbound SMS/MMS provider and the inbound
        /// and delivery-receipt messaging webhook.
        /// </summary>
        public const string Sms = "CrestApps.OrchardCore.Telnyx.Sms";

        /// <summary>
        /// The identifier of the Telnyx AI Voice Agent feature: an automated outbound voice agent that dials a
        /// contact, converses using Telnyx text-to-speech and transcription driven by an AI profile, and settles
        /// the omnichannel activity with a summary and disposition.
        /// </summary>
        public const string AiVoice = "CrestApps.OrchardCore.Telnyx.AiVoice";
    }
}
