using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// The voicemails of a signed-in user's own soft-phone inbox: finding one the user owns, and deleting it with its
/// recording. The voicemail endpoints and the <c>deleteMyVoicemail</c> AI tool use it, so one ownership rule decides
/// both: a voicemail is the user's when their own inbox holds it as a voicemail.
/// </summary>
internal static class AgentInboxVoicemails
{
    /// <summary>
    /// Finds a voicemail in the signed-in user's own soft-phone inbox, and the platform interaction behind it.
    /// </summary>
    /// <remarks>
    /// The soft phone addresses a voicemail by the identifier on its own inbox row. That is the platform interaction's
    /// identifier only when the platform created the row; a row the soft phone created itself carries a generated
    /// identifier, and the interaction is then found by the call the row was recorded on. The interaction's own
    /// identifier is accepted too, and resolves to the caller's row for the same call. Either way the row is read as
    /// the caller's own, so an identifier belonging to somebody else resolves to nothing.
    /// </remarks>
    public static async Task<InboxVoicemail> FindAsync(
        string requestedId,
        string userId,
        IInteractionManager interactionManager,
        ITelephonyInteractionStore telephonyInteractionStore,
        CancellationToken cancellationToken)
    {
        var inboxEntry = await telephonyInteractionStore.FindByInteractionIdAsync(userId, requestedId, cancellationToken);
        var interaction = await interactionManager.FindByIdAsync(requestedId, cancellationToken);

        if (inboxEntry is null)
        {
            if (interaction is null)
            {
                return new InboxVoicemail(VoicemailAccess.NotFound, "no voicemail with this identifier is in the user's inbox");
            }

            if (!string.IsNullOrEmpty(interaction.ProviderInteractionId))
            {
                inboxEntry = await telephonyInteractionStore.FindByCallIdAsync(userId, interaction.ProviderInteractionId, cancellationToken);
            }
        }
        else if (interaction is null && !string.IsNullOrEmpty(inboxEntry.CallId))
        {
            interaction = await interactionManager.FindByProviderInteractionIdAsync(inboxEntry.CallId, cancellationToken);
        }

        // Only a voicemail is reachable through these endpoints; a normal call recording is governed and surfaced
        // elsewhere, so they deliberately refuse to expose it.
        if (interaction is not null && !IsVoicemailInteraction(interaction))
        {
            return new InboxVoicemail(VoicemailAccess.NotFound, "the interaction is not a voicemail");
        }

        if (inboxEntry is null || !inboxEntry.IsVoicemail)
        {
            return interaction is null
                ? new InboxVoicemail(VoicemailAccess.NotFound, "no voicemail with this identifier is in the user's inbox")
                : new InboxVoicemail(VoicemailAccess.NotOwned, "the voicemail is not in the user's inbox");
        }

        return new InboxVoicemail(VoicemailAccess.Owned, null, inboxEntry, interaction);
    }

    /// <summary>
    /// Deletes a voicemail the user owns: its recording is erased through recording governance (which keeps one under
    /// legal hold), its media is deleted, and the row leaves the user's inbox.
    /// </summary>
    /// <param name="voicemail">The voicemail <see cref="FindAsync"/> found as owned.</param>
    /// <param name="userId">The user whose inbox holds it.</param>
    /// <param name="services">The services of the request.</param>
    /// <param name="telephonyInteractionStore">The soft-phone history store.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the recording is under legal hold and nothing was deleted.</returns>
    public static async Task<bool> DeleteAsync(
        InboxVoicemail voicemail,
        string userId,
        IServiceProvider services,
        ITelephonyInteractionStore telephonyInteractionStore,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(voicemail);

        var interaction = voicemail.Interaction;

        // Only a voicemail that recorded something has anything to erase. One the caller hung up on during the
        // greeting has no recording, and asking governance to erase it would only audit a refusal for a delete that
        // did what the user asked.
        if (interaction is not null && !string.IsNullOrEmpty(interaction.RecordingReference))
        {
            var governance = services.GetService<IRecordingAccessGovernanceService>();

            // Read before the erase, which clears the recording metadata from the interaction.
            var storageReference = GetStorageReference(interaction);

            if (governance is not null)
            {
                // Governance decides first, so a recording it must keep (a legal hold) is never destroyed by the media
                // deletion below. Erased by the resolved interaction's identifier, for the same reason the playback
                // audit uses it: an erase recorded against a soft-phone row would leave the recording's own tombstone
                // unwritten.
                var decision = await governance.EraseAsync(
                    interaction.ItemId,
                    ContactCenterActor.Agent(userId),
                    "voicemail-deleted",
                    cancellationToken);

                if (decision is { Erased: false, DenyReasonCode: ContactCenterConstants.RecordingErasureDenyReason.LegalHold })
                {
                    return false;
                }
            }

            // Delete the encrypted media too. The media store is owned by the Telephony recording feature; the
            // governance erase alone would not remove the bytes here because the media-deletion event handler lives in
            // the (separately enabled) full call-recording feature. Deleting media that is already gone is a no-op.
            if (storageReference is { Length: > 0 })
            {
                var mediaStore = services.GetService<IRecordingMediaStore>();

                if (mediaStore is not null)
                {
                    await mediaStore.DeleteAsync(storageReference, cancellationToken);
                }
            }
        }

        // Finally remove the voicemail from the user's inbox: the row the ownership check found, which is the one the
        // soft phone lists.
        await telephonyInteractionStore.DeleteAsync(voicemail.InboxEntry, cancellationToken);

        return true;
    }

    /// <summary>
    /// Gets where a voicemail's recording is stored.
    /// </summary>
    public static string GetStorageReference(Interaction interaction)
    {
        return interaction.TechnicalMetadata is not null &&
            interaction.TechnicalMetadata.TryGetValue(ContactCenterConstants.RecordingMetadata.StorageReference, out var value)
                ? value?.ToString()
                : null;
    }

    private static bool IsVoicemailInteraction(Interaction interaction)
    {
        return interaction.TechnicalMetadata is not null &&
            interaction.TechnicalMetadata.TryGetValue(ContactCenterConstants.Voicemail.ProjectionMetadataKey, out var value) &&
            (value is bool boolean ? boolean : bool.TryParse(value?.ToString(), out var parsed) && parsed);
    }
}

/// <summary>
/// Whether a user owns a voicemail of their inbox.
/// </summary>
internal enum VoicemailAccess
{
    Owned,
    NotFound,
    NotOwned,
}

/// <summary>
/// A voicemail of a user's inbox, and the platform interaction behind it.
/// </summary>
internal sealed record InboxVoicemail(
    VoicemailAccess Access,
    string Reason,
    TelephonyInteraction InboxEntry = null,
    Interaction Interaction = null);
