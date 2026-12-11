using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Changes one or many activities with a bulk action of the Manage Activities page (Manage activities), through
/// <see cref="ActivityBulkChangeService"/>, the rules that page applies: only activities a bulk action may change, never
/// one the dialer is dialing or an agent is on a call for. It also corrects a completed activity's disposition, as the
/// activity's Edit page does (Edit activity on the activity). Purging has its own tool.
/// </summary>
internal sealed class UpdateOmnichannelActivitiesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateOmnichannelActivities";

    /// <summary>
    /// The most activities one call changes.
    /// </summary>
    internal const int MaxActivities = 100;

    private const string _correctDisposition = "correctDisposition";

    private static readonly Dictionary<string, BulkActivityAction> _actions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["assign"] = BulkActivityAction.Assign,
        ["clearAssignment"] = BulkActivityAction.ClearAssignment,
        ["reschedule"] = BulkActivityAction.Reschedule,
        ["setInstructions"] = BulkActivityAction.SetInstructions,
        ["setUrgency"] = BulkActivityAction.SetUrgencyLevel,
        ["changeSubject"] = BulkActivityAction.ChangeSubject,
        ["changeCampaign"] = BulkActivityAction.ChangeCampaign,
        ["changeSource"] = BulkActivityAction.ChangeSource,
        ["changeDialerProfile"] = BulkActivityAction.ChangeDialerProfile,
    };

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "ids": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The IDs of the activities to change, from listOmnichannelActivities; at most 100."
        },
        "action": {
          "type": "string",
          "enum": ["assign", "clearAssignment", "reschedule", "setInstructions", "setUrgency", "changeSubject", "changeCampaign", "changeSource", "changeDialerProfile", "correctDisposition"],
          "description": "assign: to the users in assignTo, in turn. clearAssignment: back to the shared pool. reschedule: to scheduledAt. setInstructions, setUrgency. changeSubject: takes the subject flow's channel, address and campaign. changeCampaign: to campaignId, or to none when it is left out. changeSource: to source, optionally with interactionType and clearAssignment. changeDialerProfile: queues them for the dialer under dialerProfileId, optionally on campaignId. correctDisposition: a completed activity's disposition (and notes); its subject actions do not run again."
        },
        "assignTo": {
          "type": "array",
          "items": { "type": "string" },
          "description": "For assign: user IDs or user names."
        },
        "scheduledAt": {
          "type": "string",
          "description": "For reschedule: the new due time in the user's time zone (ISO 8601, such as 2026-11-18T09:00)."
        },
        "instructions": {
          "type": "string",
          "description": "For setInstructions: the new instructions; an empty text clears them."
        },
        "urgencyLevel": {
          "type": "string",
          "enum": ["Normal", "VeryLow", "Low", "Medium", "High", "VeryHigh"],
          "description": "For setUrgency."
        },
        "subjectContentType": {
          "type": "string",
          "description": "For changeSubject: a subject configured under Subject Flows (see listSubjectFlows)."
        },
        "campaignId": {
          "type": "string",
          "description": "For changeCampaign and changeDialerProfile: the campaign, from listRecords with the kind omnichannelCampaign."
        },
        "source": {
          "type": "string",
          "description": "For changeSource: a source that may be set by hand, such as Manual. Dialer sources are set with changeDialerProfile."
        },
        "interactionType": {
          "type": "string",
          "enum": ["Manual", "Automated"],
          "description": "For changeSource: the new interaction type, if it changes."
        },
        "clearAssignment": {
          "type": "boolean",
          "description": "For changeSource: also clear the current assignee."
        },
        "dialerProfileId": {
          "type": "string",
          "description": "For changeDialerProfile: the dialer profile, from listRecords with the kind dialerProfile."
        },
        "dispositionId": {
          "type": "string",
          "description": "For correctDisposition: the disposition the activity should have, one its subject offers."
        },
        "notes": {
          "type": "string",
          "description": "For correctDisposition: notes that replace the activity's notes. Leave out to keep them."
        }
      },
      "required": ["ids", "action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes one or many activities: assign or clear the assignment, reschedule, set the instructions or the urgency, change the subject, campaign, source or dialer profile, or correct a completed activity's disposition. Skips activities on a live call and says why any activity was left unchanged.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AIModuleTools.GetCaller(services);

        if (caller is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var actionName = AIModuleTools.ReadString(arguments, "action");
        var isCorrection = string.Equals(actionName, _correctDisposition, StringComparison.OrdinalIgnoreCase);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (isCorrection
            ? !await authorizationService.AuthorizeAsync(caller, OmnichannelConstants.Permissions.EditActivity)
            : !await authorizationService.AuthorizeAsync(caller, OmnichannelConstants.Permissions.ManageActivities))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!isCorrection && (actionName is null || !_actions.ContainsKey(actionName)))
        {
            return $"Nothing was changed: action must be one of {string.Join(", ", _actions.Keys)} or {_correctDisposition}. Purge activities with purgeOmnichannelActivities.";
        }

        var ids = OmnichannelToolSupport.ReadStrings(arguments, "ids") ?? [];

        if (ids.Length == 0)
        {
            return "Nothing was changed: give the activity IDs in ids.";
        }

        if (ids.Length > MaxActivities)
        {
            return $"Nothing was changed: give at most {MaxActivities} activity IDs at a time.";
        }

        return isCorrection
            ? await CorrectDispositionsAsync(services, arguments, caller, ids, cancellationToken)
            : await ApplyBulkActionAsync(services, arguments, caller, _actions[actionName], ids, cancellationToken);
    }

    private static async Task<object> ApplyBulkActionAsync(
        IServiceProvider services,
        AIFunctionArguments arguments,
        ClaimsPrincipal caller,
        BulkActivityAction action,
        string[] ids,
        CancellationToken cancellationToken)
    {
        var request = new ActivityBulkChangeRequest
        {
            Action = action,
            ActorId = caller.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorUsername = caller.Identity?.Name,
        };

        var refusal = await ReadValuesAsync(services, arguments, request);

        if (refusal is not null)
        {
            return $"Nothing was changed: {refusal}";
        }

        var bulkChanges = services.GetRequiredService<ActivityBulkChangeService>();

        request.Activities = await bulkChanges.LoadManageableAsync(ids, cancellationToken);

        var notChangeable = ids
            .Except(request.Activities.Select(activity => activity.ItemId), StringComparer.Ordinal)
            .ToArray();

        var result = await bulkChanges.ApplyAsync(request, cancellationToken);

        if (result.Refusal is not null && result.Processed == 0)
        {
            return AIModuleTools.Json(new
            {
                processed = 0,
                message = $"Nothing was changed: {result.Refusal.Value}",
                notChangeable,
                warnings = result.Warnings.Select(warning => warning.Value),
            });
        }

        return AIModuleTools.Json(new
        {
            action = AIModuleTools.ReadString(arguments, "action"),
            processed = result.Processed,
            leftOnLiveCall = result.LeftOnCall,
            notChangeable,
            warnings = result.Warnings.Select(warning => warning.Value),
            note = notChangeable.Length > 0
                ? "The activities in notChangeable were not found or were already worked to an end, so a bulk action cannot change them."
                : null,
        });
    }

    private static async Task<string> ReadValuesAsync(IServiceProvider services, AIFunctionArguments arguments, ActivityBulkChangeRequest request)
    {
        switch (request.Action)
        {
            case BulkActivityAction.Assign:
                var assignTo = OmnichannelToolSupport.ReadStrings(arguments, "assignTo") ?? [];

                if (assignTo.Length == 0)
                {
                    return "assign needs the users in assignTo.";
                }

                var userIds = new List<string>();

                foreach (var value in assignTo)
                {
                    var user = await ActivityArguments.FindUserAsync(services, value);

                    if (user is null)
                    {
                        return $"no user has the ID or user name '{value}'.";
                    }

                    userIds.Add(user.Value.Id);
                }

                request.AssignToUserIds = [.. userIds.Distinct(StringComparer.Ordinal)];
                break;

            case BulkActivityAction.Reschedule:
                var (validDate, scheduledUtc) = await OmnichannelToolSupport.TryReadLocalDateTimeAsync(services, arguments, "scheduledAt");

                if (!validDate || scheduledUtc is null)
                {
                    return "reschedule needs scheduledAt, a date and time such as 2026-11-18T09:00.";
                }

                request.ScheduledUtc = scheduledUtc;
                break;

            case BulkActivityAction.SetInstructions:
                if (!arguments.TryGetValue("instructions", out var instructions))
                {
                    return "setInstructions needs instructions.";
                }

                request.Instructions = AIModuleTools.ReadString(arguments, "instructions") ?? string.Empty;
                break;

            case BulkActivityAction.SetUrgencyLevel:
                if (!OmnichannelToolSupport.TryReadEnum<ActivityUrgencyLevel>(arguments, "urgencyLevel", out var urgencyLevel) || urgencyLevel is null)
                {
                    return $"setUrgency needs urgencyLevel, one of {OmnichannelToolSupport.Names<ActivityUrgencyLevel>()}.";
                }

                request.UrgencyLevel = urgencyLevel;
                break;

            case BulkActivityAction.ChangeSubject:
                request.SubjectContentType = AIModuleTools.ReadString(arguments, "subjectContentType");

                if (request.SubjectContentType is null ||
                    await services.GetRequiredService<ISubjectFlowSettingsService>().FindConfiguredFlowSettingsAsync(request.SubjectContentType) is null)
                {
                    return "changeSubject needs subjectContentType, a subject configured under Subject Flows (see listSubjectFlows).";
                }

                break;

            case BulkActivityAction.ChangeCampaign:
                request.CampaignId = AIModuleTools.ReadString(arguments, "campaignId");
                break;

            case BulkActivityAction.ChangeSource:
                request.NewSource = AIModuleTools.ReadString(arguments, "source");

                if (!OmnichannelToolSupport.TryReadEnum<ActivityInteractionType>(arguments, "interactionType", out var interactionType))
                {
                    return "interactionType must be Manual or Automated.";
                }

                if (!services.GetRequiredService<IOptions<ActivitySourceOptions>>().Value.TryGetManuallyAssignableSource(request.NewSource, out _))
                {
                    var sources = services.GetRequiredService<IOptions<ActivitySourceOptions>>().Value.Sources.Values
                        .Where(entry => entry.CanBeSetManually)
                        .Select(entry => entry.Source);

                    return $"changeSource needs source, one that may be set by hand: {string.Join(", ", sources)}.";
                }

                request.InteractionType = interactionType;
                request.ClearCurrentAssignment = arguments.TryGetValue("clearAssignment", out var clear) && IsTrue(clear);
                break;

            case BulkActivityAction.ChangeDialerProfile:
                request.DialerProfileId = AIModuleTools.ReadString(arguments, "dialerProfileId");
                request.CampaignId = AIModuleTools.ReadString(arguments, "campaignId");

                if (request.DialerProfileId is null)
                {
                    return "changeDialerProfile needs dialerProfileId.";
                }

                break;
        }

        return null;
    }

    private static async Task<object> CorrectDispositionsAsync(
        IServiceProvider services,
        AIFunctionArguments arguments,
        ClaimsPrincipal caller,
        string[] ids,
        CancellationToken cancellationToken)
    {
        var dispositionId = AIModuleTools.ReadString(arguments, "dispositionId");

        if (dispositionId is null)
        {
            return "Nothing was changed: correctDisposition needs dispositionId.";
        }

        var notes = arguments.ContainsKey("notes") ? AIModuleTools.ReadString(arguments, "notes") ?? string.Empty : null;
        var manager = services.GetRequiredService<IOmnichannelActivityManager>();
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var rules = services.GetRequiredService<OmnichannelActivityCreationService>();
        var corrected = new List<string>();
        var refused = new List<object>();

        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            var activity = await manager.FindByIdAsync(id, cancellationToken);

            if (activity is null)
            {
                refused.Add(new { id, reason = "No activity has this ID." });

                continue;
            }

            if (!await authorizationService.AuthorizeAsync(caller, OmnichannelConstants.Permissions.EditActivity, activity))
            {
                refused.Add(new { id, reason = AIToolCallerAuthorization.NotAllowedMessage });

                continue;
            }

            var error = await rules.CorrectDispositionAsync(activity, dispositionId, notes, cancellationToken);

            if (error is null)
            {
                corrected.Add(id);
            }
            else
            {
                refused.Add(new { id, reason = error.Value });
            }
        }

        return AIModuleTools.Json(new
        {
            action = _correctDisposition,
            processed = corrected.Count,
            corrected,
            refused,
            note = "The disposition's subject actions did not run again: follow-ups and do-not-contact flags from the first disposition stay as they are.",
        });
    }

    private static bool IsTrue(object value)
        => value switch
        {
            bool flag => flag,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.String } element => bool.TryParse(element.GetString(), out var parsed) && parsed,
            string text => bool.TryParse(text, out var parsed) && parsed,
            _ => false,
        };
}
