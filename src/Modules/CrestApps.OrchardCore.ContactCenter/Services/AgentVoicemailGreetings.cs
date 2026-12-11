using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// Sets or clears an agent's own voicemail greeting, as the My Voicemail Greeting page does: the audio is stored through
/// the voice media provisioning service (a master copy and the provider's copy), swapped in on the agent profile, and
/// the copies it replaces are released only once the save has committed. The page and the <c>setMyVoicemailGreeting</c>
/// AI tool both go through here.
/// </summary>
internal static class AgentVoicemailGreetings
{
    /// <summary>
    /// The largest greeting accepted: Telnyx Media Storage caps media at 20 MB, and a greeting is a few seconds of speech.
    /// </summary>
    public const long MaxGreetingBytes = 20L * 1024 * 1024;

    /// <summary>
    /// The audio content types a greeting can be.
    /// </summary>
    public static readonly string[] AllowedContentTypes =
    [
        "audio/mpeg",
        "audio/mp3",
        "audio/wav",
        "audio/x-wav",
        "audio/wave",
        "audio/webm",
        "audio/ogg",
    ];

    // Labels the provider's copy of the greeting by purpose so provider media storage stays identifiable.
    private const string GreetingMediaNamePrefix = "cc-vm-greeting";

    /// <summary>
    /// Stores the audio as the agent's greeting.
    /// </summary>
    /// <returns>The store result; the profile is only changed when it succeeded.</returns>
    public static async Task<VoiceMediaStoreResult> SaveAsync(
        IAgentProfileManager agentProfileManager,
        IVoiceMediaProvisioningService voiceMediaProvisioning,
        IVoiceMediaCopyRecorder copyRecorder,
        AgentProfile agent,
        Stream audio,
        string contentType,
        string format,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agent);

        var media = new VoiceMediaAsset();
        var result = await voiceMediaProvisioning.StoreAsync(media, audio, contentType, format, GreetingMediaNamePrefix, cancellationToken);

        if (!result.Succeeded)
        {
            return result;
        }

        // Swap in the new greeting. The copies it replaces are deleted only once this save has committed, and the new
        // copies are deleted instead when it has not: the profile is concurrency-checked and written constantly by
        // presence changes, so a save staged here can still fail at commit, and a master copy deleted before that is
        // gone for good. The provider's copy name follows the copy the active provider was just given, for readers of
        // that member.
        var replaced = CaptureGreetingCopies(voiceMediaProvisioning, agent, result.ProviderReference);

        agent.VoicemailGreetingMedia = media;
        agent.VoicemailGreetingMediaName = result.ProviderReference;
        agent.VoicemailGreetingMediaUrl = null;

        await agentProfileManager.UpdateAsync(agent, cancellationToken: cancellationToken);

        copyRecorder.ReleaseReplacedGreetingCopies(agent.ItemId, VoiceMediaAssetCopies.Snapshot(media), replaced);

        return result;
    }

    /// <summary>
    /// Removes the agent's recorded greeting, so callers hear the default one.
    /// </summary>
    public static async Task ClearAsync(
        IAgentProfileManager agentProfileManager,
        IVoiceMediaProvisioningService voiceMediaProvisioning,
        IVoiceMediaCopyRecorder copyRecorder,
        AgentProfile agent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agent);

        var removed = CaptureGreetingCopies(voiceMediaProvisioning, agent, keepReference: null);

        agent.VoicemailGreetingMedia = null;
        agent.VoicemailGreetingMediaName = null;
        agent.VoicemailGreetingMediaUrl = null;

        await agentProfileManager.UpdateAsync(agent, cancellationToken: cancellationToken);

        // Deleted once the removal has committed, for the same reason as above: a removal that fails at commit leaves
        // the profile referencing the greeting, which must then still exist.
        if (removed is not null)
        {
            copyRecorder.ReleaseReplacedGreetingCopies(agent.ItemId, saved: null, removed);
        }
    }

    // Every copy the agent's current greeting is held as: its master copy and provider copies, and the copy a
    // greeting recorded before master copies were kept left at the provider uploads go to. Null when there is none.
    private static VoiceMediaAsset CaptureGreetingCopies(IVoiceMediaProvisioningService voiceMediaProvisioning, AgentProfile agent, string keepReference)
    {
        var copies = agent.VoicemailGreetingMedia is null
            ? new VoiceMediaAsset()
            : VoiceMediaAssetCopies.Snapshot(agent.VoicemailGreetingMedia);

        var legacyName = agent.VoicemailGreetingMediaName;
        var activeProvider = voiceMediaProvisioning.ActiveProviderName;

        if (!string.IsNullOrWhiteSpace(legacyName) &&
            !string.Equals(legacyName, keepReference, StringComparison.Ordinal) &&
            !string.IsNullOrEmpty(activeProvider) &&
            !copies.ProviderReferences.ContainsValue(legacyName))
        {
            copies.ProviderReferences.TryAdd(activeProvider, legacyName);
        }

        return VoiceMediaAssetCopies.HasAnyCopy(copies) ? copies : null;
    }
}
