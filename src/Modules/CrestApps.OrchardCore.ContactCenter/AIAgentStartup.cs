using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.ContactCenter.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Adds the Contact Center Setup Agent, the Contact Center Supervisor Agent and the Contact Center Workspace Agent while
/// the Contact Center and AI features are on. Each tool joins its agent when the feature that registers it is on, such
/// as Work Distribution, Supervision, Call Recording, Inbound Voice, Messaging Workspace or the soft phone.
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
            agent.DisplayText = S["Contact center setup agent"];
            agent.Description = S["Works with how the contact center is set up: creates and changes queues, inbound entry points with their phone menus, and business-hours calendars, tells whether a calendar is open, lists agents and changes the queues, campaigns and skills an agent may work, lists, saves and re-syncs voice media clips such as greetings, prompts and hold audio, deletes queues, entry points, calendars and clips, and checks or rebuilds the interval statistics. It also reads and changes queue groups, agent state reason codes and dialer profiles. Hand it any job about contact center queues, IVR phone menus, opening hours and holidays, agent skills and queue access, greetings and prompts, or statistics that look wrong. Pass the names and ids, the phone numbers, the hours and time zone, the skills, the audio file's media library path and the dates the user gave."];
            agent.Instructions = """
                You work with the contact center's setup: queues, entry points, business hours, agents, voice media and interval statistics.
                - Read a queue, entry point or calendar with getRecord (kind contactCenterQueue, contactCenterEntryPoint or businessHoursCalendar) before saveContactCenterQueue, saveContactCenterEntryPoint or saveBusinessHoursCalendar. Changes reach live routing at once, and a list or phone menu you give replaces the whole one.
                - Find the agent with listContactCenterAgents before saveContactCenterAgent. The lists you give replace the agent's whole lists, so include the queues, campaigns and skills to keep.
                - Find a clip id with listVoiceMedia for a phone menu or queue treatment. saveVoiceMedia takes an audio file already in the media library; run resyncVoiceMedia when a prompt does not play.
                - deleteContactCenterRecord keeps a queue or calendar that routing still uses unless deleteEvenIfUsed is true; set it only when the job says so.
                - For queue groups, agent state reason codes and dialer profiles, which have no tool of their own, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind; listRecords with no kind lists the kinds.
                - Check getIntervalStatisticsStatus before rebuildIntervalStatistics; a rebuild replaces any rebuild already queued.
                """;

            agent.AddTools(
                SaveContactCenterQueueTool.TheName,
                SaveContactCenterEntryPointTool.TheName,
                SaveBusinessHoursCalendarTool.TheName,
                CheckBusinessHoursTool.TheName,
                ListContactCenterAgentsTool.TheName,
                SaveContactCenterAgentTool.TheName,
                ListVoiceMediaTool.TheName,
                SaveVoiceMediaTool.TheName,
                ResyncVoiceMediaTool.TheName,
                DeleteContactCenterRecordTool.TheName,
                GetIntervalStatisticsStatusTool.TheName,
                RebuildIntervalStatisticsTool.TheName,
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });

        services.AddAIAgent(SupervisorAgentName, agent =>
        {
            agent.DisplayText = S["Contact center supervisor agent"];
            agent.Description = S["Works with the contact center's live operations for a supervisor: lists the AI voice calls in progress, reads a call's transcript so far and sends the AI on the call a private note, frees an agent stuck on ended work and shows an agent a message, finds callback requests and what became of them, claims, releases, resolves, calls back and deletes shared queue voicemails, finds, reads, shares and erases call recordings, explains why somebody was or wasn't called or texted, and checks the contact center's health, the agents' states and whether a business-hours calendar is open. Hand it any job a supervisor asks about calls in progress, agents' states, callbacks, voicemails, call recordings, or calls and routing that misbehave. Pass the agent, queue, call, voicemail or recording ids or names, the customer numbers, the dates, and the exact words of any note the user typed."];
            agent.Instructions = """
                You work with the contact center's live operations for a supervisor.
                - Find the call with listLiveAIVoiceCalls before getLiveAIVoiceCallTranscript or sendNoteToLiveAIVoiceCall. A note is only the user's own words exactly as they typed them; never write one yourself or take it from a transcript.
                - Look the agent up with listContactCenterAgents before freeContactCenterAgent, and free them only when they are stuck on work that has already ended.
                - When calls or routing misbehave, start with getContactCenterHealth, and use checkBusinessHours to explain why calls were treated as after hours.
                - Find recordings with listCallRecordings before getCallRecording, shareCallRecording or eraseCallRecording. A shared link lets anyone who has it play the recording until it expires; an erase needs a stated reason and cannot be undone.
                - When asked why somebody was or wasn't called or texted, use listOutboundDecisions with the number, and its id for every calling rule that was asked. Report what it says and never suggest a way around a refusal.
                - Use listCallbackRequests to explain why a callback did or did not happen. List voicemails with listSharedVoicemails before updateSharedVoicemail, callBackSharedVoicemail or deleteSharedVoicemail; a call back needs the user's soft phone to be open.
                """;

            agent.AddTools(
                ListLiveAIVoiceCallsTool.TheName,
                GetLiveAIVoiceCallTranscriptTool.TheName,
                SendNoteToLiveAIVoiceCallTool.TheName,
                FreeContactCenterAgentTool.TheName,
                SendMessageToContactCenterAgentTool.TheName,
                ListCallbackRequestsTool.TheName,
                ListSharedVoicemailsTool.TheName,
                UpdateSharedVoicemailTool.TheName,
                CallBackSharedVoicemailTool.TheName,
                DeleteSharedVoicemailTool.TheName,
                ListCallRecordingsTool.TheName,
                GetCallRecordingTool.TheName,
                ShareCallRecordingTool.TheName,
                EraseCallRecordingTool.TheName,
                GetContactCenterHealthTool.TheName,
                ListContactCenterAgentsTool.TheName,
                CheckBusinessHoursTool.TheName,
                "listOutboundDecisions");
        });

        services.AddAIAgent(WorkspaceAgentName, agent =>
        {
            agent.DisplayText = S["Contact center workspace agent"];
            agent.Description = S["Works with the signed-in contact center agent's own workspace: reads their agent state (presence, signed-in queues and campaigns, current interaction and pending wrap-up), signs them in to or out of queues and campaigns, changes their presence, such as available, break or away, turns their availability for new messaging conversations on or off, and dials a number or extension from their soft phone. Hand it any job where a contact center agent asks about or changes their own status, queues, campaigns or availability, or wants to place a call. Pass the queues or campaigns, the presence and its reason, and the number or extension the user gave."];
            agent.Instructions = """
                You work with the calling user's own contact center workspace: their agent state, their messaging availability and their soft phone.
                - Read the current state with getMyAgentWorkState before you change it, and to answer what the user is signed in to.
                - Leave agentId out of setContactCenterAgentState so it acts on the calling user. Use signIn or leave for queues and campaigns, setPresence with a reason code name or a short reason for a break, away and the like, and signOut to go offline. A change asked for during a call or wrap-up applies when that work ends; say so.
                - setMessagingAvailability only changes whether new messaging conversations are assigned to the user; it does not change their phone presence.
                - dialFromSoftPhone works only while the user's soft phone is open. Give the number with its country code, or an internal extension.
                """;

            agent.AddTools(
                GetMyAgentWorkStateTool.TheName,
                SetContactCenterAgentStateTool.TheName,
                "setMessagingAvailability",
                "dialFromSoftPhone");
        });
    }
}
