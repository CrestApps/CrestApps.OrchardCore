using CrestApps.OrchardCore.Telnyx.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Telnyx.ViewModels;

/// <summary>
/// Edit view model for the Telnyx provider settings tab on the telephony settings screen.
/// </summary>
public class TelnyxSettingsViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether the Telnyx provider is enabled.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the Telnyx API key. Left blank on load; enter a value only to replace the stored key.
    /// </summary>
    public SecretInputViewModel ApiKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an API key is already stored.
    /// </summary>
    public bool HasApiKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the tenant is connected to Telnyx (the connection ids have
    /// been provisioned). The connect fields and status drive whether the UI shows the "Connect" or the
    /// "Connected" experience.
    /// </summary>
    public bool IsConnected { get; set; }

    /// <summary>
    /// Gets or sets the resolved Telnyx Call Control connection id (managed by Connect; shown read-only).
    /// </summary>
    public string ConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the resolved Telnyx Credential (SIP) connection id (managed by Connect; shown read-only).
    /// </summary>
    public string SipConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the resolved outbound voice profile id (managed by Connect; shown read-only).
    /// </summary>
    public string OutboundVoiceProfileId { get; set; }

    /// <summary>
    /// Gets or sets the default outbound caller id.
    /// </summary>
    public string DefaultOutboundCallerId { get; set; }

    /// <summary>
    /// Gets or sets the numbers used for calls, offered as the default caller ID.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CallerIdOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the Telnyx webhook Ed25519 public key. Left blank on load; enter a value only to
    /// replace the stored key.
    /// </summary>
    public string WebhookPublicKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a webhook public key is already stored.
    /// </summary>
    public bool HasWebhookPublicKey { get; set; }

    /// <summary>
    /// Gets or sets the browser SIP credential lifetime in minutes.
    /// </summary>
    public int CredentialLifetimeMinutes { get; set; } = 180;

    /// <summary>
    /// Gets or sets the SIP-over-WebSocket signaling URL.
    /// </summary>
    public string SipWebSocketUrl { get; set; }

    /// <summary>
    /// Gets or sets the SIP domain.
    /// </summary>
    public string SipDomain { get; set; }

    /// <summary>
    /// Gets or sets the preferred WebRTC audio codecs.
    /// </summary>
    public string WebRtcCodecs { get; set; }

    /// <summary>
    /// Gets or sets the signaling region browser soft phones register on. Empty leaves the choice to Telnyx.
    /// </summary>
    public string WebRtcRegion { get; set; }

    /// <summary>
    /// Gets or sets the STUN/TURN ICE URLs.
    /// </summary>
    public string IceUrls { get; set; }

    /// <summary>
    /// Gets or sets the TURN username.
    /// </summary>
    public string TurnUsername { get; set; }

    /// <summary>
    /// Gets or sets the TURN credential. Left blank on load; enter a value only to replace the stored one.
    /// </summary>
    public SecretInputViewModel TurnCredential { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a TURN credential is already stored.
    /// </summary>
    public bool HasTurnCredential { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the stored TURN credential, or the reference to the secret that holds it.
    /// </summary>
    public bool RemoveTurnCredential { get; set; }

    /// <summary>
    /// Gets or sets the ICE transport policy.
    /// </summary>
    public string IceTransportPolicy { get; set; }

    /// <summary>
    /// Gets or sets the optional echo/loopback destination used by the soft phone's audio test and canary.
    /// </summary>
    public string EchoTestDestination { get; set; }

    /// <summary>
    /// Gets or sets what to do about a live call this platform has no interaction for.
    /// </summary>
    public TelnyxOrphanedCallHandling OrphanedCallHandling { get; set; }

    /// <summary>
    /// Gets or sets how an automated call asks the provider whether a person or a machine answered it.
    /// </summary>
    public TelnyxAnsweringMachineDetection AnsweringMachineDetection { get; set; }

    /// <summary>
    /// Gets or sets the name of the noise suppression engine started on an agent's calls. Kept as text so a value the
    /// platform does not know reads as off rather than failing the save.
    /// </summary>
    public string NoiseSuppressionEngine { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether noise suppression cleans the agent's voice, which is what the caller hears.
    /// </summary>
    public bool NoiseSuppressionAgentVoice { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether noise suppression cleans the caller's voice, which is what the agent hears.
    /// </summary>
    public bool NoiseSuppressionCallerVoice { get; set; }

    /// <summary>
    /// Gets or sets the name of how hard noise suppression works on each voice. Kept as text so a value the platform
    /// does not know reads as balanced rather than failing the save.
    /// </summary>
    public string NoiseSuppressionStrength { get; set; }

    /// <summary>
    /// Gets or sets the text-to-speech voice spoken prompts use.
    /// </summary>
    public string TtsVoice { get; set; }

    /// <summary>
    /// Gets or sets the language spoken prompts are said in.
    /// </summary>
    public string TtsLanguage { get; set; }

    /// <summary>
    /// Gets or sets the optional REST API base address override.
    /// </summary>
    public string ApiBaseUrl { get; set; }

    /// <summary>
    /// Gets or sets the read-only webhook endpoint path administrators register in the Telnyx portal.
    /// </summary>
    public string WebhookPath { get; set; }
}
