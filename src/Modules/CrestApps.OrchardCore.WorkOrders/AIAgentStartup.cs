using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.WorkOrders;

/// <summary>
/// Adds the Work Orders Agent and the Field Service Setup Agent while the Work Orders and AI features are on. The service
/// agreement tools join when Service Agreements is on, the Get Started checklist when Dispatch is on, and the asset,
/// staff, service level, territory and record tools when their features are on.
/// </summary>
[Feature(WorkOrdersConstants.Features.WorkOrders)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent that works with work orders and their assets.
    /// </summary>
    public const string WorkOrdersAgentName = "work-orders-agent";

    /// <summary>
    /// The name of the agent that sets up field service.
    /// </summary>
    public const string FieldServiceSetupAgentName = "field-service-setup-agent";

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
        services.AddAIAgent(WorkOrdersAgentName, agent =>
        {
            agent.DisplayText = S["Work Orders Agent"];
            agent.Description = S["Works with work orders: creates and finds them, gives their status, details and history, changes them (including the technicians the customer prefers or excludes) and adds notes, moves them through their statuses, answers their checklists, records the parts used, records who signed off, adds photos and documents from the media library, makes follow-up work orders, completes, cancels and closes them, and checks their service-level timers and which work is overdue or at risk. It also finds and reads the assets work is done on and records their meter readings. Hand it any job about work orders, jobs for customers, checklists, parts used, sign-offs, follow-ups or the meter readings taken on a job. Pass the work order numbers (such as WO-000012), the customer, address and problem, the asset names or numbers, the names of who signed, the media paths, and the quantities, readings and notes the user gave."];
            agent.Instructions = """
                You work with work orders and the assets they are done on.
                - Find a work order with listWorkOrders, and read it with workOrderSummarize or workOrderStatus before you change it.
                - Create a work order with workOrderCreate only from the customer's problem, contact and service address the job gives. Use createFollowUpWorkOrder for more work on the same job, such as fitting a part that was ordered.
                - Use setWorkOrderStatus for Ready, Scheduled, In progress or On hold, completeWorkOrder to complete a work order and closeWorkOrder to cancel or close one; cancelling and closing are final.
                - When completeWorkOrder returns what is still missing, answer the checklist with answerWorkOrderChecklist, record the sign-off with signWorkOrder (only the name the job says the person signed with) and add photos with attachWorkOrderFile (a file already in the media library) if the job gives them; otherwise report what is missing.
                - updateWorkOrder takes the staff member IDs of the preferred and excluded technicians; find them with staffFind. Someone excluded is taken off the preferred list.
                - Find an asset with listAssets or getAsset before you record a reading with recordAssetMeterReading; a cumulative meter cannot go down. Creating or changing assets is not among your tools.
                - For a work order's service-level timers, give getServiceLevelTimers the kind WorkOrder and the id from listWorkOrders, not the number.
                """;

            agent.AddTools(
                "workOrderCreate",
                "workOrderStatus",
                "workOrderSummarize",
                "listWorkOrders",
                "updateWorkOrder",
                "setWorkOrderStatus",
                "answerWorkOrderChecklist",
                "recordWorkOrderPartUsed",
                "createFollowUpWorkOrder",
                "signWorkOrder",
                "attachWorkOrderFile",
                "completeWorkOrder",
                "closeWorkOrder",
                "listAssets",
                "getAsset",
                "recordAssetMeterReading",
                "getServiceLevelTimers",
                "listServiceLevelRisks");

            agent.AddSupportingTools("staffFind", "findParty");
        });

        services.AddAIAgent(FieldServiceSetupAgentName, agent =>
        {
            agent.DisplayText = S["Field Service Setup Agent"];
            agent.Description = S["Works with how field service is set up: the Get Started checklist of what is set up and what to do next; work order types, checklists, service levels and sub-statuses; service agreements with their customer, schedules, pricing and status, including making the work orders that are due now; service territories with their shapes, postal codes and members; and the Dispatch settings. Hand it any job about setting up field service, work order types or checklists, service agreements and preventive maintenance, service territories or the dispatch settings. Pass the names or ids, the customer and agreement terms, the schedules, postal codes and other settings the user gave."];
            agent.Instructions = """
                You work with the setup of field service.
                - For "what is left to set up", give the steps from getFieldServiceSetupStatus in order, with what each still needs; a step whose feature is off needs that feature turned on first.
                - Find a work order type, checklist, service level or sub-status with listWorkOrderSettings and read it with getWorkOrderSetting, which gives that kind's fields, before saveWorkOrderSetting. A type points to checklists and a service level by id, so create those first.
                - List service agreements with listRecords and the agreement kind, and read one with getServiceAgreement before you change it with saveServiceAgreement.
                - Setting an agreement to Active starts making work orders and Canceled stops them; runServiceAgreement makes the ones due now. Only a Draft agreement can be deleted; cancel any other with saveServiceAgreement.
                - Find a territory with listServiceTerritories before you change it. saveServiceTerritory keeps the members of kinds you don't pass, and deleting a territory moves its children up to its parent.
                - For other setup records without a tool of their own, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind; listRecords with no kind lists the kinds. Agreements are read-only there. Asset types and assets are kept by the assets agent, not by you.
                - For the Dispatch settings (maps, technician capabilities, customer notices, time zone), find the group with listSiteSettingsGroups, read it with getSiteSettings, and send only the fields to change to updateSiteSettings.
                """;

            agent.AddTools(
                "getFieldServiceSetupStatus",
                "listWorkOrderSettings",
                "getWorkOrderSetting",
                "saveWorkOrderSetting",
                "deleteWorkOrderSetting",
                "getServiceAgreement",
                "saveServiceAgreement",
                "runServiceAgreement",
                "deleteServiceAgreement",
                "listServiceTerritories",
                "saveServiceTerritory",
                "deleteServiceTerritory",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools(
                "listSiteSettingsGroups",
                "getSiteSettings",
                "updateSiteSettings",
                "findParty");
        });
    }
}
