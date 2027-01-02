using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Changes activities as their Edit page does: who does one that is still open, when, with which instructions, urgency and
/// subject; or the disposition and notes of one that is completed. Every other field stays as it is.
/// </summary>
internal sealed class UpdateOmnichannelActivitiesTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateOmnichannelActivities";

    /// <summary>
    /// The most activities one call changes.
    /// </summary>
    public const int MaxActivities = 50;

    private static readonly string[] _openFields = ["assignedTo", "scheduledAt", "instructions", "urgencyLevel", "subject"];
    private static readonly string[] _completedFields = ["disposition", "notes"];

    private static readonly JsonElement _schema = Schema(
        """
        {
          "type": "object",
          "properties": {
            "ids": {
              "type": "array",
              "items": { "type": "string" },
              "description": "The IDs of the activities to change, from listOmnichannelActivities; at most 50."
            },
            "assignedTo": {
              "type": "string",
              "description": "Who does them now, by name, user name or email address; 'me' for the signed-in user."
            },
            "scheduledAt": {
              "type": "string",
              "description": "When they are due now, in the user's time zone, such as 2026-11-18T09:00."
            },
            "instructions": {
              "type": "string",
              "description": "The new instructions. They replace the old ones, so include what has to stay."
            },
            "urgencyLevel": {
              "type": "string",
              "enum": ["Normal", "VeryLow", "Low", "Medium", "High", "VeryHigh"],
              "description": "The new urgency."
            },
            "subject": {
              "type": "string",
              "description": "Another subject, by its name or title. Its channel, campaign and way of working replace the activity's; an automated one contacts the customer by itself when the activity is due."
            },
            "disposition": {
              "type": "string",
              "description": "For completed activities only: the outcome it should have been completed with, by name or ID. What the disposition does is not done again. Complete an open activity with completeOmnichannelActivity instead."
            },
            "notes": {
              "type": "string",
              "description": "For completed activities only: notes that replace the ones it has."
            }
          },
          "required": ["ids"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes one or more activities: reassigns or reschedules open ones, or changes their instructions, urgency or subject; corrects the disposition or the notes of completed ones. Give only what changes. It says which activities were left as they are and why.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was changed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var changesOpen = _openFields.Any(name => AIModuleTools.ReadString(arguments, name) is not null);
        var changesCompleted = _completedFields.Any(name => AIModuleTools.ReadString(arguments, name) is not null);

        if (changesOpen == changesCompleted)
        {
            return Refuse(changesOpen
                ? "disposition and notes are for completed activities, and the other fields for open ones. Change them in two calls."
                : "say what to change.");
        }

        if (!AIModuleTools.TryReadStrings(arguments, "ids", out var ids) || ids.Count is 0 or > MaxActivities)
        {
            return Refuse($"give from 1 to {MaxActivities} activity IDs in ids.");
        }

        var changes = new ActivityScheduleFields();
        ActivityUrgencyLevel? urgency = null;

        if (changesOpen)
        {
            if (!OmnichannelToolSupport.TryReadEnum(arguments, "urgencyLevel", out urgency))
            {
                return Refuse($"urgencyLevel must be one of {OmnichannelToolSupport.Names<ActivityUrgencyLevel>()}.");
            }

            var (scheduled, scheduleProblem) = await ActivityToolArguments.ReadDueAsync(services, arguments, "scheduledAt");

            if (scheduleProblem is not null)
            {
                return Refuse(scheduleProblem);
            }

            if (AIModuleTools.ReadString(arguments, "assignedTo") is { } assignedTo)
            {
                var (assigneeId, assigneeProblem) = await ActivityToolArguments.FindAssigneeAsync(services, assignedTo, caller, cancellationToken);

                if (assigneeProblem is not null)
                {
                    return Refuse(assigneeProblem);
                }

                changes.AssignedToUserId = assigneeId;
            }

            changes.ScheduledUtc = scheduled;
            changes.Instructions = AIModuleTools.ReadString(arguments, "instructions");

            if (AIModuleTools.ReadString(arguments, "subject") is { } subject)
            {
                var (contentType, subjectProblem) = await ActivityToolArguments.FindSubjectAsync(services, subject, direction: null, cancellationToken);

                if (subjectProblem is not null)
                {
                    return Refuse(subjectProblem);
                }

                changes.SubjectContentType = contentType;
            }
        }

        return await UpdateAsync(services, arguments, ids, changesOpen ? changes : null, urgency, cancellationToken);
    }

    private static async Task<object> UpdateAsync(IServiceProvider services, AIFunctionArguments arguments, IReadOnlyList<string> ids, ActivityScheduleFields changes, ActivityUrgencyLevel? urgency, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IOmnichannelActivityManager>();
        var rules = services.GetRequiredService<OmnichannelActivityCreationService>();
        var activities = new List<OmnichannelActivity>();
        var changed = new List<OmnichannelActivity>();
        var left = new List<object>();

        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            if (await manager.FindByIdAsync(id, cancellationToken) is { } activity)
            {
                activities.Add(activity);
            }
            else
            {
                left.Add(new { id, reason = "It was not found." });
            }
        }

        if (changes is not null)
        {
            var all = activities.ToArray();

            await ActivityBulkRules.RemoveDialerWorkInFlightAsync(services.GetServices<IActivityDialerContributor>(), activities, cancellationToken);
            left.AddRange(all.Except(activities).Select(activity => new { id = activity.ItemId, reason = "It is being dialed or is on a call right now." }));
        }

        foreach (var activity in activities)
        {
            var reason = changes is null
                ? await CorrectAsync(services, rules, arguments, activity, cancellationToken)
                : await RescheduleAsync(rules, activity, changes, urgency, cancellationToken);

            if (reason is null)
            {
                changed.Add(activity);
            }
            else
            {
                left.Add(new { id = activity.ItemId, reason });
            }
        }

        var contacts = await ActivityToolSupport.GetContactsAsync(services, changed);
        var described = new List<object>();

        foreach (var activity in changed)
        {
            described.Add(await ActivityToolSupport.DescribeAsync(services, activity, contacts));
        }

        return AIModuleTools.Json(new
        {
            message = string.Concat(
                changed.Count switch
                {
                    0 => "Nothing was changed.",
                    1 => "1 activity was changed.",
                    _ => $"{changed.Count} activities were changed.",
                },
                left.Count > 0 ? $" {left.Count} left as they are: tell the user which and why." : null),
            changed = described,
            leftUnchanged = left,
        });
    }

    private static async Task<string> RescheduleAsync(OmnichannelActivityCreationService rules, OmnichannelActivity activity, ActivityScheduleFields changes, ActivityUrgencyLevel? urgency, CancellationToken cancellationToken)
    {
        if (activity.Status != ActivityStatus.NotStated)
        {
            return $"Its status is {activity.Status}, and only an activity that has not been started can be changed so.";
        }

        var errors = await rules.UpdateScheduledAsync(activity, new ActivityScheduleFields
        {
            SubjectContentType = changes.SubjectContentType ?? activity.SubjectContentType,
            AssignedToUserId = changes.AssignedToUserId ?? activity.AssignedToId,
            ScheduledUtc = changes.ScheduledUtc ?? activity.ScheduledUtc,
            Instructions = changes.Instructions ?? activity.Instructions,
            UrgencyLevel = urgency ?? activity.UrgencyLevel,
        }, cancellationToken);

        return errors.Count == 0 ? null : string.Join(" ", errors.Select(error => error.Message.Value));
    }

    private static async Task<string> CorrectAsync(IServiceProvider services, OmnichannelActivityCreationService rules, AIFunctionArguments arguments, OmnichannelActivity activity, CancellationToken cancellationToken)
    {
        if (activity.Status != ActivityStatus.Completed)
        {
            return "It isn't completed. Complete it with completeOmnichannelActivity instead.";
        }

        var (disposition, problem) = await ActivityToolArguments.FindDispositionAsync(services, activity, AIModuleTools.ReadString(arguments, "disposition"));

        return problem ?? (await rules.CorrectDispositionAsync(activity, disposition?.ItemId ?? activity.DispositionId, AIModuleTools.ReadString(arguments, "notes"), cancellationToken))?.Value;
    }
}
