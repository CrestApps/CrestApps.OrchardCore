using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Schedules an activity for a contact or lead, as the contact's Create Activity page does, or logs a finished inbound
/// one with its disposition, as the Log Inbound Activity page does.
/// </summary>
internal sealed class CreateOmnichannelActivityTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "createOmnichannelActivity";

    private const string ScheduleMode = "schedule";
    private const string LogInboundMode = "logInbound";

    private static readonly JsonElement _schema = Schema(
        """
        {
          "type": "object",
          "properties": {
            "contactId": {
              "type": "string",
              "description": "The ID of the contact or lead the activity is for, from listCrmRecords."
            },
            "mode": {
              "type": "string",
              "enum": ["schedule", "logInbound"],
              "description": "schedule (the default): something to do later, such as a follow-up call. logInbound: a call, text or email the person already made to us, completed at once with its disposition."
            },
            "subject": {
              "type": "string",
              "description": "What kind of activity it is: the name of a subject set up on the site. Leave it out to use the only one; when there are several, the answer names them."
            },
            "assignedTo": {
              "type": "string",
              "description": "For schedule: who does it, by name, user name or email address. Leave it out for the signed-in user."
            },
            "scheduledAt": {
              "type": "string",
              "description": "For schedule: when it is due, in the user's time zone, such as 2026-11-18T09:00. Use 09:00 when the user named a day without a time. Required."
            },
            "instructions": {
              "type": "string",
              "description": "For schedule: what whoever does it has to know or do."
            },
            "urgencyLevel": {
              "type": "string",
              "enum": ["Normal", "VeryLow", "Low", "Medium", "High", "VeryHigh"],
              "description": "For schedule: the urgency. Normal when left out."
            },
            "disposition": {
              "type": "string",
              "description": "For logInbound: the outcome, by name or ID. It must be one the subject offers; what the subject does for it, such as a follow-up, then happens."
            },
            "notes": {
              "type": "string",
              "description": "For logInbound: what was said."
            }
          },
          "required": ["contactId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Schedules an activity (a follow-up call, task or message) for a contact or lead, or logs a finished inbound one with its disposition. An activity whose subject is automated contacts the customer by itself when it is due; the answer says so in interactionType.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was created";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var mode = AIModuleTools.ReadString(arguments, "mode") ?? ScheduleMode;
        var isInbound = string.Equals(mode, LogInboundMode, StringComparison.OrdinalIgnoreCase);

        if (!isInbound && !string.Equals(mode, ScheduleMode, StringComparison.OrdinalIgnoreCase))
        {
            return Refuse("mode must be schedule or logInbound.");
        }

        string[] others = isInbound ? ["assignedTo", "scheduledAt", "instructions", "urgencyLevel"] : ["disposition", "notes"];

        if (others.FirstOrDefault(name => AIModuleTools.ReadString(arguments, name) is not null) is { } other)
        {
            return Refuse($"{other} doesn't go with the mode {(isInbound ? LogInboundMode : ScheduleMode)}.");
        }

        var contact = await services.GetRequiredService<IContentManager>().GetAsync(AIModuleTools.ReadString(arguments, "contactId"), VersionOptions.Published);

        if (contact is null)
        {
            return Refuse("the contact or lead was not found.");
        }

        var (subject, problem) = await FindSubjectAsync(services, AIModuleTools.ReadString(arguments, "subject"), isInbound ? SubjectDirection.Inbound : SubjectDirection.Outbound, cancellationToken);

        if (problem is not null)
        {
            return Refuse(problem);
        }

        return isInbound
            ? await LogInboundAsync(services, arguments, contact, subject, caller, cancellationToken)
            : await ScheduleAsync(services, arguments, contact, subject, caller, cancellationToken);
    }

    // The subject's content type, by its name or its title. With none given, it is the only one.
    private static async Task<(string ContentType, string Problem)> FindSubjectAsync(IServiceProvider services, string reference, SubjectDirection direction, CancellationToken cancellationToken)
    {
        var subjects = await services.GetRequiredService<ISubjectFlowSettingsService>().GetConfiguredSubjectTypesAsync(direction, cancellationToken);

        // With none set up, the service says so.
        if (reference is null && subjects.Count <= 1)
        {
            return (subjects.Count == 0 ? null : subjects[0].Name, null);
        }

        var subject = reference is null
            ? null
            : subjects.FirstOrDefault(type => string.Equals(type.Name, reference, StringComparison.OrdinalIgnoreCase))
                ?? subjects.FirstOrDefault(type => string.Equals(type.DisplayName, reference, StringComparison.OrdinalIgnoreCase));

        return subject is null
            ? (null, $"{(reference is null ? "say which subject it is" : $"'{reference}' is not {(direction == SubjectDirection.Inbound ? "an inbound" : "an outbound")} subject")}. The subjects are: {Names(subjects)}.")
            : (subject.Name, null);
    }

    private static string Names(IReadOnlyList<ContentTypeDefinition> subjects)
        => subjects.Count == 0 ? "none" : string.Join(", ", subjects.Select(type => type.DisplayName == type.Name ? type.Name : $"{type.DisplayName} ({type.Name})"));

    private async Task<object> ScheduleAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem contact, string subject, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!OmnichannelToolSupport.TryReadEnum<ActivityUrgencyLevel>(arguments, "urgencyLevel", out var urgency))
        {
            return Refuse($"urgencyLevel must be one of {OmnichannelToolSupport.Names<ActivityUrgencyLevel>()}.");
        }

        var (scheduled, scheduleProblem) = await ActivityToolArguments.ReadDueAsync(services, arguments, "scheduledAt");

        if (scheduled is null)
        {
            return Refuse(scheduleProblem ?? "give the day and time it is due in scheduledAt.");
        }

        var (assigneeId, assigneeProblem) = await ActivityToolArguments.FindAssigneeAsync(services, AIModuleTools.ReadString(arguments, "assignedTo"), caller, cancellationToken);

        if (assigneeProblem is not null)
        {
            return Refuse(assigneeProblem);
        }

        var fields = new ActivityScheduleFields
        {
            SubjectContentType = subject,
            AssignedToUserId = assigneeId,
            ScheduledUtc = scheduled,
            Instructions = AIModuleTools.ReadString(arguments, "instructions"),
            UrgencyLevel = urgency ?? ActivityUrgencyLevel.Normal,
        };
        var result = await services.GetRequiredService<OmnichannelActivityCreationService>()
            .CreateScheduledAsync(contact, fields, UserIdOf(caller), caller.Identity?.Name, cancellationToken);

        return result.Succeeded
            ? AIModuleTools.Json(new { created = await ActivityToolSupport.DescribeAsync(services, result.Activity, ById(contact)) })
            : RefuseWith(result);
    }

    private async Task<object> LogInboundAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem contact, string subject, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (disposition, problem) = await ActivityToolArguments.FindDispositionAsync(services, new OmnichannelActivity { SubjectContentType = subject }, AIModuleTools.ReadString(arguments, "disposition"));

        if (problem is not null)
        {
            return Refuse(problem);
        }

        var result = await services.GetRequiredService<OmnichannelActivityCreationService>().LogInboundAsync(contact, new InboundActivityRequest
        {
            SubjectContentType = subject,
            DispositionId = disposition?.ItemId,
            Notes = AIModuleTools.ReadString(arguments, "notes"),
            ActorId = UserIdOf(caller),
            ActorUsername = caller.Identity?.Name,
            ActorDisplayName = await ActivityToolSupport.GetDisplayNameAsync(services, caller, cancellationToken),
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return RefuseWith(result);
        }

        var followUps = new List<object>();

        foreach (var followUp in result.FollowUps)
        {
            followUps.Add(await ActivityToolSupport.DescribeAsync(services, followUp, ById(contact)));
        }

        return AIModuleTools.Json(new
        {
            logged = await ActivityToolSupport.DescribeAsync(services, result.Activity, ById(contact)),
            disposition = disposition?.Name,
            followUpActivities = followUps,
        });
    }

    private static Dictionary<string, ContentItem> ById(ContentItem contact)
        => new(StringComparer.Ordinal) { [contact.ContentItemId] = contact };

    private string RefuseWith(ActivityCreateResult result)
    {
        if (result.Refusal is null)
        {
            return Refuse(string.Join(" ", result.Errors.Select(error => error.Message.Value).Distinct(StringComparer.Ordinal)));
        }

        // An inbound activity that was stored but not completed is still there, so say which one it is.
        return result.Activity is null
            ? Refuse(result.Refusal.Value)
            : $"{result.Refusal.Value} Its ID is '{result.Activity.ItemId}'.";
    }
}
