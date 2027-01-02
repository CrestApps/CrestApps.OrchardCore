using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Completes an activity with a disposition and notes, as the Complete page does: the disposition must be one the
/// activity's subject offers, and the activity disposition service then runs the subject's actions.
/// </summary>
public sealed class CompleteOmnichannelActivityTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "completeOmnichannelActivity";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The ID of the activity to complete, from listOmnichannelActivities."
        },
        "dispositionId": {
          "type": "string",
          "description": "The disposition, by name or ID. It must be one the activity's subject offers: getOmnichannelActivity lists them with what each one does. Required when the subject requires one."
        },
        "notes": {
          "type": "string",
          "description": "Notes about the outcome. They are added after any notes the activity already has."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Completes an activity with a disposition and notes. The disposition's subject actions then run (follow-up activity, retry, do-not-contact flags, lead conversion), so read the activity with getOmnichannelActivity first when unsure. The subject's own form fields are not filled; follow-up dates use the subject actions' defaults.";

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
        var id = AIModuleTools.ReadString(arguments, "id");

        if (id is null)
        {
            return "Nothing was completed: give the ID of the activity in id.";
        }

        var activity = await services.GetRequiredService<IOmnichannelActivityManager>().FindByIdAsync(id, cancellationToken);

        if (activity is null)
        {
            return $"Nothing was completed: no activity has the ID '{id}'. Call listOmnichannelActivities to find it.";
        }

        if (activity.Status is ActivityStatus.Completed or ActivityStatus.Cancelled or ActivityStatus.Purged)
        {
            return "Nothing was completed: this activity was already completed, so the disposition was not recorded.";
        }

        var (disposition, problem) = await ActivityToolArguments.FindDispositionAsync(services, activity, AIModuleTools.ReadString(arguments, "dispositionId"));

        if (problem is not null)
        {
            return $"Nothing was completed: {problem}";
        }

        // The signed-in caller, when there is one, is recorded as the person who completed the activity.
        var caller = AIModuleTools.GetCaller(services);
        var request = new ActivityDispositionRequest
        {
            Activity = activity,
            DispositionId = disposition?.ItemId,
            Notes = AIModuleTools.ReadString(arguments, "notes"),
            Source = ActivityDispositionSource.Agent,
            ActorId = caller?.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorDisplayName = caller is null ? null : await ActivityToolSupport.GetDisplayNameAsync(services, caller, cancellationToken),
        };
        var result = await services.GetRequiredService<IActivityDispositionService>().ApplyAsync(request, cancellationToken);

        if (!result.Succeeded)
        {
            return $"Nothing was completed: {result.ErrorMessage}";
        }

        // The follow-up activities the subject actions created, so the model can say what happens next.
        var followUps = new List<object>();

        foreach (var created in request.CreatedActivities?.Values ?? [])
        {
            if (created is not null)
            {
                followUps.Add(new
                {
                    id = created.ItemId,
                    subjectContentType = created.SubjectContentType,
                    scheduled = await AIModuleTools.ToLocalAsync(services.GetService<ILocalClock>(), created.ScheduledUtc),
                    assignedTo = created.AssignedToUsername,
                });
            }
        }

        return AIModuleTools.Json(new
        {
            completed = new
            {
                id = activity.ItemId,
                status = activity.Status.ToString(),
                disposition = disposition is null
                    ? null
                    : new
                    {
                        id = disposition.ItemId,
                        name = disposition.Name,
                    },
            },
            followUpActivities = followUps,
        });
    }
}
