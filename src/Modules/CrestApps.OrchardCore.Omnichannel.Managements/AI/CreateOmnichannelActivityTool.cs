using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Schedules a manual outbound activity for a contact or lead, as the contact's Create Activity page does, or logs a
/// finished inbound one with its disposition, as the Log Inbound Activity page does. Both need Edit activity, and go
/// through <see cref="OmnichannelActivityCreationService"/>, the rules those pages apply.
/// </summary>
internal sealed class CreateOmnichannelActivityTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "createOmnichannelActivity";

    private const string _schedule = "schedule";
    private const string _logInbound = "logInbound";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    $$"""
    {
      "type": "object",
      "properties": {
        "contactContentItemId": {
          "type": "string",
          "description": "The content item ID of the published contact or lead the activity is for."
        },
        "mode": {
          "type": "string",
          "enum": ["schedule", "logInbound"],
          "description": "schedule (the default): a manual outbound activity to work later. logInbound: a call, text or e-mail that already happened, completed at once with its disposition."
        },
        "subjectContentType": {
          "type": "string",
          "description": "The subject content type: an outbound subject to schedule, an inbound one to log (see listSubjectFlows). The subject's flow sets the channel, address and campaign. Needed when more than one is configured."
        },
        "assignedTo": {
          "type": "string",
          "description": "For schedule: the user ID or user name of the person who works it. Defaults to the caller."
        },
        "scheduledAt": {
          "type": "string",
          "description": "For schedule: when it is due, in the user's time zone (ISO 8601, such as 2026-11-18T09:00). Defaults to now."
        },
        "instructions": {
          "type": "string",
          "description": "For schedule: instructions for whoever works it."
        },
        "urgencyLevel": {
          "type": "string",
          "enum": ["Normal", "VeryLow", "Low", "Medium", "High", "VeryHigh"],
          "description": "For schedule: the urgency. Defaults to Normal."
        },
        "dispositionId": {
          "type": "string",
          "description": "For logInbound: the outcome, one the subject offers (see listSubjectFlows). Its subject actions then run."
        },
        "notes": {
          "type": "string",
          "description": "For logInbound: notes about the outcome."
        },
        "followUps": {{ActivityArguments.FollowUpsSchema}}
      },
      "required": ["contactContentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Schedules a manual outbound activity for a contact or lead (subject, assignee, due time, instructions, urgency; the subject's flow sets the channel, address and campaign), or logs a finished inbound one with its disposition, whose subject actions then run.";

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

        if (caller is null ||
            !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, OmnichannelConstants.Permissions.EditActivity))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var mode = AIModuleTools.ReadString(arguments, "mode") ?? _schedule;

        if (!string.Equals(mode, _schedule, StringComparison.OrdinalIgnoreCase) && !string.Equals(mode, _logInbound, StringComparison.OrdinalIgnoreCase))
        {
            return "Nothing was created: mode must be schedule or logInbound.";
        }

        var contactId = AIModuleTools.ReadString(arguments, "contactContentItemId");

        if (contactId is null)
        {
            return "Nothing was created: give the contact's content item ID in contactContentItemId.";
        }

        var contact = await services.GetRequiredService<IContentManager>().GetAsync(contactId, VersionOptions.Published);

        if (contact is null || !contact.Has<OmnichannelContactPart>())
        {
            return $"Nothing was created: no published contact or lead has the ID '{contactId}'.";
        }

        var rules = services.GetRequiredService<OmnichannelActivityCreationService>();

        return string.Equals(mode, _logInbound, StringComparison.OrdinalIgnoreCase)
            ? await LogInboundAsync(services, arguments, rules, contact, caller, cancellationToken)
            : await ScheduleAsync(services, arguments, rules, contact, caller, cancellationToken);
    }

    private static async Task<object> ScheduleAsync(
        IServiceProvider services,
        AIFunctionArguments arguments,
        OmnichannelActivityCreationService rules,
        ContentItem contact,
        ClaimsPrincipal caller,
        CancellationToken cancellationToken)
    {
        if (!OmnichannelToolSupport.TryReadEnum<ActivityUrgencyLevel>(arguments, "urgencyLevel", out var urgencyLevel))
        {
            return $"Nothing was created: urgencyLevel must be one of {OmnichannelToolSupport.Names<ActivityUrgencyLevel>()}.";
        }

        var (validDate, scheduledUtc) = await OmnichannelToolSupport.TryReadLocalDateTimeAsync(services, arguments, "scheduledAt");

        if (!validDate)
        {
            return "Nothing was created: scheduledAt must be a date and time such as 2026-11-18T09:00.";
        }

        var assignedTo = AIModuleTools.ReadString(arguments, "assignedTo");
        string assigneeId;

        if (assignedTo is null)
        {
            assigneeId = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        }
        else
        {
            var assignee = await ActivityArguments.FindUserAsync(services, assignedTo);

            if (assignee is null)
            {
                return $"Nothing was created: no user has the ID or user name '{assignedTo}'.";
            }

            assigneeId = assignee.Value.Id;
        }

        var result = await rules.CreateScheduledAsync(
            contact,
            new ActivityScheduleFields
            {
                SubjectContentType = AIModuleTools.ReadString(arguments, "subjectContentType"),
                AssignedToUserId = assigneeId,
                ScheduledUtc = scheduledUtc ?? services.GetRequiredService<IClock>().UtcNow,
                Instructions = AIModuleTools.ReadString(arguments, "instructions"),
                UrgencyLevel = urgencyLevel ?? ActivityUrgencyLevel.Normal,
            },
            caller.FindFirstValue(ClaimTypes.NameIdentifier),
            caller.Identity?.Name,
            cancellationToken);

        if (!result.Succeeded)
        {
            return Refusal(result);
        }

        return AIModuleTools.Json(new
        {
            created = await ActivityToolSupport.DescribeAsync(services, result.Activity, new Dictionary<string, ContentItem> { [contact.ContentItemId] = contact }),
        });
    }

    private static async Task<object> LogInboundAsync(
        IServiceProvider services,
        AIFunctionArguments arguments,
        OmnichannelActivityCreationService rules,
        ContentItem contact,
        ClaimsPrincipal caller,
        CancellationToken cancellationToken)
    {
        var (error, dates, notes, calendar) = await ActivityArguments.ReadFollowUpsAsync(services, arguments);

        if (error is not null)
        {
            return $"Nothing was created: {error}";
        }

        var result = await rules.LogInboundAsync(contact, new InboundActivityRequest
        {
            SubjectContentType = AIModuleTools.ReadString(arguments, "subjectContentType"),
            DispositionId = AIModuleTools.ReadString(arguments, "dispositionId"),
            Notes = AIModuleTools.ReadString(arguments, "notes"),
            ActionScheduleDates = dates,
            ActionPreparationNotes = notes,
            ActionsToCalendar = calendar,
            ActorId = caller.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorUsername = caller.Identity?.Name,
            ActorDisplayName = await ActivityArguments.GetDisplayNameAsync(services, caller, cancellationToken),
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return Refusal(result);
        }

        var contacts = new Dictionary<string, ContentItem> { [contact.ContentItemId] = contact };
        var followUps = new List<object>();

        foreach (var followUp in result.FollowUps)
        {
            followUps.Add(await ActivityToolSupport.DescribeAsync(services, followUp, contacts));
        }

        return AIModuleTools.Json(new
        {
            logged = await ActivityToolSupport.DescribeAsync(services, result.Activity, contacts),
            followUpActivities = followUps,
        });
    }

    private static string Refusal(ActivityCreateResult result)
    {
        if (result.Refusal is not null)
        {
            // An inbound activity that was stored but not completed is still there, so say which one it is.
            return result.Activity is null
                ? $"Nothing was created: {result.Refusal.Value}"
                : $"{result.Refusal.Value} Its ID is '{result.Activity.ItemId}'.";
        }

        return "Nothing was created: " + string.Join(" ", result.Errors.Select(error => error.Message.Value).Distinct(StringComparer.Ordinal));
    }
}
