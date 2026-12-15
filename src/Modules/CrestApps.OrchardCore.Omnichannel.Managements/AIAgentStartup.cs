using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements;

/// <summary>
/// Adds the CRM Agent and the Omnichannel Setup Agent while the Omnichannel Management and AI features are on. The lead
/// and record tools join when their features are on. The Telnyx, do-not-call list, phone number verification and
/// not-in-service number tools are on the Phone Numbers Agent.
/// </summary>
[Feature(OmnichannelConstants.Features.Managements)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the CRM Agent.
    /// </summary>
    public const string CrmAgentName = "crm-agent";

    /// <summary>
    /// The name of the Omnichannel Setup Agent.
    /// </summary>
    public const string OmnichannelSetupAgentName = "omnichannel-setup-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(CrmAgentName, agent =>
        {
            agent.DisplayText = S["CRM Agent"];
            agent.Description = S["Works with the omnichannel CRM's day-to-day work: lists, finds and saves leads, opportunities and contacts with their editors' rules, lists, reads, schedules, logs, changes in bulk, completes and purges activities, corrects a completed activity's disposition, copies, previews, loads and deletes activity loads (batches), converts leads into contacts, queues and cancels automated AI calls and texts, sets an unloaded load's settings, and checks and records a person's opt-out from calls, texts or e-mail. Hand it any job about CRM leads, opportunities, contacts, activities, activity loads and call lists, AI calls or texts to customers, or consent and do-not-contact requests. Pass the record, activity, load or account ids or names, the phone numbers with their country code, the subject, disposition, assignee, dates and notes the user gave."];
            agent.Instructions = """
                You work with the omnichannel CRM: leads, opportunities, contacts, activities, activity loads, automated AI calls and texts, consent and phone numbers.
                - Find leads, opportunities and contacts by name with listCrmRecords (a phone number in any format finds a contact or lead). It gives the id the other tools take and the person's phone numbers and e-mail addresses: look the person up yourself, never ask the user for an id, and never guess a number. Change them with saveCrmRecord, which applies the lead and opportunity rules: a converted lead is not edited, and a stage change brings the stage's default probability.
                - Find activities with listOmnichannelActivities and read one with getOmnichannelActivity before you change, complete or purge it. completeOmnichannelActivity runs the subject actions of the disposition it is given (follow-ups, retries, do-not-contact flags), so use the disposition the job names; getOmnichannelActivity gives the ids of those the activity can take.
                - createOmnichannelActivity schedules an outbound activity, or logs a call, text or e-mail that already happened with its disposition. updateOmnichannelActivities changes many activities at once and skips those on a live call; its correctDisposition action fixes a completed activity's disposition without running the subject actions again.
                - saveActivityBatch copies a load or creates an empty one of a source; read a load with getRecord (kind activityBatch) and set its campaign, channel, subject, filters and assignees with saveRecord, which refuses a load that is no longer new. Run previewActivityBatch and report how many activities a load would create before loadActivityBatch: a load runs only once and can lead to real calls and texts.
                - Check the number with checkContactConsent before startAIActivity, and give it in E.164 form. cancelAIActivity stops only a call or text that has not started yet.
                - When a person asks not to be contacted, use recordContactOptOut; it never opts anyone back in. Run convertLead with preview first to see the matching contacts and accounts, then convert.
                """;

            agent.AddTools(
                ListCrmRecordsTool.TheName,
                SaveCrmRecordTool.TheName,
                ListOmnichannelActivitiesTool.TheName,
                GetOmnichannelActivityTool.TheName,
                CreateOmnichannelActivityTool.TheName,
                UpdateOmnichannelActivitiesTool.TheName,
                CompleteOmnichannelActivityTool.TheName,
                PurgeOmnichannelActivitiesTool.TheName,
                ListActivityBatchesTool.TheName,
                SaveActivityBatchTool.TheName,
                PreviewActivityBatchTool.TheName,
                LoadActivityBatchTool.TheName,
                DeleteActivityBatchTool.TheName,
                ConvertLeadTool.TheName,
                StartAIActivityTool.TheName,
                CancelAIActivityTool.TheName,
                CheckContactConsentTool.TheName,
                RecordContactOptOutTool.TheName,
                "getRecord",
                "saveRecord");
        });

        services.AddAIAgent(OmnichannelSetupAgentName, agent =>
        {
            agent.DisplayText = S["Omnichannel Setup Agent"];
            agent.Description = S["Works with how the omnichannel CRM is set up: lists subject flows, changes a subject's flow settings and saves the action a disposition triggers (with where its follow-up goes), saves follow-up cadences and the business's own numbers and addresses, deletes cadences, subject actions and addresses nothing uses, and reads and changes campaigns, campaign groups, dispositions, lead statuses and opportunity stages. Hand it any job about subject flows, dispositions, cadences, campaigns, or the business's phone numbers and addresses as omnichannel addresses. Pass the names and ids, the subject type, the disposition, the cadence steps, the phone numbers with their country code and the settings the user gave."];
            agent.Instructions = """
                You work with the omnichannel CRM's setup: subject flows, cadences, addresses, campaigns, dispositions, lead statuses and opportunity stages.
                - Read a subject's flow with listSubjectFlows before saveSubjectFlowSettings or saveSubjectAction. An action's type cannot be changed once it is created, and an action can't clear a contact's do-not-contact flags.
                - Read a cadence with getRecord (kind omnichannelCadence) before saveOmnichannelCadence, and an address with getRecord (kind omnichannelAddress) before saveOmnichannelAddress. Changing an address re-routes its live calls and messages at once.
                - Delete cadences and subject actions with deleteOmnichannelRecord, and dispositions, lead statuses and opportunity stages with deleteRecord. Delete an address with deleteOmnichannelAddress, which refuses while anything still uses it. Campaigns and campaign groups are never deleted.
                - For campaigns, campaign groups, dispositions, lead statuses and opportunity stages, which have no tool of their own, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind; listRecords with no kind lists the kinds.
                """;

            agent.AddTools(
                ListSubjectFlowsTool.TheName,
                SaveSubjectFlowSettingsTool.TheName,
                SaveSubjectActionTool.TheName,
                SaveOmnichannelCadenceTool.TheName,
                SaveOmnichannelAddressTool.TheName,
                DeleteOmnichannelAddressTool.TheName,
                DeleteOmnichannelRecordTool.TheName,
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
