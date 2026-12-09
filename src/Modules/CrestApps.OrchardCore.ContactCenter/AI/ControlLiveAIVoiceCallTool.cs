using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Acts on a live AI voice call the supervisor oversees, as the Live Dashboard's AI calls panel does: ends the call, or
/// hands it to another AI profile, through <see cref="IAIVoiceCallSupervision"/>. It needs Intervene in calls and
/// Monitor contact center, and only calls of a campaign whose queue the caller supervises. Transferring the call to an
/// agent or a number is left to the dashboard (the owner's review of issue #1334 dropped it from the tools).
/// </summary>
internal sealed class ControlLiveAIVoiceCallTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "controlLiveAIVoiceCall";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "activityId": {
          "type": "string",
          "description": "The activity id of the live AI call, from listLiveAIVoiceCalls."
        },
        "action": {
          "type": "string",
          "enum": ["end", "switchProfile"],
          "description": "end hangs the call up. switchProfile hands the conversation to another AI profile, which carries on the call."
        },
        "aiProfileId": {
          "type": "string",
          "description": "For switchProfile: the AI profile that takes over the call."
        }
      },
      "required": ["activityId", "action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Ends a live AI voice call, or hands it to another AI profile that carries on the conversation. Only calls of campaigns whose queue the caller supervises. Ending a call cannot be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ContactCenterPermissions.InterveneInCalls;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var supervisorId = ContactCenterOperationsSupport.GetUserId(user);

        if (supervisorId is null || !await IsAuthorizedAsync(services, user, ContactCenterPermissions.MonitorContactCenter))
        {
            return NotAllowedMessage;
        }

        var reader = new CatalogToolArguments(arguments);
        var action = reader.GetString("action");

        if (action is not ("end" or "switchProfile"))
        {
            return "Nothing was done: action must be end or switchProfile. Transferring an AI call to an agent or a number is done on the Live Dashboard.";
        }

        var (target, error) = await LiveCallTargets.FindAICallAsync(services, user, supervisorId, reader.GetString("activityId"), cancellationToken);

        if (target is null)
        {
            return $"Nothing was done: {error}";
        }

        var supervision = services.GetServices<IAIVoiceCallSupervision>().FirstOrDefault();

        if (supervision is null)
        {
            return "Nothing was done: AI call supervision is not available on this site.";
        }

        AIVoiceCallActionResult result;
        string profileId = null;

        if (action == "end")
        {
            result = await supervision.EndAsync(target.Id, cancellationToken);
        }
        else
        {
            profileId = reader.GetString("aiProfileId");

            if (profileId is null || await services.GetRequiredService<IAIProfileManager>().FindByIdAsync(profileId, cancellationToken) is null)
            {
                return "Nothing was done: name an AI profile that exists in aiProfileId.";
            }

            if (string.Equals(target.Activity.AIProfileId, profileId, StringComparison.Ordinal))
            {
                return "Nothing was done: the call is already with that AI profile.";
            }

            result = await supervision.SwitchProfileAsync(target.Id, profileId, cancellationToken);
        }

        return Json(new
        {
            succeeded = result.Succeeded,
            activityId = target.Id,
            action,
            aiProfileId = profileId,
            message = result.Message,
        });
    }
}
