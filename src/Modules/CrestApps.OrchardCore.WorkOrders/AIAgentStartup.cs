using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.WorkOrders;

/// <summary>
/// Adds the Work Orders Agent and the Field Service Setup Agent while the Work Orders and AI features are on. The tools
/// that create, follow and summarize work orders join when Dispatch is on, the service agreement tools when Service
/// Agreements is on, and the asset, service level, territory and record tools when their features are on.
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
            agent.Description = S["Works with work orders: creates and finds them, gives their status, details and history, changes them and adds notes, moves them through their statuses, answers their checklists, records the parts used, completes, cancels and closes them, and checks their service-level timers and which work is overdue or at risk. It also finds and reads assets and records their meter readings. Hand it any job about work orders, jobs for customers, checklists, parts used, assets, equipment or meter readings. Pass the work order numbers (such as WO-000012), the customer, address and problem, the asset names or numbers, and the quantities, readings and notes the user gave."];
            agent.Instructions = """
                You work with work orders and the assets they are done on.
                - Find a work order with listWorkOrders, and read it with workOrderSummarize or workOrderStatus before you change it.
                - Create a work order with workOrderCreate only from the customer's problem, contact and service address the job gives.
                - Use setWorkOrderStatus for Ready, Scheduled, In progress or On hold, completeWorkOrder to complete a work order and closeWorkOrder to cancel or close one; cancelling and closing are final.
                - When completeWorkOrder returns what is still missing, answer the checklist with answerWorkOrderChecklist if the job gives the answers; otherwise report what is missing.
                - Find an asset with listAssets or getAsset before you record a reading with recordAssetMeterReading; a cumulative meter cannot go down.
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
                "completeWorkOrder",
                "closeWorkOrder",
                "listAssets",
                "getAsset",
                "recordAssetMeterReading",
                "getServiceLevelTimers",
                "listServiceLevelRisks");
        });

        services.AddAIAgent(FieldServiceSetupAgentName, agent =>
        {
            agent.DisplayText = S["Field Service Setup Agent"];
            agent.Description = S["Works with how field service is set up: work order types, checklists, service levels and sub-statuses; service agreements with their customer, schedules, pricing and status, including making the work orders that are due now; and service territories with their shapes, postal codes and members. Hand it any job about setting up work order types or checklists, service agreements and preventive maintenance, or service territories. Pass the names or ids, the customer and agreement terms, the schedules, postal codes and other settings the user gave."];
            agent.Instructions = """
                You work with the setup of field service.
                - Find a work order type, checklist, service level or sub-status with listWorkOrderSettings and read it with getWorkOrderSetting, which gives that kind's fields, before saveWorkOrderSetting. A type points to checklists and a service level by id, so create those first.
                - List service agreements with listRecords and the agreement kind, and read one with getServiceAgreement before you change it with saveServiceAgreement.
                - Setting an agreement to Active starts making work orders and Canceled stops them; runServiceAgreement makes the ones due now. Only a Draft agreement can be deleted; cancel any other with saveServiceAgreement.
                - Find a territory with listServiceTerritories before you change it. saveServiceTerritory keeps the members of kinds you don't pass, and deleting a territory moves its children up to its parent.
                - For other setup records without a tool of their own, such as asset types, use listRecords and getRecord (and saveRecord / deleteRecord) with the record kind; listRecords with no kind lists the kinds. Agreements and asset types are read-only there.
                """;

            agent.AddTools(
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
        });
    }
}
