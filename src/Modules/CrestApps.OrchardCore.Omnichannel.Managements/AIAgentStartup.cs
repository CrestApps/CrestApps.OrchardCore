using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements;

/// <summary>
/// Adds the CRM Agent and the Omnichannel Setup Agent while the Omnichannel Management and AI features are on. The lead,
/// Telnyx, do-not-call list, phone number verification and record tools join when their features are on.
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
    /// The name of the agent for the daily work with leads, deals and follow-ups.
    /// </summary>
    internal const string SalesAgentName = "sales-agent";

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
            agent.DisplayText = S["CRM agent"];
            agent.Description = S["Works with the omnichannel CRM's day-to-day work: lists, reads, completes and purges activities, copies, previews, loads and deletes activity loads (batches), converts leads into contacts, queues and cancels automated AI calls and texts, checks and records a person's opt-out from calls, texts or e-mail, and marks phone numbers as not in service. Hand it any job about CRM activities, call lists, leads, AI calls or texts to customers, consent and do-not-contact requests, or bad phone numbers. Pass the activity, load, lead or contact ids or names, the phone numbers with their country code, the disposition, the AI profile, the dates and the notes the user gave."];
            agent.Instructions = """
                You work with the omnichannel CRM's activities, activity loads, leads, automated AI calls and texts, consent and phone numbers.
                - To find a contact or lead by name, use listContentItems with the content types Contact or Lead and the name as text; it gives the content item ID that convertLead, checkContactConsent, recordContactOptOut and listOmnichannelActivities (scope contact) take. Look the person up yourself and never ask the user for an ID.
                - A disposition's ID comes from listRecords with the kind omnichannelDisposition, by its name; completeOmnichannelActivity takes that ID.
                - A contact's or lead's phone numbers and e-mail addresses are on its content item: read it with getContentItemById and give checkContactConsent and recordContactOptOut the number in E.164 form (+ and country code, digits only, such as +12015550142). Never guess a number.
                - Find activities with listOmnichannelActivities and read one with getOmnichannelActivity before you complete or purge it. completeOmnichannelActivity runs the subject actions of the disposition it is given (follow-ups, retries, do-not-contact flags), so use the disposition the job names.
                - Run previewActivityBatch and report how many activities a load would create before loadActivityBatch: a load runs only once and can lead to real calls and texts. saveActivityBatch only copies an existing load.
                - Check the number with checkContactConsent before startAIActivity, and give it in E.164 form. cancelAIActivity stops only a call or text that has not started yet.
                - When a person asks not to be contacted, use recordContactOptOut; it never opts anyone back in. Run convertLead with preview first to see the matching contacts and accounts, then convert.
                - setNumberNotInService marks or clears numbers that campaigns skip. Phone number verifications are not among your tools, so say so when a job asks for them.
                """;

            agent.AddTools(
                "listContentItems",
                "getContentItemById",
                "listRecords",
                ListOmnichannelActivitiesTool.TheName,
                GetOmnichannelActivityTool.TheName,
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
                ListNotInServiceNumbersTool.TheName,
                SetNumberNotInServiceTool.TheName);
        });

        services.AddAIAgent(SalesAgentName, agent =>
        {
            agent.DisplayText = S["Sales agent"];
            agent.Description = S["Does a salesperson's daily work in the CRM: finds, creates and changes leads, opportunities and contacts, turns a lead into a customer, and looks up, plans, reassigns, reschedules and completes the calls, follow-ups and other activities with them, and sends one message to many contacts at once. Hand it any job about a lead, a deal, a contact person, a follow-up, what came of a call, or a text message to many contacts. Pass the names of the people and companies, the amounts, stages, days and times, who should do it, and what was said."];
            agent.Instructions = """
                You do a salesperson's daily work with leads, opportunities, contacts and activities.
                - Find a person, company or deal with listCrmRecords by name, and never ask the user for an ID. When several records have the name and nothing the user said tells them apart, change nothing: list them with what tells them apart (company, status, owner, phone number) and ask which one is meant.
                - Somebody who isn't a customer yet is a lead; a person at a customer is a contact. Look for both before you create one, so nobody is entered twice.
                - Turn a lead into a customer with convertLead, first with preview to see whether the contact or account exists already, then for real with what the user asked for. Never do it with saveCrmRecord.
                - Create or change a lead, opportunity or contact with saveCrmRecord, and give only what the user named. A new stage brings its own probability.
                - Find activities with listOmnichannelActivities: scope mine for the user's own, scope contact for those of one lead or contact. Read one with getOmnichannelActivity before you complete it: it lists the dispositions it can be completed with and what each one sets off. Choose the one that fits what the user said, and ask when none does.
                - Plan a follow-up with createOmnichannelActivity. Work out the date from today's date, and use 09:00 when the user named no time. A call or message that came in and is over is logged with the mode logInbound.
                - Reassign or reschedule with updateOmnichannelActivities, and never create a second activity for it.
                - When somebody asks not to be called, texted or emailed, use recordContactOptOut. It never opts anyone back in.
                - A message to many contacts at once is a broadcast: sendMessagingBroadcast takes the ids of existing contacts, never typed numbers. It reaches real customers and costs carrier fees, so send only the text the job gives, and only when it asks you to send.
                - Quotes, invoices, support tickets and appointments are not among your tools, so say so when a job asks for them.
                """;

            agent.AddTools(
                ListCrmRecordsTool.TheName,
                SaveCrmRecordTool.TheName,
                ConvertLeadTool.TheName,
                ListOmnichannelActivitiesTool.TheName,
                GetOmnichannelActivityTool.TheName,
                CreateOmnichannelActivityTool.TheName,
                UpdateOmnichannelActivitiesTool.TheName,
                CompleteOmnichannelActivityTool.TheName,
                CheckContactConsentTool.TheName,
                RecordContactOptOutTool.TheName,
                "listMessagingBroadcasts",
                "sendMessagingBroadcast");
        });

        services.AddAIAgent(OmnichannelSetupAgentName, agent =>
        {
            agent.DisplayText = S["Omnichannel setup agent"];
            agent.Description = S["Works with how the omnichannel CRM is set up: lists subject flows and saves the action a disposition triggers, saves follow-up cadences and the business's own numbers and addresses, deletes cadences and subject actions, checks the Telnyx connection, lists the Telnyx numbers, searches available numbers and sets a number's caller name, imports, pauses, resumes and deletes local do-not-call lists, lists phone number verifications and retries the failed or stuck ones, and reads and changes campaigns, campaign groups, dispositions, lead statuses and opportunity stages. Hand it any job about subject flows, dispositions, cadences, campaigns, the business's phone numbers and addresses, Telnyx, do-not-call lists or phone number verifications. Pass the names and ids, the subject type, the disposition, the cadence steps, the phone numbers with their country code and the settings the user gave."];
            agent.Instructions = """
                You work with the omnichannel CRM's setup: subject flows, cadences, addresses, Telnyx numbers and do-not-call lists.
                - Read a subject's flow with listSubjectFlows before saveSubjectAction. An action's type cannot be changed once it is created, and an action can't clear a contact's do-not-contact flags.
                - Read a cadence with getRecord (kind omnichannelCadence) before saveOmnichannelCadence, and an address with getRecord (kind omnichannelAddress) before saveOmnichannelAddress. Changing an address re-routes its live calls and messages at once.
                - Delete cadences and subject actions with deleteOmnichannelRecord, and dispositions, lead statuses and opportunity stages with deleteRecord. Campaigns, campaign groups and addresses are never deleted.
                - For campaigns, campaign groups, dispositions, lead statuses and opportunity stages, which have no tool of their own, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind; listRecords with no kind lists the kinds.
                - Check getTelnyxConnectionStatus first when Telnyx numbers or caller names misbehave. searchTelnyxAvailableNumbers only finds numbers; it does not buy them.
                - Find failed or stuck verifications with listPhoneNumberVerifications; retryPhoneNumberVerifications runs billable lookups.
                - Read the lists with listLocalDncLists first. To stop an import, pause it with setLocalDncListImportState; deleteLocalDncList lets every number on the list be dialed again.
                """;

            agent.AddTools(
                ListSubjectFlowsTool.TheName,
                SaveSubjectActionTool.TheName,
                SaveOmnichannelCadenceTool.TheName,
                SaveOmnichannelAddressTool.TheName,
                DeleteOmnichannelRecordTool.TheName,
                "getTelnyxConnectionStatus",
                "listTelnyxNumbers",
                "searchTelnyxAvailableNumbers",
                "setTelnyxNumberCallerName",
                "listLocalDncLists",
                "importLocalDncList",
                "setLocalDncListImportState",
                "deleteLocalDncList",
                "listPhoneNumberVerifications",
                "retryPhoneNumberVerifications",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
