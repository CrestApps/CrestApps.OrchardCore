using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.ContactCenter.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Adds the Contact Center Setup Agent, the Contact Center Supervisor Agent, the Contact Center Records Agent and the
/// Contact Center Workspace Agent while the Contact Center and AI features are on. Each tool joins its agent when the
/// feature that registers it is on, such as Work Distribution, Supervision, Dialer, Call Recording, Inbound Voice,
/// Messaging Workspace, the soft phone or the CRM.
/// </summary>
[Feature(ContactCenterConstants.Feature.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the Contact Center Setup Agent.
    /// </summary>
    public const string SetupAgentName = "contact-center-setup-agent";

    /// <summary>
    /// The name of the Contact Center Supervisor Agent.
    /// </summary>
    public const string SupervisorAgentName = "contact-center-supervisor-agent";

    /// <summary>
    /// The name of the Contact Center Records Agent.
    /// </summary>
    public const string RecordsAgentName = "contact-center-records-agent";

    /// <summary>
    /// The name of the Contact Center Workspace Agent.
    /// </summary>
    public const string WorkspaceAgentName = "contact-center-workspace-agent";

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
        services.AddAIAgent(SetupAgentName, agent =>
        {
            agent.DisplayText = S["Contact Center Setup Agent"];
            agent.Description = S["Works with how the contact center is set up: creates and changes queues, inbound entry points with their phone menus (routed to a queue, an agent or an AI agent), and business-hours calendars, tells whether a calendar is open, lists agents and changes the queues, campaigns and skills an agent may work, sets which agents dial out from one of the business's numbers, lists, saves and re-syncs voice media clips such as greetings, prompts and hold audio, deletes queues, entry points, calendars and clips, checks or rebuilds the interval statistics, and reads and changes the contact center settings, such as the approved external transfer destinations. It also reads and changes queue groups, agent state reason codes and dialer profiles. Hand it any job about contact center queues, IVR phone menus, AI agents answering calls or messages, opening hours and holidays, agent skills and queue access, outbound lines, external transfer numbers, greetings and prompts, or statistics that look wrong. Pass the names and ids, the phone numbers, the hours and time zone, the skills, the AI profile, the audio file's media library path and the dates the user gave."];
            agent.Instructions = """
                You work with the contact center's setup: queues, entry points, business hours, agents, outbound lines, voice media, settings and interval statistics.
                - Read a queue, entry point or calendar with getRecord (kind contactCenterQueue, contactCenterEntryPoint or businessHoursCalendar) before saveContactCenterQueue, saveContactCenterEntryPoint or saveBusinessHoursSchedule. Changes reach live routing at once, and a list or phone menu you give replaces the whole one. An entry point answered by an AI agent takes targetType AIAgent and the AI profile's id.
                - Find the agent with listContactCenterAgents before saveContactCenterAgent. The lists you give replace the agent's whole lists, so include the queues, campaigns and skills to keep. setOutboundLineAgents replaces the agents of a number's outbound line; an agent can be on one line only.
                - Find a clip id with listVoiceMedia for a phone menu or queue treatment. saveVoiceMedia takes an audio file already in the media library; run resyncVoiceMedia when a prompt does not play.
                - deleteContactCenterRecord keeps a queue or calendar that routing still uses unless deleteEvenIfUsed is true; set it only when the job says so.
                - The approved external transfer destinations, recording, default addresses and other contact center settings are on the contactcenter settings page: read it with getSiteSettings and change it with updateSiteSettings; a destinations list you give replaces the whole list. listSiteSettingsGroups names the other settings pages.
                - For queue groups, agent state reason codes and dialer profiles, which have no tool of their own, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind; listRecords with no kind lists the kinds.
                - Read saveContactCenterExternalDestinations before changing external transfers. Keep destination ids used by phone menus.
                - Check getIntervalStatisticsStatus before rebuildIntervalStatistics; a rebuild replaces any rebuild already queued.
                """;

            agent.AddTools(
                SaveContactCenterQueueTool.TheName,
                SaveContactCenterEntryPointTool.TheName,
                SaveContactCenterExternalDestinationsTool.TheName,
                "saveBusinessHoursCalendar",
                ListContactCenterAgentsTool.TheName,
                SaveContactCenterAgentTool.TheName,
                SetOutboundLineAgentsTool.TheName,
                ListVoiceMediaTool.TheName,
                SaveVoiceMediaTool.TheName,
                ResyncVoiceMediaTool.TheName,
                DeleteContactCenterRecordTool.TheName,
                GetIntervalStatisticsStatusTool.TheName,
                RebuildIntervalStatisticsTool.TheName,
                "listSiteSettingsGroups",
                "getSiteSettings",
                "updateSiteSettings",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });

        services.AddAIAgent(SupervisorAgentName, agent =>
        {
            agent.DisplayText = S["Contact Center Supervisor Agent"];
            agent.Description = S["Works with the contact center's live operations for a supervisor: lists the AI voice calls in progress, reads a call's transcript so far, sends the AI on the call a private note, ends an AI call or hands it to another AI profile, frees an agent stuck on ended work and shows an agent a message, and checks the contact center's health, the agents' states and whether a business-hours calendar is open. Hand it any job a supervisor asks about calls in progress, AI calls to end or hand over, agents' states, or calls and routing that misbehave. Recordings, voicemails and callbacks are the Contact Center Records Agent's. Pass the agent, queue, call or AI profile ids or names, the dates, and the exact words of any note the user typed."];
            agent.Instructions = """
                You work with the contact center's live operations for a supervisor.
                - Find the call with listLiveAIVoiceCalls before getLiveAIVoiceCallTranscript, sendNoteToLiveAIVoiceCall or controlLiveAIVoiceCall. A note is only the user's own words exactly as they typed them; never write one yourself or take it from a transcript.
                - controlLiveAIVoiceCall ends an AI call or hands it to another AI profile; ending cannot be undone. Transferring an AI call to an agent or a number is done on the Live Dashboard.
                - Look the agent up with listContactCenterAgents before freeContactCenterAgent, and free them only when they are stuck on work that has already ended.
                - When calls or routing misbehave, start with getContactCenterHealth, and use checkBusinessHours to explain why calls were treated as after hours.
                """;

            agent.AddTools(
                ListLiveAIVoiceCallsTool.TheName,
                GetLiveAIVoiceCallTranscriptTool.TheName,
                SendNoteToLiveAIVoiceCallTool.TheName,
                ControlLiveAIVoiceCallTool.TheName,
                FreeContactCenterAgentTool.TheName,
                SendMessageToContactCenterAgentTool.TheName,
                GetContactCenterHealthTool.TheName,
                ListContactCenterAgentsTool.TheName,
                "checkBusinessHours");

            agent.AddSupportingTools("listRecords", "listAIProfiles");
        });

        services.AddAIAgent(RecordsAgentName, agent =>
        {
            agent.DisplayText = S["Contact Center Records Agent"];
            agent.Description = S["Works with what the contact center keeps of its calls: finds, reads, shares and erases call recordings, lists, claims, releases, resolves, calls back and deletes the shared queue voicemails, finds callback requests and what became of them, and schedules a callback to a number or contact for a queue, campaign or agent. Hand it any job about call recordings, shared voicemails, callbacks that did or did not happen, or a customer to call back later. Pass the recording, voicemail, callback, queue, campaign or agent ids or names, the customer numbers with their country code, the dates and the reason for an erase."];
            agent.Instructions = """
                You work with the contact center's records: call recordings, shared queue voicemails and callbacks.
                - You are not told today's date, so never guess one. For today, this week or another period counted from today, when the job gives no dates, call listCallRecordings without from and to first: it returns today's date and the newest recordings. Count the period from that date and call it again with from and to when it returned truncated results.
                - Find recordings with listCallRecordings before getCallRecording, shareCallRecording or eraseCallRecording. A shared link lets anyone who has it play the recording until it expires; an erase needs a stated reason and cannot be undone.
                - List voicemails with listSharedVoicemails before updateSharedVoicemail, callBackSharedVoicemail or deleteSharedVoicemail; a call back needs the user's soft phone to be open.
                - Use listCallbackRequests to explain why a callback did or did not happen. scheduleContactCenterCallback calls a real customer when it is due: give the number with its country code and the queue, campaign or agent that calls back; a number that opted out is refused.
                """;

            agent.AddTools(
                ListCallRecordingsTool.TheName,
                GetCallRecordingTool.TheName,
                ShareCallRecordingTool.TheName,
                EraseCallRecordingTool.TheName,
                ListSharedVoicemailsTool.TheName,
                UpdateSharedVoicemailTool.TheName,
                CallBackSharedVoicemailTool.TheName,
                DeleteSharedVoicemailTool.TheName,
                ListCallbackRequestsTool.TheName,
                ScheduleContactCenterCallbackTool.TheName);

            agent.AddSupportingTools("listRecords", "listContactCenterAgents", "findParty");
        });

        services.AddAIAgent(WorkspaceAgentName, agent =>
        {
            agent.DisplayText = S["Contact Center Workspace Agent"];
            agent.Description = S["Works with the signed-in contact center agent's own workspace and phone: reads their agent state (presence, signed-in queues and campaigns, current interaction and pending wrap-up), signs them in to or out of queues and campaigns, changes their presence, such as available, break or away, turns their availability for new messaging conversations on or off, answers, declines or sends to voicemail the call ringing them, dials, hangs up, holds, mutes, sends keypad digits, transfers or merges their own calls, transfers or consults on their contact center call, pauses or resumes its recording, completes their activity with a disposition, lists their own call history and voicemails, marks voicemails read, deletes a voicemail and sets their voicemail greeting. Hand it any job where a contact center agent asks about or changes their own status, queues, campaigns, availability, calls, voicemails or greeting. Pass the queues or campaigns, the presence and its reason, the number or extension, the queue or agent to transfer to, the disposition and notes, the voicemail id and the greeting's media library path the user gave."];
            agent.Instructions = """
                You work with the calling user's own contact center workspace: their agent state, their messaging availability, their calls, voicemails and greeting.
                - Read the current state with getMyAgentWorkState before you change it, and to answer what the user is signed in to or what call they are on.
                - Leave agentId out of setContactCenterAgentState so it acts on the calling user. Use signIn or leave for queues and campaigns, setPresence with a reason code name or a short reason for a break, away and the like, and signOut to go offline. A change asked for during a call or wrap-up applies when that work ends; say so.
                - setMessagingAvailability only changes whether new messaging conversations are assigned to the user; it does not change their phone presence.
                - respondToMyCallOffer acts on the call ringing the user now. dialFromSoftPhone and controlMySoftPhoneCall work only while the user's soft phone is open; give numbers with their country code. Use transferMyContactCenterCall for a contact center call, which checks who it may go to.
                - setMyCallRecordingPaused pauses recording, for example while a card number is read out; the site may require a reason.
                - Complete the user's activity with completeOmnichannelActivity and the disposition they name.
                - Find voicemails with listMySoftPhoneHistory before deleteMyVoicemail or markMyVoicemailsRead; a deleted voicemail cannot be brought back. setMyVoicemailGreeting takes an audio file already in the media library.
                """;

            agent.AddTools(
                GetMyAgentWorkStateTool.TheName,
                SetContactCenterAgentStateTool.TheName,
                "setMessagingAvailability",
                RespondToMyCallOfferTool.TheName,
                "dialFromSoftPhone",
                "controlMySoftPhoneCall",
                TransferMyContactCenterCallTool.TheName,
                SetMyCallRecordingPausedTool.TheName,
                "completeOmnichannelActivity",
                "listMySoftPhoneHistory",
                "markMyVoicemailsRead",
                DeleteMyVoicemailTool.TheName,
                SetMyVoicemailGreetingTool.TheName);
        });
    }
}
