using System.Security.Claims;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.ContactCenter.Endpoints;

/// <summary>
/// Plays and deletes the voicemails in a signed-in user's soft-phone inbox.
/// </summary>
/// <remarks>
/// <para>
/// One ownership rule decides the list, playback and deletion: a voicemail is the signed-in user's when their own
/// soft-phone inbox holds it as a voicemail. The inbox is what the soft phone lists, so a user can play and delete
/// exactly the voicemails they can see, and never another user's, since every inbox row is read as the caller's own.
/// </para>
/// <para>
/// Which inbox a voicemail lands in is decided once, when the platform projects it: the recipient stamped when the
/// call was sent to voicemail (a direct call, or an agent pressing Voicemail), otherwise the agent the call was last
/// offered to (a queue voicemail reached on max wait after that agent's offer expired). These endpoints do not decide
/// it a second time. They used to, from the recipient stamp and the interaction's agent alone, and a queue voicemail
/// has neither: the soft phone listed it and every attempt to play or delete it was refused.
/// </para>
/// </remarks>
internal static partial class AgentWorkspaceEndpoints
{
    /// <summary>
    /// Streams a voicemail recording from the signed-in user's inbox. Every grant is routed through the
    /// recording-access governance service so it is authorized and written to the recording-access audit trail before
    /// any media is opened.
    /// </summary>
    internal static async Task<IResult> HandleVoicemailMediaAsync(
        string interactionId,
        IInteractionManager interactionManager,
        ITelephonyInteractionStore telephonyInteractionStore,
        HttpContext httpContext)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return ContactCenterApiResults.Unauthorized();
        }

        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(interactionId))
        {
            return ContactCenterApiResults.Forbidden();
        }

        // A voicemail that will not play returns 404 through several distinct branches; logging the specific reason
        // turns an otherwise silent "nothing happens" into a diagnosable cause (a missing recording, a governance
        // feature that is not enabled, media that has not finished ingesting, and so on).
        var logger = CreateVoicemailLogger(httpContext);

        var voicemail = await AgentInboxVoicemails.FindAsync(
            interactionId,
            userId,
            interactionManager,
            telephonyInteractionStore,
            httpContext.RequestAborted);

        if (voicemail.Access != VoicemailAccess.Owned)
        {
            LogVoicemailRefused(logger, interactionId, voicemail.Reason);

            return voicemail.Access == VoicemailAccess.NotOwned
                ? ContactCenterApiResults.Forbidden(voicemail.Reason)
                : TypedResults.NotFound();
        }

        var interaction = voicemail.Interaction;

        // The recording may not have finished ingesting yet (the caller just hung up, or the durable ingest job has
        // not run), or the caller hung up before anything was recorded. Treat that as "not available" rather than an
        // error.
        if (interaction is null ||
            string.IsNullOrEmpty(interaction.RecordingReference) ||
            AgentInboxVoicemails.GetStorageReference(interaction) is not { Length: > 0 } storageReference)
        {
            LogVoicemailRefused(logger, interactionId, "the voicemail carries no recording storage reference yet");

            return TypedResults.NotFound();
        }

        // Gate and audit the access. RecordAccessAsync writes the RecordingAccessed audit event and returns false
        // when there is no recording to access, so playback shares the same governance trail as any other recording.
        // The governance service and the media store are owned by the recording feature; when it is not enabled
        // there is nothing to play, so treat a missing service as "not available" rather than failing hard.
        var recordingAccessGovernanceService = httpContext.RequestServices.GetService<IRecordingAccessGovernanceService>();

        if (recordingAccessGovernanceService is null)
        {
            LogVoicemailRefused(logger, interactionId, "the recording governance service is not registered (the Recording Governance feature is not enabled)");

            return TypedResults.NotFound();
        }

        // Audited against the interaction that was resolved, not the identifier the soft phone asked with: the two
        // differ whenever the inbox row carries its own, and an audit trail keyed to a soft-phone row cannot be
        // followed back to the recording it is about.
        var granted = await recordingAccessGovernanceService.RecordAccessAsync(
            interaction.ItemId,
            ContactCenterActor.Agent(userId),
            "voicemail-playback",
            httpContext.RequestAborted);

        if (!granted)
        {
            LogVoicemailRefused(logger, interactionId, "recording access was not granted by governance");

            return TypedResults.NotFound();
        }

        var mediaStore = httpContext.RequestServices.GetService<IRecordingMediaStore>();

        if (mediaStore is null)
        {
            LogVoicemailRefused(logger, interactionId, "no recording media store is registered");

            return TypedResults.NotFound();
        }

        var stream = await mediaStore.OpenReadAsync(storageReference, httpContext.RequestAborted);

        if (stream is null)
        {
            LogVoicemailRefused(logger, interactionId, "the media store has no bytes for the recording storage reference");

            return TypedResults.NotFound();
        }

        // The store's stream seeks when the stored file does, so the player can seek with byte ranges.
        return Results.File(stream, "audio/mpeg", enableRangeProcessing: true);
    }

    /// <summary>
    /// Deletes a voicemail from the signed-in user's inbox, erasing its recording through recording governance.
    /// </summary>
    internal static async Task<IResult> HandleDeleteVoicemailAsync(
        string interactionId,
        IInteractionManager interactionManager,
        ITelephonyInteractionStore telephonyInteractionStore,
        IAntiforgery antiforgery,
        HttpContext httpContext)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return ContactCenterApiResults.Unauthorized();
        }

        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(interactionId))
        {
            return ContactCenterApiResults.Forbidden();
        }

        // Deleting a voicemail changes state, so it is a POST guarded by antiforgery, unlike the media GET.
        if (!await ContactCenterEndpointAntiforgery.ValidateRequestAsync(antiforgery, httpContext))
        {
            return TypedResults.BadRequest();
        }

        var logger = CreateVoicemailLogger(httpContext);

        var voicemail = await AgentInboxVoicemails.FindAsync(
            interactionId,
            userId,
            interactionManager,
            telephonyInteractionStore,
            httpContext.RequestAborted);

        if (voicemail.Access != VoicemailAccess.Owned)
        {
            LogVoicemailRefused(logger, interactionId, voicemail.Reason);

            return voicemail.Access == VoicemailAccess.NotOwned
                ? ContactCenterApiResults.Forbidden(voicemail.Reason)
                : ContactCenterApiResults.NotFound(voicemail.Reason);
        }

        var deleted = await AgentInboxVoicemails.DeleteAsync(voicemail, userId, httpContext.RequestServices, telephonyInteractionStore, httpContext.RequestAborted);

        if (!deleted)
        {
            LogVoicemailRefused(logger, interactionId, "the recording is under legal hold");

            return TypedResults.Problem(
                detail: "The voicemail is under legal hold and cannot be deleted.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Ok();
    }

    private static ILogger CreateVoicemailLogger(HttpContext httpContext)
    {
        return httpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("ContactCenterVoicemailMedia");
    }

    private static void LogVoicemailRefused(ILogger logger, string interactionId, string reason)
    {
        if (logger?.IsEnabled(LogLevel.Debug) == true)
        {
            logger.LogDebug("Voicemail {InteractionId} is unavailable: {Reason}.", interactionId.SanitizeLogValue(), reason);
        }
    }
}
