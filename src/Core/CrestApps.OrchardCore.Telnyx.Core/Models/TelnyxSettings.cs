namespace CrestApps.OrchardCore.Telnyx.Models;

/// <summary>
/// Represents the Telnyx provider site settings. Telnyx authenticates every REST call with a single
/// tenant API key (there is no per-user OAuth), so the settings hold one credential set.
/// </summary>
public sealed class TelnyxSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether the Telnyx provider is enabled.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the protected Telnyx API key (v2). The value is stored encrypted using the data
    /// protection provider and is presented as a bearer token on every REST call.
    /// </summary>
    public string ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the API key. It wins over the protected value.
    /// </summary>
    public string ApiKeySecretName { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the Telnyx Call Control (Voice API) application used to place and
    /// control calls. It is the <c>connection_id</c> supplied to the calls API.
    /// </summary>
    public string ConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the optional Telnyx Credential (SIP) connection identifier that browser telephony
    /// credentials are issued against for the WebRTC soft phone. When empty, <see cref="ConnectionId"/> is
    /// used. A Credential Connection is required to mint SIP username/password credentials the browser
    /// registers with.
    /// </summary>
    public string SipConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the optional Telnyx outbound voice profile identifier applied to outbound calls when
    /// the connection does not already bind one.
    /// </summary>
    public string OutboundVoiceProfileId { get; set; }

    /// <summary>
    /// Gets or sets the browser SIP credential lifetime in minutes. Browser credentials are short-lived so a
    /// lost session cannot register indefinitely. Defaults to 180 (three hours): long enough that an ordinary
    /// call does not outlast its credential (renewal is deferred during a live call to avoid dropping media),
    /// short enough that an abandoned registration expires within the working day.
    /// </summary>
    public int CredentialLifetimeMinutes { get; set; } = 180;

    /// <summary>
    /// Gets or sets the default caller identifier (E.164) presented on outbound calls when no per-agent or
    /// per-request caller identifier is supplied.
    /// </summary>
    public string DefaultOutboundCallerId { get; set; }

    /// <summary>
    /// Gets or sets the protected Telnyx webhook Ed25519 public key (base64) taken from the Telnyx portal.
    /// The value is stored encrypted using the data protection provider and is used to verify the signature
    /// of every inbound webhook. Inbound webhooks are rejected when empty.
    /// </summary>
    public string WebhookPublicKey { get; set; }

    /// <summary>
    /// Gets or sets an optional internal override for the Telnyx REST API base address. When empty the
    /// default endpoint (<c>https://api.telnyx.com/v2/</c>) is used.
    /// </summary>
    public string ApiBaseUrl { get; set; }

    /// <summary>
    /// Gets or sets the SIP-over-WebSocket signaling URL browser soft phones register against. When empty
    /// the default (<c>wss://sip.telnyx.com:7443</c>) is used.
    /// </summary>
    public string SipWebSocketUrl { get; set; }

    /// <summary>
    /// Gets or sets the SIP domain browser credentials register under. When empty the default
    /// (<c>sip.telnyx.com</c>) is used.
    /// </summary>
    public string SipDomain { get; set; }

    /// <summary>
    /// Gets or sets the comma- or space-separated preferred WebRTC audio codecs advertised to the browser.
    /// </summary>
    public string WebRtcCodecs { get; set; }

    /// <summary>
    /// Gets or sets the Telnyx signaling region browser soft phones register on, as one of
    /// <see cref="Services.TelnyxSignalingRegions.All"/>. When empty Telnyx's own geo-routing chooses. Agents may
    /// override this for themselves in the soft phone.
    /// </summary>
    public string WebRtcRegion { get; set; }

    /// <summary>
    /// Gets or sets the comma- or space-separated STUN/TURN URLs advertised to the browser for ICE
    /// negotiation. When empty a default Telnyx STUN server is advertised.
    /// </summary>
    public string IceUrls { get; set; }

    /// <summary>
    /// Gets or sets the optional TURN username advertised alongside <see cref="IceUrls"/>.
    /// </summary>
    public string TurnUsername { get; set; }

    /// <summary>
    /// Gets or sets the optional protected TURN credential advertised alongside <see cref="IceUrls"/>.
    /// </summary>
    public string TurnCredential { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the TURN credential. It wins over the protected value.
    /// </summary>
    public string TurnCredentialSecretName { get; set; }

    /// <summary>
    /// Gets or sets the ICE transport policy advertised to the browser (for example <c>all</c> or
    /// <c>relay</c>).
    /// </summary>
    public string IceTransportPolicy { get; set; }

    /// <summary>
    /// Gets or sets an optional echo/loopback destination (a Telnyx number or SIP URI that echoes audio back)
    /// used by the diagnostics "Run audio test" action and the health canary to verify round-trip audio
    /// without a second person. When empty, the audio test is unavailable.
    /// </summary>
    public string EchoTestDestination { get; set; }

    /// <summary>
    /// Gets or sets what to do about a call this connection has up that the platform has no interaction
    /// for - one placed immediately before a restart, so no local record was ever written. Defaults to
    /// recording it and leaving it connected, because an orphan may still be a conversation that is
    /// working, and ending it is the more destructive of the two mistakes.
    /// </summary>
    public TelnyxOrphanedCallHandling OrphanedCallHandling { get; set; }

    /// <summary>
    /// Gets or sets how an automated call asks the provider whether a person or a machine answered it. Defaults
    /// to the provider's premium detection.
    /// </summary>
    public TelnyxAnsweringMachineDetection AnsweringMachineDetection { get; set; }

    /// <summary>
    /// Gets or sets the Telnyx noise suppression engine started on an agent's leg once it is connected, which cleans
    /// background sound such as colleagues talking nearby out of the call audio. Defaults to
    /// <see cref="TelnyxNoiseSuppressionEngine.Off"/>: Telnyx bills it for each direction it cleans.
    /// </summary>
    public TelnyxNoiseSuppressionEngine NoiseSuppressionEngine { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether noise suppression cleans the agent's voice, which is what the caller
    /// hears. Applies only when <see cref="NoiseSuppressionEngine"/> is set. Defaults to <see langword="true"/>.
    /// </summary>
    public bool NoiseSuppressionAgentVoice { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether noise suppression cleans the caller's voice, which is what the agent
    /// hears. Applies only when <see cref="NoiseSuppressionEngine"/> is set. Defaults to <see langword="false"/>.
    /// </summary>
    public bool NoiseSuppressionCallerVoice { get; set; }

    /// <summary>
    /// Gets or sets how hard the noise suppression engine works on each voice it cleans. Applies only when
    /// <see cref="NoiseSuppressionEngine"/> is set. Defaults to <see cref="TelnyxNoiseSuppressionStrength.Balanced"/>.
    /// </summary>
    public TelnyxNoiseSuppressionStrength NoiseSuppressionStrength { get; set; }

    /// <summary>
    /// Gets or sets the text-to-speech voice the platform's spoken prompts use: phone menus, the voicemail greeting,
    /// and a queue's callback offer. Either a legacy value (<c>female</c>, <c>male</c>) or a
    /// <c>Provider.Model.VoiceId</c> name such as <c>AWS.Polly.Joanna-Neural</c>. Empty uses
    /// <see cref="TelnyxConstants.Speech.DefaultVoice"/>.
    /// </summary>
    public string TtsVoice { get; set; }

    /// <summary>
    /// Gets or sets the language the platform's spoken prompts are said in, such as <c>en-US</c>. Empty uses
    /// <see cref="TelnyxConstants.Speech.DefaultLanguage"/>.
    /// </summary>
    public string TtsLanguage { get; set; }
}
