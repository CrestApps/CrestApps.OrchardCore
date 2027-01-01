namespace CrestApps.OrchardCore.Tests.Architecture;

public sealed partial class MigrationDeferredTaskRatchetTests
{
    /// <summary>
    /// The migrations that called ShellScope.AddDeferredTask when the ratchet was set, with the number of calls. Lower a
    /// count or delete an entry as the work moves to a resumable step; never add one or raise a count.
    /// </summary>
    private static readonly Dictionary<string, int> _known = new(StringComparer.Ordinal)
    {
        ["src/Modules/CrestApps.OrchardCore.AI.Chat.Interactions/Migrations/DataSourceMetadataMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources/Migrations/AIDataSourceIndexMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources/Migrations/DataSourceMetadataMigrations.cs"] = 4,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Migrations/AIDocumentLegacyTypeNameMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Migrations/McpServerApiKeyMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Memory/Migrations/MemoryMetadataMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIChatSessionIndexMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIChatSessionPromptDataMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIChatSessionV1PromptDataMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIDeploymentIndexMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIDeploymentPricingMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIDeploymentTypeMigrations.cs"] = 7,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIDeploymentV1DocumentMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AILegacyDocumentTypeNameMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIProfileDefaultContextMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIProfileDocumentMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIProfileV1DocumentMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIProviderConnectionIndexMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIWebhookIndexMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/CatalogItemMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/IndexProfileEmbeddingMetadataMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Banking/Disbursements/Migrations/DisbursementsMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Bookings/Migrations/BookingMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Dispatch/Migrations/DispatchMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Inventory/Migrations/InventoryMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.KnowledgeBase/Migrations/KnowledgeBaseMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Xapi/Migrations/XapiMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning/Migrations/CourseCategoriesMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Migrations/CrmMigrations.cs"] = 7,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Migrations/OmnichannelContactsMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Migrations/MessagingMigrations.cs"] = 2,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Migrations/MessagingPermissionMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Migrations/AzureOpenAIDataSourceMetadataMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Migrations/AzureOpenAIFeatureMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Migrations/AzureOpenAIOwnDataAIDataSourceMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.PointOfSale/Migrations/PosMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Skills/Migrations/SkillsMigrations.cs"] = 3,
        ["src/Modules/CrestApps.OrchardCore.Staff/Migrations/StaffMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Taxation/Migrations/TaxCalculationSettingsMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Telephony/Migrations/TelephonyCostSettingsMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Migrations/TicketsMigrations.cs"] = 2,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Migrations/TransactionMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Migrations/WorkOrdersMigrations.cs"] = 2,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Migrations/TimeClockMigrations.cs"] = 2,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Migrations/TimeOffLedgerCopyTenantEvents.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Migrations/TimeOffTimeTrackerMigrations.cs"] = 1,
    };
}
