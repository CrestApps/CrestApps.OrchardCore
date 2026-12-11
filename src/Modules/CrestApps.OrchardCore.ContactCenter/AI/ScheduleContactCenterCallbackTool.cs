using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.AI;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Schedules a callback to a number or a contact for a queue or an agent at a due time, through
/// <see cref="ICallbackService"/>, which the Schedule Callback workflow task and the AI hand-off use too: the callback
/// waits until it is due, then becomes a call activity of its queue or agent. It needs Manage dialer, and refuses a
/// number that opted out of calls up front (the dialer screens it again when it calls).
/// </summary>
internal sealed class ScheduleContactCenterCallbackTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "scheduleContactCenterCallback";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "phoneNumber": {
          "type": "string",
          "description": "The number to call back, with its country code, such as +17025550104."
        },
        "contactId": {
          "type": "string",
          "description": "The CRM contact the callback is for, by content item ID."
        },
        "queueId": {
          "type": "string",
          "description": "The queue that works the callback, by ID or name."
        },
        "campaignId": {
          "type": "string",
          "description": "The campaign the callback belongs to, from listRecords with the kind omnichannelCampaign."
        },
        "agentId": {
          "type": "string",
          "description": "The agent who calls back, by agent ID or user name. Leave out to let the queue offer it."
        },
        "dueAt": {
          "type": "string",
          "description": "When to call back, in the user's time zone (ISO 8601, such as 2026-11-18T14:30). Leave out for as soon as possible."
        },
        "notes": {
          "type": "string",
          "description": "What the agent should know before calling back."
        }
      },
      "required": ["phoneNumber"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Schedules a callback to a phone number or contact for a queue or an agent at a due time; when due, it becomes a call activity of that queue or agent. A number that opted out of calls is refused. It calls a real customer.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ContactCenterPermissions.ManageDialer;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var reader = new CatalogToolArguments(arguments);
        var phoneNumber = reader.GetString("phoneNumber");

        if (!services.GetRequiredService<IPhoneNumberService>().TryParse(phoneNumber, null, out var parsedNumber))
        {
            return "Nothing was scheduled: give the number to call back with its country code, such as +17025550104.";
        }

        phoneNumber = parsedNumber.Value;

        string contactType = null;
        var contactId = reader.GetString("contactId");

        if (contactId is not null)
        {
            var contact = await services.GetRequiredService<IContentManager>().GetAsync(contactId, VersionOptions.Latest);

            if (contact is null)
            {
                return $"Nothing was scheduled: no contact has the ID '{contactId}'.";
            }

            contactType = contact.ContentType;
        }

        string queueId = null;

        if (reader.GetString("queueId") is { } queueText)
        {
            var queue = await ContactCenterSetupLookups.FindAsync(services.GetRequiredService<IActivityQueueManager>(), queueText, record => record.Name, cancellationToken);

            if (queue is null)
            {
                return $"Nothing was scheduled: no queue has the ID or name '{queueText}'.";
            }

            queueId = queue.ItemId;
        }

        string agentId = null;

        if (reader.GetString("agentId") is { } agentText)
        {
            var agent = await LiveCallTargets.FindAgentAsync(services, agentText, cancellationToken);

            if (agent is null)
            {
                return $"Nothing was scheduled: no agent has the ID or user name '{agentText}'.";
            }

            agentId = agent.ItemId;
        }

        var campaignId = reader.GetString("campaignId");

        if (campaignId is not null && await services.GetRequiredService<ICatalog<OmnichannelCampaign>>().FindByIdAsync(campaignId, cancellationToken) is null)
        {
            return $"Nothing was scheduled: no campaign has the ID '{campaignId}'.";
        }

        if (queueId is null && agentId is null && campaignId is null)
        {
            return "Nothing was scheduled: give the queue, the campaign or the agent that calls back.";
        }

        DateTime dueUtc = default;

        if (reader.GetString("dueAt") is { } dueText)
        {
            if (!ContactCenterOperationsSupport.TryParseLocal(dueText, out var local, out var dateOnly) || dateOnly)
            {
                return "Nothing was scheduled: dueAt must be a date and time such as 2026-11-18T14:30.";
            }

            dueUtc = await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(local);

            if (dueUtc < services.GetRequiredService<IClock>().UtcNow.AddMinutes(-1))
            {
                return "Nothing was scheduled: dueAt is in the past.";
            }
        }

        // The dialer screens the call again when it places it; refusing now what is already known saves a callback
        // that would only be skipped, and says why at once.
        var consent = services.GetService<IConsentService>();

        if (consent is not null)
        {
            var status = await consent.GetAsync(new ConsentQuery
            {
                Channel = OmnichannelConstants.Channels.Phone,
                Address = phoneNumber,
                ContactId = contactId,
            }, cancellationToken);

            if (status.HasOptedOut)
            {
                return $"Nothing was scheduled: {phoneNumber} has asked not to be called, or is on a do-not-call list.";
            }
        }

        var callback = await services.GetRequiredService<ICallbackService>().ScheduleAsync(new CallbackRequest
        {
            Destination = phoneNumber,
            ContactContentItemId = contactId,
            ContactContentType = contactType,
            QueueId = queueId,
            CampaignId = campaignId,
            AgentId = agentId,
            ScheduledUtc = dueUtc,
            Notes = reader.GetString("notes"),
        }, cancellationToken);

        return Json(new
        {
            scheduled = new
            {
                id = callback.ItemId,
                to = callback.Destination,
                contactId = callback.ContactContentItemId,
                queueId = callback.QueueId,
                campaignId = callback.CampaignId,
                agentId = callback.AgentId,
                due = await ToLocalAsync(services.GetRequiredService<ILocalClock>(), callback.ScheduledUtc),
                status = callback.Status.ToString(),
            },
            note = "When it is due the callback becomes a call activity of its queue or agent; follow it with listCallbackRequests.",
        });
    }
}
