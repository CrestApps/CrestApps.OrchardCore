using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Deletes a voicemail from the signed-in user's own soft-phone inbox and erases its recording, as the soft phone's
/// Delete does, through <see cref="AgentInboxVoicemails"/>: only a voicemail the caller's own inbox holds, and never one
/// under legal hold.
/// </summary>
internal sealed class DeleteMyVoicemailTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteMyVoicemail";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "voicemailId": {
          "type": "string",
          "description": "The voicemail to delete, by its id from listMySoftPhoneHistory."
        }
      },
      "required": ["voicemailId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a voicemail from the calling user's own soft-phone inbox and erases its recording. Cannot be undone; a voicemail under legal hold is kept.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    /// <remarks>Only the caller's own inbox is reached, as the soft phone's Delete allows any signed-in user.</remarks>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = ContactCenterOperationsSupport.GetUserId(user);

        if (userId is null)
        {
            return NotAllowedMessage;
        }

        var voicemailId = new CatalogToolArguments(arguments).GetString("voicemailId");
        var store = services.GetService<ITelephonyInteractionStore>();

        if (voicemailId is null || store is null)
        {
            return "Nothing was deleted: give the voicemail's id from listMySoftPhoneHistory.";
        }

        var voicemail = await AgentInboxVoicemails.FindAsync(voicemailId, userId, services.GetRequiredService<IInteractionManager>(), store, cancellationToken);

        if (voicemail.Access != VoicemailAccess.Owned)
        {
            return $"Nothing was deleted: no voicemail in your inbox has the id '{voicemailId}'. Use listMySoftPhoneHistory to find it.";
        }

        if (!await AgentInboxVoicemails.DeleteAsync(voicemail, userId, services, store, cancellationToken))
        {
            return "Nothing was deleted: the voicemail is under legal hold and cannot be deleted.";
        }

        return Json(new
        {
            deleted = voicemailId,
            message = "The voicemail and its recording were deleted.",
        });
    }
}
