using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Guards how code obtains its collaborators. Two habits are refused because both hide a missing registration until
/// run time and in the wrong tenant. The rules began with the Contact Center, Telephony and Omnichannel code and now
/// cover all of <c>src</c> (CQ-7 in <c>docs/engineering/review-2026-11/04-code-quality.md</c>); the types outside that
/// first scope that already took the container are listed in <see cref="_knownServiceLocators"/>, which only shrinks.
/// <para>
/// The first is taking an <see cref="IServiceProvider"/> and resolving from it. A constructor that does this
/// tells the container nothing about what the type needs, so a tenant that has not enabled the feature that
/// supplies the collaborator still constructs the type happily and fails later, deep inside a call, usually on a
/// live interaction.
/// </para>
/// <para>
/// The second is injecting <c>IEnumerable&lt;TService&gt;</c> only to call <c>FirstOrDefault()</c> on it. That is
/// service location wearing a constructor parameter: it silently accepts zero implementations, and it silently
/// picks an arbitrary one when a second feature registers another. A contract that is genuinely optional gets a
/// null-object default registered by the feature that declares it, and is then injected like anything else.
/// </para>
/// Every exception is listed below with the reason it is an exception, because an unexplained exception is
/// indistinguishable from an oversight.
/// </summary>
public sealed class DependencyInjectionArchitectureTests
{
    private const string ServiceProviderRule = "IServiceProvider constructor injection";
    private const string SecretsReason = "Orchard Core's Secrets feature is optional, and its API for a credential kept in a secret or in the settings takes the tenant's services to find out whether the feature is enabled; nothing else is resolved from them.";
    private const string OptionalEnumerableRule = "IEnumerable<T> injected only to take the first";

    /// <summary>
    /// The contracts that now have a null-object default, so no consumer has any reason to scan for them.
    /// </summary>
    private static readonly string[] _contractsWithNullObjectDefaults =
    [
        "IAgentWorkStateHealingService",
        "IBusinessHoursGate",
        "ICallbackService",
        "IDialerProfileReader",
        "IQueuedVoiceWorkOfferService",
    ];

    private static readonly Regex _constructorRegex = new(
        @"public\s+(?<name>[A-Z]\w*)\s*\((?<parameters>[^)]*)\)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex _serviceProviderParameterRegex = new(
        @"\bIServiceProvider\s+\w+",
        RegexOptions.Compiled);

    /// <summary>
    /// The types allowed to take an <see cref="IServiceProvider"/>, and why each one is not service location.
    /// </summary>
    private static readonly DependencyInjectionException[] _serviceProviderExceptions =
    [
        // Existing debt from main's #1389 (Report Builder), baselined when PR #1319 merged main; remove as it is paid down.
        // Existing debt from main's #1397 (Payroll tax registrations), baselined when PR #1319 merged main; remove as it is paid down.
        new DependencyInjectionException(
            "EmployerHandler",
            "It reads the income tax rules only when the Income Tax feature registers IIncomeTaxRuleManager; a null-object default is the fix."),
        new DependencyInjectionException(
            "ReportExecutionContextFactory",
            "It reads the site's default culture only when the Localization feature registers ILocalizationService; a null-object default is the fix."),
        new DependencyInjectionException(
            "ContactCenterScopeExecutor",
            "Its whole purpose is to open a tenant scope and run work in it, so the container is the thing it operates on."),
        new DependencyInjectionException(
            "RealtimeCallCompletionRunner",
            "Like the scope executor, opening a scope and running work in it is the whole of what it does: the call it finishes outlives the request the session ran in."),
        new DependencyInjectionException(
            "ContactCenterFeatureLifecycleHandler",
            "It runs while features are being enabled and disabled, when the set of registered services is exactly what is changing."),
        new DependencyInjectionException(
            "DefaultTelephonyProviderResolver",
            "It activates a provider type chosen at run time from the provider catalog, which is what a container activator is for."),
        new DependencyInjectionException(
            "ProviderVoiceOfferSynchronizationService",
            "It resolves the presence manager and the agent state transition point per synchronization pass, because both record through the event publisher whose handlers construct it."),
        new DependencyInjectionException(
            "ActivityQueueHandler",
            "A queue handler that injected the queue-group manager would close a handler-to-manager-to-handler construction cycle."),
        new DependencyInjectionException(
            "RecordingMediaDeletionHandler",
            "An event handler that injected the event publisher would close a publisher-to-handler construction cycle."),
        new DependencyInjectionException(
            "AutomaticCallRecordingHandler",
            "Starting a recording records an event through the publisher, whose outbox constructs every event handler, so an injected recording service would close a publisher-to-handler construction cycle."),
        new DependencyInjectionException(
            "RecordingDisclosureService",
            "Recording a disclosure records an event through the publisher and may start a recording, and it is injected into the inbound call routing that event handlers reach; since the publisher's outbox constructs every event handler, injecting either would close a publisher-to-handler construction cycle."),
        new DependencyInjectionException(
            "SharedVoicemailProjectionHandler",
            "Filing a message records an event through the publisher, whose outbox constructs every event handler, so an injected filing service would close a publisher-to-handler construction cycle."),
        new DependencyInjectionException(
            "DialerNotInServiceHandler",
            "Completing a dead number's activity runs the disposition handlers, the agent presence manager and the queue service, which all record through the event publisher whose outbox constructs every event handler, so injecting them would close a publisher-to-handler construction cycle."),
        new DependencyInjectionException(
            "DialerAttemptOutcomeHandler",
            "Like DialerNotInServiceHandler, dispositioning an unconnected dialer attempt runs the disposition handlers, the agent presence manager and the queue service, which all record through the event publisher whose outbox constructs every event handler, so injecting them would close a publisher-to-handler construction cycle."),
        new DependencyInjectionException(
            "DialerAttemptFinalizer",
            "It runs from event handlers and the recovery sweep, and what it completes with belongs to features it cannot depend on: the disposition completers of activity management and the call reconciliation of Voice. Those, and the queue services, also record through the event publisher whose outbox constructs every event handler."),
        new DependencyInjectionException(
            "SharedAgentSkillsHandler",
            "The skill assignment service constructs every assignment handler, and the agent profile manager (whose handlers write back to the shared catalog) and the skills sync both lead back to the assignment service, so injecting them would close an assignment-service-to-handler construction cycle."),
        new DependencyInjectionException(
            "VoiceQueueOfferService",
            "It resolves the dialer attempt service only when it screens a preview record: that service places calls through the call router, which offers work through this service, so injecting it closed a construction cycle that hung every request at startup. The dialer attempt service is also absent when the dialer feature is off."),
        new DependencyInjectionException(
            "ContactCenterActivityOwnershipAuthorizationHandler",
            "An authorization handler that injected the authorization service would close a service-to-handler construction cycle, since the service constructs every handler; it resolves the service only when it checks the user's own-activity permission, and the interaction and agent managers only when the work state names nobody and the call has to say who handled it."),
        new DependencyInjectionException(
            "TicketQueueRouter",
            "A ticket observer: the ticket service constructs every observer, so injecting the ticket service would close a service-to-observer construction cycle, and so would the queue and withdrawal services (they publish events through the outbox, which constructs every event handler, and the ticket offer handler uses the ticket service). It resolves those when it uses them, and the queue manager with them (only a new ticket on a desk with a queue needs it); the activity manager is injected."),
        new DependencyInjectionException(
            "TicketOfferAcceptedHandler",
            "A Contact Center event handler: the outbox constructs every event handler, and the withdrawal service publishes through the outbox, so injecting it would close a construction cycle; it resolves the withdrawal service only when the accepting agent didn't get the ticket."),
        new DependencyInjectionException(
            "ContactActivityExportHandler",
            "An import handler that injected the import manager would close a manager-to-handler construction cycle."),
        new DependencyInjectionException(
            "DefaultContactMethodsAccessor",
            "Like DefaultTelephonyProviderResolver, it activates the contact-methods provider chosen at run time for a contact's content type from ContactMethodsOptions; AddContactMethodsProvider registers the provider in the same call that maps the type, so a mapped provider is never missing."),
        new DependencyInjectionException(
            "DefaultContactMethodsWriter",
            "It activates the writer chosen at run time for a contact's content type from ContactMethodsOptions, and it is itself the IContactMethodsWriter consumers inject, so the type-specific writers cannot be injected as that contract; AddContactMethodsWriter registers the writer in the same call that maps the type."),
        new DependencyInjectionException(
            "ThemePreviewDynamicCacheService",
            "It wraps the dynamic cache, which the tag cache tells about removed tags; the profile context it asks whether a page is a preview uses that tag cache, so injecting it would close a cache-to-context construction cycle."),
        new DependencyInjectionException(
            "ThemeProfileManager",
            "It constructs the handlers of a profile's items only when it deletes a profile: a handler, which another module can add, finds its way around the profiles with this manager, so injecting them would close a manager-to-handler construction cycle."),
        new DependencyInjectionException(
            "EmailSecretProtector",
            SecretsReason),
        new DependencyInjectionException(
            "AsteriskContactCenterVoiceMediaProvider",
            SecretsReason),
        new DependencyInjectionException(
            "AsteriskTelephonyProvider",
            SecretsReason),
        new DependencyInjectionException(
            "TwilioSmsMediaSender",
            SecretsReason),
        new DependencyInjectionException(
            "McpServerSettingsStep",
            SecretsReason),
    ];

    /// <summary>
    /// The types that took an <see cref="IServiceProvider"/> when the rule was widened to all of <c>src</c>, keyed by
    /// file and type. This list only shrinks: inject the collaborator itself (as a handler parameter in a minimal API),
    /// give an optional contract a null-object default, and delete the entry. Never add one; a type that genuinely has
    /// to take the container goes in <see cref="_serviceProviderExceptions"/> with its reason.
    /// </summary>
    private static readonly Dictionary<string, int> _knownServiceLocators = new(StringComparer.Ordinal)
    {
        ["src/Abstractions/CrestApps.OrchardCore.Abstractions/Configuration/TenantOptionsStartupValidator.cs: TenantOptionsStartupValidator"] = 1,
        ["src/Core/CrestApps.OrchardCore.AI.Core/AccessChanges/AIToolAccessChangeRecorder.cs: AIToolAccessChangeRecorder"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Conversations/AIConversationMetrics.cs: AIConversationMetrics"] = 1,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Conversations/AIConversationSimulator.cs: AIConversationSimulator"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/ServiceIdentity/AIServiceIdentityPermissionHandler.cs: AIServiceIdentityPermissionHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/ServiceIdentity/AIServiceIdentityProfileHandler.cs: AIServiceIdentityProfileHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/ServiceIdentity/AIServiceIdentityRecordLock.cs: AIServiceIdentityRecordLock"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/ServiceIdentity/AIServiceIdentityWorkflowProfileAccessCheck.cs: AIServiceIdentityWorkflowProfileAccessCheck"] = 1, // from main's #1635-#1644 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/AIProfileReachProviders.cs: AuthenticatedRoleAIProfileReachProvider"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/AIProfileReachProviders.cs: BrowserApiKeyAIProfileReachProvider"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/AIToolAccessRuleEditor.cs: AIToolAccessRuleEditor"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/DataSourceIndexingService.cs: DataSourceIndexingService"] = 1,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/OrchardCoreAIToolAccessGate.cs: OrchardCoreAIToolAccessGate"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/OrchardCoreSearchDocumentManager.cs: OrchardCoreSearchDocumentManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/OrchardCoreSearchIndexManager.cs: OrchardCoreSearchIndexManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/OrchardCoreToolRegistry.cs: OrchardCoreToolRegistry"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Webhooks/AIWebhookPayloads.cs: AIWebhookConversationStartingHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Workflows/AICompletionWithConfigTask.cs: AICompletionWithConfigTask"] = 1, // from main's #1582-#1647 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementCoverageService.cs: AgreementCoverageService"] = 1, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementHandler.cs: AgreementHandler"] = 1, // from main's #1648-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementLifecycle.cs: AgreementLifecycle"] = 1, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementNotices.cs: AgreementNotices"] = 1, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementStore.cs: AgreementStore"] = 1, // from main's #1648-#1671 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/BankDebits/Handlers/SmallDepositsObserver.cs: SmallDepositsObserver"] = 1, // from main's #1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/BankDebits/Services/BankDebitChanges.cs: BankDebitChanges"] = 1, // from main's #1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/BankDebits/Services/SmallDepositsVerifier.cs: SmallDepositsVerifier"] = 1, // from main's #1664-#1678 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/DirectDeposit/DisbursementAchEntryHandler.cs: DisbursementAchEntryHandler"] = 1, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/CouponRedemptionService.cs: CouponRedemptionService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/CouponScopeEvaluator.cs: CouponScopeEvaluator"] = 1,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutRefundReconciliationService.cs: DefaultCheckoutRefundReconciliationService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutRefundService.cs: DefaultCheckoutRefundService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultPaymentResolutionService.cs: DefaultPaymentResolutionService"] = 1, // from main's #1656-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Commerce.Core/Emails/CommerceEmailSender.cs: CommerceEmailSender"] = 1,
        ["src/Core/CrestApps.OrchardCore.Commerce.Core/Emails/LiquidCommerceEmailTemplates.cs: LiquidCommerceEmailTemplates"] = 1,
        ["src/Core/CrestApps.OrchardCore.ContentTransfer.Core/ContentTransferEntryQueryContext.cs: ContentTransferEntryQueryContext"] = 1,
        ["src/Core/CrestApps.OrchardCore.ContentTransfer.Core/Services/ContentImportHandlerResolver.cs: ContentImportHandlerResolver"] = 1,
        ["src/Core/CrestApps.OrchardCore.ContentTransfer.Core/Services/DefaultContentTransferEntryAdminListQueryService.cs: DefaultContentTransferEntryAdminListQueryService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Core/Security/SecretCredentialReader.cs: SecretCredentialReader"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Customers.Core/Services/DefaultCustomerOwnerNotifier.cs: DefaultCustomerOwnerNotifier"] = 1,
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/DataConnectorManager.cs: DataConnectorManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/Services/DataConnectionSecrets.cs: DataConnectionSecretManager"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.FollowUps.Core/Services/FollowUpStepRunner.cs: FollowUpStepRunner"] = 1, // from main's #1646 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoicePrepaymentService.cs: DefaultInvoicePrepaymentService"] = 1, // from main's #1656-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.PaymentAuthorizations.Core/Services/DefaultPaymentAuthorizationService.cs: DefaultPaymentAuthorizationService"] = 1, // from main's #1654-#1667 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.PaymentAuthorizations.Core/Services/PaymentAuthorizationPersonalDataContributor.cs: PaymentAuthorizationPersonalDataContributor"] = 1, // from main's #1654 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.PaymentAuthorizations.Core/Services/PaymentAuthorizationRetentionPolicy.cs: PaymentAuthorizationRetentionPolicy"] = 1, // from main's #1654 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.PhoneNumbers.Core/Services/DefaultPhoneNumberVerificationManager.cs: DefaultPhoneNumberVerificationManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.Recipes.Core/Services/RecipeSchemaExampleService.cs: RecipeSchemaExampleService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Services/ReportExportManager.cs: ReportExportManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Services/ReportManager.cs: ReportManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.Signatures.Core/FollowUps/SignatureFollowUps.cs: SignatureFollowUps"] = 1, // from main's #1650 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Signatures.Core/Services/DefaultSignatureCertificateService.cs: DefaultSignatureCertificateService"] = 1, // from main's #1650 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Signatures.Core/Services/DefaultSignatureRequestService.cs: DefaultSignatureRequestService"] = 1, // from main's #1650-#1667 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Staff.Core/Handlers/StaffMemberCatalogHandler.cs: StaffMemberCatalogHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Staff.Core/Services/StaffTeamReader.cs: StaffTeamReader"] = 1,
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Handlers/SubscriptionsPermissionsHandler.cs: SubscriptionsPermissionsHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/TenantProvisioningService.cs: TenantProvisioningService"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxAutomaticCallRecorder.cs: TelnyxAutomaticCallRecorder"] = 1,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxSmsOptionsConfiguration.cs: TelnyxSmsOptionsConfiguration"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.TenantHierarchy.Core/Services/HierarchyAuditLog.cs: HierarchyAuditLog"] = 1,
        ["src/Core/CrestApps.OrchardCore.TenantHierarchy.Core/Services/TenantHierarchyBroker.cs: TenantHierarchyBroker"] = 1,
        ["src/Core/CrestApps.OrchardCore.Transactions.Core/Services/DefaultUnreachablePayerReporter.cs: DefaultUnreachablePayerReporter"] = 1, // from main's #1656 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Transactions.Core/Services/TransactionManager.cs: TransactionManager"] = 1,
        ["src/Core/CrestApps.OrchardCore.Transactions.Core/Services/TransactionSettlementService.cs: TransactionSettlementService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Users.Core/Handlers/UserComponentsEventHandler.cs: UserComponentsEventHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Webhooks.Core/Services/ShellProviderWebhookInboxScopeExecutor.cs: ShellProviderWebhookInboxScopeExecutor"] = 1,
        ["src/Core/CrestApps.OrchardCore.WorkOrders.Core/Services/WorkOrderService.cs: WorkOrderService"] = 1, // from main's #1582-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultTimesheetService.cs: DefaultTimesheetService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/TimeClockTimeTracker.cs: TimeClockTimeTrackerSync"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.A2A/Drivers/A2AConnectionDisplayDriver.cs: A2AConnectionDisplayDriver"] = 1, // from main's #1582-#1697 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/CallerContentsListQuery.cs: CallerServiceProvider"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Profiles/Access/RestoreAIProfileVersionPolicy.cs: RestoreAIProfileVersionPolicy"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Profiles/Access/SaveAIProfilePolicy.cs: SaveAIProfilePolicy"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Chat.Claude/ClaudeOptionsConfiguration.cs: ClaudeOptionsConfiguration"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Chat.Claude/Drivers/ClaudeSettingsDisplayDriver.cs: ClaudeSettingsDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Chat.Copilot/CopilotOptionsConfiguration.cs: CopilotOptionsConfiguration"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Chat.Copilot/Drivers/CopilotSettingsDisplayDriver.cs: CopilotSettingsDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Chat/Handlers/AIProfilePartReachWarningHandler.cs: AIProfilePartReachWarningHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources.AzureAI/Drivers/AzureAISearchAIDataSourceDisplayDriver.cs: AzureAISearchAIDataSourceDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources.AzureAI/Services/AzureAISearchAIDataSourceSourceHandler.cs: AzureAISearchAIDataSourceSourceHandler"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources.Elasticsearch/Drivers/ElasticsearchAIDataSourceDisplayDriver.cs: ElasticsearchAIDataSourceDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources.Elasticsearch/Services/ElasticsearchAIDataSourceSourceHandler.cs: ElasticsearchAIDataSourceSourceHandler"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources.PostgreSQL/Drivers/PostgreSQLAIDataSourceDisplayDriver.cs: PostgreSQLAIDataSourceDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources.PostgreSQL/Services/PostgreSQLAIDataSourceSourceHandler.cs: PostgreSQLAIDataSourceSourceHandler"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.DataSources/Services/SearchIndexProfileAIDataSourceSourceHandler.cs: SearchIndexProfileAIDataSourceSourceHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/AICompletionWithConfigDocumentsDisplayDriver.cs: AICompletionWithConfigDocumentsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/AIProfileDocumentsDisplayDriver.cs: AIProfileDocumentsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/AIProfileTemplateDocumentsDisplayDriver.cs: AIProfileTemplateDocumentsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/ChatInteractionDocumentsDisplayDriver.cs: ChatInteractionDocumentsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Services/AIDocumentsIndexingService.cs: AIDocumentsIndexingService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.FileSources.Ftp/Drivers/FtpFileSourceDisplayDriver.cs: FtpFileSourceDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.FileSources.Sftp/Drivers/SftpFileSourceDisplayDriver.cs: SftpFileSourceDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp.Resources.Ftp/Drivers/FtpResourceDisplayDriver.cs: FtpResourceDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp.Resources.Sftp/Drivers/SftpResourceDisplayDriver.cs: SftpResourceDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Drivers/McpServerHostSettingsDisplayDriver.cs: McpServerHostSettingsDisplayDriver"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Drivers/McpServerSettingsDisplayDriver.cs: McpServerSettingsDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Drivers/SseMcpConnectionDisplayDriver.cs: SseMcpConnectionDisplayDriver"] = 1, // from main's #1582-#1697 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Handlers/ContentByIdResourceTypeHandler.cs: ContentByIdResourceTypeHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Handlers/ContentByTypeResourceTypeHandler.cs: ContentByTypeResourceTypeHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Handlers/MediaResourceTypeHandler.cs: MediaResourceTypeHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Memory/Services/AIMemoryIndexingService.cs: AIMemoryIndexingService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.WebMcp/Services/ContentItemWebMcpToolServiceFactory.cs: ContentItemWebMcpToolServiceFactory"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.WebMcp/Services/StorefrontWebMcpToolService.cs: StorefrontWebMcpToolService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/AuditTrail/AuditTrailAIToolAuditSink.cs: AuditTrailAIToolAuditSink"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Drivers/AIProfileWorkflowWorkDisplayDrivers.cs: AIProfileWorkflowWorkCheckDisplayDriver"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Handlers/AIAgentAccessCompletionContextBuilderHandler.cs: AIAgentAccessCompletionContextBuilderHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Handlers/AIPersonaDeletionHandler.cs: AIPersonaDeletionHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Handlers/AIProfileReachWarningHandler.cs: AIProfileReachWarningHandler"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Providers/CustomLlm/CustomLlmClientProvider.cs: CustomLlmClientProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Services/AIAlertRuleNotifier.cs: AIAlertRuleNotifier"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Services/AIChatSessionCloser.cs: AIChatSessionCloser"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Tools/Drivers/AlgoliaDocumentationToolInstanceDisplayDriver.cs: AlgoliaDocumentationToolInstanceDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Tools/Drivers/HttpApiRequestToolInstanceDisplayDriver.cs: HttpApiRequestToolInstanceDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Workflows/Drivers/SendSignedWebhookTaskDisplayDriver.cs: SendSignedWebhookTaskDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Workflows/Models/AICompletionFromProfileTask.cs: AICompletionFromProfileTask"] = 1, // from main's #1582-#1647 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Workflows/Models/EvaluateConversationTask.cs: EvaluateConversationTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Workflows/Models/SendSignedWebhookTask.cs: SendSignedWebhookTask"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Workflows/Models/SimulateConversationTask.cs: SimulateConversationTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Accounts/Handlers/AccountMembersPartHandler.cs: AccountMembersPartHandler"] = 1, // from main's #1605 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Accounts/Handlers/UserAccountMembershipEventHandler.cs: UserAccountMembershipEventHandler"] = 1, // from main's #1605 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Accounts/Services/AccountAdministratorRoles.cs: AccountAdministratorRoles"] = 1, // from main's #1605 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Addresses/GooglePlaces/GooglePlacesAddressAutocompleteProvider.cs: GooglePlacesAddressAutocompleteProvider"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Addresses/GooglePlaces/GooglePlacesSettingsDisplayDriver.cs: GooglePlacesSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AgenticCommerce/Feeds/AcpFeedPusher.cs: AcpFeedPusher"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AgenticCommerce/Feeds/AgentFeedSettingsDisplayDriver.cs: AgentFeedSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AgenticCommerce/Feeds/AgentFeedSftpPusher.cs: AgentFeedSftpPusher"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Drivers/AgreementBillingDisplayDriver.cs: AgreementBillingDisplayDriver"] = 1, // from main's #1655-#1679 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingForecaster.cs: AgreementBillingForecaster"] = 1, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingProfitabilitySource.cs: AgreementBillingProfitabilitySource"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingService.cs: AgreementBillingService"] = 1, // from main's #1655-#1675 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingTermsValidator.cs: AgreementBillingTermsValidator"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingWork.cs: AgreementBillingWork"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementChangesObserver.cs: AgreementChangesObserver"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementChargeHold.cs: AgreementChargeHold"] = 1, // from main's #1655-#1679 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementChargesHandler.cs: AgreementChargesHandler"] = 1, // from main's #1655-#1675 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementInvoiceHandler.cs: AgreementInvoiceHandler"] = 1, // from main's #1655-#1679 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementPaymentSetup.cs: AgreementPaymentSetup"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementPaymentStanding.cs: AgreementPaymentStandingReader"] = 1, // from main's #1675 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementProductTax.cs: AgreementProductTax"] = 1, // from main's #1655-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementTimeCoverage.cs: AgreementTimeCoverage"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Workflows/CheckAgreementPaymentsTask.cs: CheckAgreementPaymentsTask"] = 1, // from main's #1675 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/AuditTrail/AgreementsAuditTrail.cs: AgreementAuditTrailHandler"] = 1, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/ContentTransfer/AgreementsImportTarget.cs: AgreementsImportTarget"] = 1, // from main's #1648-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Drivers/AgreementAmendmentDisplayDriver.cs: AgreementAmendmentDisplayDriver"] = 1, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Drivers/AgreementLifecycleDisplayDriver.cs: AgreementLifecycleDisplayDriver"] = 1, // from main's #1648-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Services/AgreementCoverageChoices.cs: AgreementCoverageChoices"] = 1, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Services/AgreementObserversHandler.cs: AgreementObserversHandler"] = 1, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Workflows/AgreementEvents.cs: AgreementWorkflowObserver"] = 1, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Workflows/AgreementTasks.cs: ChangeAgreementStatusTask"] = 1, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Workflows/AgreementTasks.cs: RenewAgreementTask"] = 1, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/Workflows/AgreementTasks.cs: TopUpAgreementTask"] = 1, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Assets/Recipes/AssetsRecipes.cs: AssetsDeploymentSource"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Assets/Recipes/AssetsRecipes.cs: AssetsRecipeStep"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Drivers/AsteriskSettingsDisplayDriver.cs: AsteriskSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskAriClient.cs: AsteriskAriClient"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskPjsipDialogTerminator.cs: AsteriskPjsipDialogTerminator"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskPjsipRealtimeCredentialStore.cs: AsteriskPjsipRealtimeCredentialStore"] = 1, // from main's #1594-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskRealtimeVoiceTenantEvents.cs: AsteriskRealtimeVoiceTenantEvents"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskSoftPhoneRegistrationConfigContributor.cs: AsteriskSoftPhoneRegistrationConfigContributor"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AzureAIInference/Drivers/AzureAIInferenceConnectionDisplayDriver.cs: AzureAIInferenceConnectionDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AzureAIInference/Handlers/AzureAIInferenceConnectionHandler.cs: AzureAIInferenceConnectionHandler"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Banking/AchOrigination/Services/AchOriginationRecorder.cs: AchOriginationRecorder"] = 1, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Bookings/Handlers/BookingOrderEventHandler.cs: BookingOrderEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Bookings/Services/BookingBalanceTenderProvider.cs: BookingBalanceTenderProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Cartesia/Drivers/CartesiaDeploymentDisplayDriver.cs: CartesiaDeploymentDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Checkout.BankDebits/Controllers/PartyBankAccountsController.cs: PartyBankAccountsController"] = 1, // from main's #1664-#1673 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Checkout/Services/CurrencySetupStep.cs: CurrencySetupStep"] = 1,
        ["src/Modules/CrestApps.OrchardCore.ContentFields/Indexes/AddressFieldIndexProvider.cs: AddressFieldIndexProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Handlers/CustomerCheckoutTaxProfileHandler.cs: CustomerCheckoutTaxProfileHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Handlers/CustomerMergeUserEvents.cs: CustomerMergeLoginFormEvent"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Handlers/CustomerMergeUserEvents.cs: CustomerMergeUserEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Handlers/LoyaltyOrderEventHandler.cs: LoyaltyOrderEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Handlers/ReferralHandlers.cs: ReferralOrderEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Dispatch/Mobile/FieldIntegrations.cs: InventoryFieldStockSource"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Dispatch/Reports/FieldServiceKpis.cs: FieldServiceKpiService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Drivers/CanadaDnclRegistrySettingsDisplayDriver.cs: CanadaDnclRegistrySettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Drivers/UsaFtcDncRegistrySettingsDisplayDriver.cs: UsaFtcDncRegistrySettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Services/CanadaDnclRegistry.cs: CanadaDnclRegistry"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Services/UsaFtcDncRegistry.cs: UsaFtcDncRegistry"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ElevenLabs/Drivers/ElevenLabsDeploymentDisplayDriver.cs: ElevenLabsDeploymentDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.FollowUps/Handlers/FollowUpContentHandler.cs: FollowUpContentHandler"] = 1, // from main's #1646 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.FollowUps/Workflows/FollowUpsWorkflowObserver.cs: FollowUpsWorkflowObserver"] = 1, // from main's #1646 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Geo.AzureMaps/AzureMapsProvider.cs: AzureMapsProvider"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Geo.AzureMaps/AzureMapsSettingsDisplayDriver.cs: AzureMapsSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Geo.GoogleMaps/GoogleMapsProvider.cs: GoogleMapsProvider"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Geo.GoogleMaps/GoogleMapsSettingsDisplayDriver.cs: GoogleMapsSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Geo/Recipes/GeoRecipes.cs: GeoDeploymentSource"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Geo/Recipes/GeoRecipes.cs: GeoRecipeStep"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Inventory/Services/InventoryAvailabilityProvider.cs: InventoryAvailabilityProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Inventory/Services/StockAlertService.cs: StockAlertService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Services/EstimateConversionTargetNames.cs: EstimateConversionTargetNames"] = 1, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Services/InvoicePaymentStates.cs: InvoicePaymentStates"] = 1, // from main's #1656 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.NLWeb/AI/VectorNLWebRetriever.cs: VectorNLWebRetriever"] = 1,
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Drivers/AzureOpenAIConnectionDisplayDriver.cs: AzureOpenAIConnectionDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Drivers/AzureSpeechDeploymentDisplayDriver.cs: AzureSpeechDeploymentDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Handlers/AzureOpenAIConnectionHandler.cs: AzureOpenAIConnectionHandler"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.OpenAI/Drivers/OpenAIProviderConnectionDisplayDriver.cs: OpenAIProviderConnectionDisplayDriver"] = 1, // from main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.OpenAI/Handlers/OpenAIProviderConnectionHandler.cs: OpenAIProviderConnectionHandler"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Orders/Customers/OrderAnonymizer.cs: OrderAnonymizer"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Customers/OrderCustomerMergeHandler.cs: OrderCustomerMergeHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Customers/OrderCustomerPrivacyHandler.cs: OrderCustomerPrivacyHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Handlers/GiftCardOrderEventHandler.cs: GiftCardOrderEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Handlers/OrderWebhookEventHandler.cs: OrderWebhookEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/CartCheckoutService.cs: CartCheckoutService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/DraftOrderService.cs: DraftOrderService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/OrderConfirmationEmailBuilder.cs: OrderConfirmationEmailBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/OrderDocumentBuilder.cs: OrderDocumentBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/OrderOperationsService.cs: OrderOperationsService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/OrderPayLinks.cs: OrderPayLinks"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/OrderRefundRecorder.cs: OrderRefundRecorder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/QuoteService.cs: QuoteService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.PayLater/Services/OfflinePaymentLookup.cs: OfflinePaymentLookup"] = 1,
        ["src/Modules/CrestApps.OrchardCore.PhoneNumbers.Verifications/Drivers/AbstractApiPhoneNumberVerificationSettingsDisplayDriver.cs: AbstractApiPhoneNumberVerificationSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.PhoneNumbers.Verifications/Drivers/TwilioPhoneNumberVerificationSettingsDisplayDriver.cs: TwilioPhoneNumberVerificationSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.PhoneNumbers.Verifications/Drivers/VeriphonePhoneNumberVerificationSettingsDisplayDriver.cs: VeriphonePhoneNumberVerificationSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.PhoneNumbers.Verifications/Services/AbstractApiPhoneNumberVerificationProvider.cs: AbstractApiPhoneNumberVerificationProvider"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.PhoneNumbers.Verifications/Services/TwilioPhoneNumberVerificationProvider.cs: TwilioPhoneNumberVerificationProvider"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.PhoneNumbers.Verifications/Services/VeriphonePhoneNumberVerificationProvider.cs: VeriphonePhoneNumberVerificationProvider"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Products/Drivers/ProductListingPartDisplayDriver.cs: ProductListingPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Products/Drivers/ProductPartDisplayDriver.cs: ProductPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Products/Feeds/ProductFeedBuilder.cs: ProductFeedBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Products/Indexing/ProductSearchIndexingService.cs: ProductSearchIndexingService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Products/Services/ProductSearchRouter.cs: ProductSearchRouter"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Proposals/Controllers/ProposalController.cs: ProposalController"] = 1, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Proposals/FollowUps/ProposalFollowUpHandler.cs: ProposalFollowUpHandler"] = 1, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Proposals/Services/ProposalScopes.cs: ProposalScopes"] = 1, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Proposals/Services/ProposalSigners.cs: ProposalSigners"] = 1, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Reports/Designer/Workflows/Activities/ExportReportTask.cs: ExportReportTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Reviews/Services/ReviewPhotoStore.cs: ReviewPhotoStore"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Seo/Audits/SeoAuditContentHandler.cs: SeoAuditContentHandler"] = 1, // from main's #1609-#1612 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Seo/IndexNow/IndexNowContentHandler.cs: IndexNowContentHandler"] = 1, // from main's #1609-#1612 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Seo/SchemaOrg/SchemaOrgContentSources.cs: SchemaOrgContentSources"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Shipping/Drivers/EasyPostSettingsDisplayDriver.cs: EasyPostSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Shipping/Services/EasyPostCarrierProvider.cs: EasyPostCarrierProvider"] = 1, // from main's #1582-#1628 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Signatures/Services/SignatureRequestAttachmentAccessProvider.cs: SignatureRequestAttachmentAccessProvider"] = 1, // from main's #1650 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Staff/Drivers/UserStaffDisplayDriver.cs: StaffUserEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Controllers/AccountPaymentMethodsController.cs: AccountPaymentMethodsController"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Drivers/StripeSettingsDisplayDriver.cs: StripeSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeConnectService.cs: StripeConnectService"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeOptionsConfiguration.cs: StripeOptionsConfiguration"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripePersonalDataContributor.cs: StripePersonalDataContributor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Workflows/StripeWorkflowNotifier.cs: StripeWorkflowNotifier"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Subscriptions/Drivers/ContentStepCheckoutFlowDisplayDriver.cs: ContentStepCheckoutFlowDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Subscriptions/Drivers/SubscriptionOnboardingSettingsDisplayDriver.cs: SubscriptionOnboardingSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Taxation/TaxJar/TaxJarSettings.cs: TaxJarOptionsConfiguration"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Taxation/TaxJar/TaxJarStartup.cs: TaxJarSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Telnyx/Controllers/TelnyxConnectController.cs: TelnyxConnectController"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Telnyx/Drivers/TelnyxSettingsDisplayDriver.cs: TelnyxSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Telnyx/Drivers/TelnyxSmsSettingsDisplayDriver.cs: TelnyxSmsSettingsDisplayDriver"] = 1, // from main's #1582-#1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Telnyx/Services/TelnyxOptionsConfigurations.cs: TelnyxOptionsConfigurations"] = 1, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Handlers/LinkedUserEventHandler.cs: LinkedUserEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Services/ChildTenantManager.cs: ChildTenantManager"] = 1,
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Services/TenantHierarchyPlatformService.cs: TenantHierarchyPlatformService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Agreements/TicketAgreementCoverageStep.cs: TicketAgreementCoverageStep"] = 1, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/DefaultTransactionCommandService.cs: DefaultTransactionCommandService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/DefaultTransactionReminderService.cs: DefaultTransactionReminderService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/PaymentReceiptTransactionPaymentHandler.cs: PaymentReceiptTransactionPaymentHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/PaymentsInFlight.cs: PaymentsInFlight"] = 1, // from main's #1656 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionCustomerPageService.cs: TransactionCustomerPageService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionPaymentReturnedHandler.cs: TransactionPaymentReturnedHandler"] = 1, // from main's #1656 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionReceiptBuilder.cs: TransactionReceiptBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionRefundHandler.cs: TransactionRefundHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionSettlementCheckoutHandler.cs: TransactionSettlementCheckoutHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Wizard/Contents/ContentWizardAccessPolicy.cs: ContentWizardAccessPolicy"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Wizard/Contents/ContentWizardHandler.cs: ContentWizardHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Wizard/Contents/ContentWizardStepDisplayDriver.cs: ContentWizardStepDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Wizard/Drivers/WizardPartDisplayDriver.cs: WizardPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Drivers/WorkOrderDisplayDriver.cs: WorkOrderDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Recipes/WorkOrdersRecipes.cs: WorkOrdersDeploymentSource"] = 1,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Recipes/WorkOrdersRecipes.cs: WorkOrdersRecipeStep"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Deployments/WorkforceSettingsDeploymentSource.cs: WorkforceSettingsDeploymentSource"] = 1,

        // Existing debt from main's #1332 (Payroll, Banking, Approvals, Income Tax, PDF), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Approvals.Core/Services/ApprovalNotificationObserver.cs: ApprovalNotificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Approvals.Core/Services/ApprovalTypeCatalog.cs: ApprovalTypeCatalog"] = 1,
        ["src/Core/CrestApps.OrchardCore.Approvals.Core/Services/BuiltInApproverRuleProviders.cs: PermissionApproverRuleProvider"] = 1,
        ["src/Core/CrestApps.OrchardCore.Approvals.Core/Services/BuiltInApproverRuleProviders.cs: RoleApproverRuleProvider"] = 1,
        ["src/Core/CrestApps.OrchardCore.Banking.Core/DirectDeposit/NachaPrenoteVerifier.cs: NachaPrenoteVerifier"] = 1,
        ["src/Core/CrestApps.OrchardCore.Banking.Core/Disbursements/Services/CheckDisbursementProvider.cs: CheckDisbursementObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Calculation/PayCalculationContextFactory.cs: PayCalculationContextFactory"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Calculation/PayCalculationSteps.cs: TaxesPayCalculationStep"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Canada/CanadaProvinceOfEmploymentBlockers.cs: CanadaProvinceOfEmploymentBlockers"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/Garnishments.cs: GarnishmentOrderHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/Garnishments.cs: GarnishmentStatementObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayDetailsChangedNotificationObserver.cs: PayDetailsChangedNotificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayProfileServices.cs: DefaultPayProfileService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunServices.cs: DefaultPayRunService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunServices.cs: PayRunApprovalTypeHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayStatementNotificationObserver.cs: PayStatementNotificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayStatementReviews.cs: PayReviewNotificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayStatementReviews.cs: PayStatementReviewService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollFilings.cs: PayrollFilingService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollNoticeObservers.cs: BankAccountChangedNotificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollNoticeObservers.cs: DepositReturnedNotificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollPayCodeSeeder.cs: PayCodeBaseUsage"] = 1,
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/IncomeTaxRules.cs: IncomeTaxRuleHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/TimeClockPayInputSource.cs: TimeClockPayInputSource"] = 1,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/TimeClockPaySetupUsage.cs: TimeClockPaySetupUsage"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Approvals/Workflows/ApprovalsWorkflowObserver.cs: ApprovalsWorkflowObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Banking/Disbursements/Services/DisbursementFileRecorder.cs: DisbursementFileRecorder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/DataSources/JournalEntriesDataSet.cs: JournalEntriesDataSet"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/DataSources/PayInputsDataSet.cs: PayInputsDataSet"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Drivers/GarnishmentOrderDisplayDriver.cs: GarnishmentOrderDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Drivers/PayProfileDisplayDriver.cs: PayProfileDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Services/MyPayPageBuilder.cs: MyPayPageBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Services/PayrollTaxFormDocuments.cs: PayrollTaxFormDocuments"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: AddPayInputTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: ApprovePayRunTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: CalculatePayRunTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: OpenPayRunTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: ProcessPayRunTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: RejectPayRunTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Workflows/PayrollTasks.cs: SubmitPayRunTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Recipes/PayrollCsvPipelineImporter.cs: PayrollCsvPipelineImporter"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Recipes/TimeClockRecipeStep.cs: TimeClockRecipeStep"] = 1,

        // Existing debt from main's #1331 (Invoicing and Billing), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Handlers/InvoiceHandler.cs: InvoiceHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/BillingServices.cs: BillingInvoiceHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultCreditNoteCommandService.cs: DefaultCreditNoteCommandService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultEstimateCommandService.cs: DefaultEstimateCommandService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceCommandService.cs: DefaultInvoiceCommandService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceSender.cs: DefaultInvoiceSender"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceStatementService.cs: DefaultInvoiceStatementService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultLateFeeService.cs: DefaultLateFeeService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultRecurringPlanService.cs: DefaultRecurringPlanService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceAutoCharge.cs: InvoiceAutoCharge"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceDocumentBuilder.cs: InvoiceDocumentBuilder"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceObserverNotifier.cs: InvoiceObserverNotifier"] = 1,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceScheduleStarter.cs: InvoiceScheduleStarter"] = 1,
        ["src/Core/CrestApps.OrchardCore.Transactions.Core/Services/TransactionLedgerPortability.cs: TransactionLedgerExporter"] = 1,
        ["src/Core/CrestApps.OrchardCore.Transactions.Core/Services/TransactionLedgerPortability.cs: TransactionLedgerImporter"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Services/CustomerPartyTaxProfileProvider.cs: CustomerPartyTaxProfileProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Customers/Services/StoreCreditCustomerCreditService.cs: StoreCreditCustomerCreditService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/DeferredDebts/DeferredDebtInvoicing.cs: DeferredDebtInvoiceBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/DeferredDebts/DeferredDebtInvoicing.cs: DeferredDebtInvoiceHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Drivers/InvoiceDisplayDriver.cs: InvoiceDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderDocuments.cs: InvoicingOrderDocumentSender"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderDocuments.cs: OrderDocumentBridge"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderDocuments.cs: OrderDocumentEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderDocuments.cs: OrderEstimateObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderInvoicing.cs: OrderBalanceInvoiceHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderInvoicing.cs: OrderInvoiceBuilder"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Services/DocumentLinesEditorContext.cs: DocumentLinesEditorContext"] = 1,
        ["src/Modules/CrestApps.OrchardCore.PayLater/Drivers/OfflinePaymentConfirmationDisplayDriver.cs: OfflinePaymentConfirmationDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.PayLater/Drivers/PayLaterSettingsDisplayDriver.cs: PayLaterSettingsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.PayLater/Services/PayLaterDueDateResolver.cs: PayLaterDueDateResolver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Drivers/TransactionDetailDisplayDriver.cs: TransactionDetailDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/PartyCollectionSettingsFeature.cs: AccountCollectionSettingsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/PartyCollectionSettingsFeature.cs: CustomerCollectionSettingsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/DefaultSavedPaymentMethodChargeService.cs: DefaultSavedPaymentMethodChargeService"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionCreditSettlement.cs: TransactionCreditSettlement"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionPayLinkService.cs: TransactionPayLinkService"] = 1,

        // Existing debt from main's #1330 (help desk), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Handlers/TicketSettingsRecordHandler.cs: TicketSettingsRecordHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketAccessService.cs: DefaultTicketAccessService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketService.cs: DefaultTicketService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/TicketApprovalStarter.cs: TicketApprovalStarter"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/TicketEmailObserver.cs: TicketEmailObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/TicketProblemObserver.cs: TicketProblemObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/TicketRecordSource.cs: TicketRecordSource"] = 1,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/TicketServiceLevelObserver.cs: TicketServiceLevelObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Agreements/Services/AgreementAccountManagerNotifier.cs: AgreementAccountManagerNotifier"] = 1,
        ["src/Modules/CrestApps.OrchardCore.ContentAccessControl/Indexes/ContentAccessRoleIndexProvider.cs: ContentAccessRoleIndexProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.KnowledgeBase/Migrations/KnowledgeBaseMigrations.cs: KnowledgeBaseMigrations"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/AI/TicketAssistant.cs: TicketAssistant"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/AI/TriageTicketTask.cs: TriageTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Controllers/TicketBoardsController.cs: TicketBoardsController"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Controllers/TicketsController.cs: TicketsController"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Drivers/TicketPartDisplayDriver.cs: TicketPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Drivers/TicketPartSettingsDisplayDriver.cs: TicketPartSettingsDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Integrations/TicketPersonalDataContributor.cs: TicketPersonalDataContributor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Notifications/TicketNotificationObserver.cs: TicketNotificationObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalAccess.cs: TicketPortalAccess"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Reports/TicketAccountHealthReport.cs: TicketAccountHealthReport"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Reports/TicketReportData.cs: TicketReportData"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Services/TicketFilesViewComponent.cs: TicketFilesViewComponent"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/WorkOrders/CreateTicketWorkOrderTask.cs: CreateTicketWorkOrderTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: AddTicketNoteTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: AddTicketReplyTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: AssignTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: CheckTicketServiceLevelTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: CreateTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: EscalateTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: FindTicketsTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: GetTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: LinkTicketsTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: NotifyTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketTasks.cs: UpdateTicketTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Workflows/TicketWorkflowServices.cs: TicketTimeElapsedScanner"] = 1,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Migrations/ServiceAgreementsMoveStep.cs: ServiceAgreementsMoveStep"] = 1,
        // Existing debt from main's #1338 (Fulfillment Partners), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Fulfillment.Core/Handlers/FulfillmentOrderEventHandler.cs: FulfillmentOrderEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Fulfillment/Services/FulfillmentNotificationHandler.cs: FulfillmentNotificationHandler"] = 1,
        // Existing debt from main's #1335 (MCP file providers), baselined when PR #1319 merged main; the named provider
        // factories take the service provider by design. Remove as it is paid down.
        ["src/Modules/CrestApps.OrchardCore.AI.Mcp/Services/DefaultMcpFileProviderResolver.cs: DefaultMcpFileProviderResolver"] = 1,
        // Existing debt from main's #1351 (protected files in Azure Blob Storage) and #1356 (US state and local payroll
        // taxes), baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollHomeJurisdictions.cs: PayrollHomeJurisdictionResolver"] = 1,
        // Existing debt from main's #1360 (Taxation returns and e-filing), baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/EFiling.cs: TaxReturnEFileTargetProvider"] = 1,
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/TaxReturns.cs: TaxReturnService"] = 1,

        // Existing debt from main's #1343 (Learning), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Accounts.Core/Services/DefaultAccountInvitationService.cs: DefaultAccountInvitationService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/CertificateHolderResolver.cs: CertificateHolderResolver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/CertificationObservers.cs: CertificationEnrollmentObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/CertificationObservers.cs: CertificationSkillsObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/CompetencyEnrollmentObserver.cs: CompetencyEnrollmentObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/DefaultEducationCreditService.cs: DefaultEducationCreditService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/EducationCreditEnrollmentObserver.cs: EducationCreditEnrollmentObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Classes.Core/Services/ClassObservers.cs: ClassAttendanceObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Classes.Core/Services/ClassObservers.cs: ClassEnrollmentObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Classes.Core/Services/ClassSessionCalendarEventSource.cs: ClassSessionCalendarEventSource"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Classes.Core/Services/ClassSessionCancelledObserver.cs: ClassSessionCancelledObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Classes.Core/Services/ClassShiftSegmentObserver.cs: ClassShiftSegmentObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Classes.Core/Services/ClassShiftSegmentPlanner.cs: ClassShiftSegmentPlanner"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Commerce.Core/Services/DefaultLicensePoolService.cs: DefaultLicensePoolService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Commerce.Core/Services/DefaultLicensePoolService.cs: LicenseSeatInvitationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Services/PeopleReleaseRule.cs: PeopleReleaseRule"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Credentials.Core/Rules/CredentialCertificationObserver.cs: CredentialCertificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Credentials.Core/Services/CredentialAwardEraser.cs: CredentialAwardEraser"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Credentials.Core/Services/CredentialRecipientResolver.cs: CredentialRecipientResolver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Credentials.Core/Services/DefaultCredentialAwardService.cs: DefaultCredentialAwardService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Services/DefaultLearningPathService.cs: DefaultLearningPathService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Services/DefaultRequiredLearningService.cs: DefaultRequiredLearningService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Services/ProgramsObservers.cs: ProgramsEnrollmentObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Services/ProgramsObservers.cs: RequiredLearningCertificationObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Services/ProgramsObservers.cs: RequiredLearningPathObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Targets/RequiredLearningTargets.cs: CertificationPathRequiredLearningTarget"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Targets/RequiredLearningTargets.cs: CourseRequiredLearningTarget"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Targets/RequiredLearningTargets.cs: LearningPathRequiredLearningTarget"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Services/XapiAuthenticator.cs: XapiAuthenticator"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Xapi.Core/Services/XapiStatementService.cs: XapiStatementService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Scheduling.Core/Services/DefaultAppointmentService.cs: DefaultAppointmentService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Users.Core/Cohorts/CohortUserEventHandler.cs: CohortUserEventHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.AI/Services/EssayScoringAssistant.cs: EssayScoringAssistant"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleImportHandler.cs: MoodleImportHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleSourceRowFilter.cs: MoodleSourceRowFilter"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Certifications/Handlers/CertificationPathCatalogHandler.cs: CertificationPathCatalogHandler"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Certifications/Services/CertificationNotificationObserver.cs: CertificationNotificationObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Certifications/Services/CertificationReviewActionProvider.cs: CertificationReviewActionProvider"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Commerce/Migrations/LearningPathProductMigrations.cs: LearningPathProductMigrations"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Commerce/Services/LearningPurchaseProcessor.cs: LearningPurchaseProcessor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Credentials/Drivers/CredentialDefinitionPartDisplayDriver.cs: CredentialDefinitionPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Credentials/Services/ContentCredentialDefinitionCatalog.cs: ContentCredentialDefinitionCatalog"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Programs/Reports/LearningProgramsDataSource.cs: LearningProgramsDataSource"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Programs/Services/LearningPathCompetenciesObserver.cs: LearningPathCompetenciesObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Programs/Services/LearningPathCreditsObserver.cs: LearningPathCreditsObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Programs/Services/ProgramsNotificationObserver.cs: ProgramsNotificationObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Programs/Services/ProgramsPersonalDataContributor.cs: ProgramsPersonalDataContributor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning/Cohorts/CohortLearningSync.cs: CohortLearningSync"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning/Drivers/CourseItemPartDisplayDriver.cs: CourseItemPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning/Notifications/EnrollmentApprovers.cs: EnrollmentApprovers"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Users/Controllers/UserNotificationsController.cs: UserNotificationsController"] = 1,

        // Existing debt from main's #1379-#1390 (Surveys, email channel and AI email automation, Payroll, Learning on Surveys),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Learning.Assessments.Core/Services/QuizResponseGradingQueueSource.cs: QuizResponseGradingQueueSource"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/CertificationObservers.cs: CertificationSurveyObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Surveys/LearningEnrollmentAccessRule.cs: LearningEnrollmentAccessRule"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Surveys/LearningSurveyResultObserver.cs: LearningSurveyResultObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Surveys/LearningSurveyService.cs: LearningSurveyService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Surveys.Core/AnonymousCompletionsAccessEndedObserver.cs: AnonymousCompletionsAccessEndedObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Access/AudienceRule.cs: AudienceRule"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Access/SurveyAnonymousDays.cs: SurveyAnonymousDays"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Access/SurveyAnonymousGroups.cs: SurveyAnonymousGroups"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Access/SurveyStartCheck.cs: SurveyStartCheck"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Formulas/SurveyExpressionFunctionCatalog.cs: SurveyExpressionFunctionCatalog"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Indexes/SurveyAnswerIndexProvider.cs: SurveyAnswerIndexProvider"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SiteCultureWeekStartProvider.cs: SiteCultureWeekStartProvider"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyQuotaService.cs: SurveyQuotaService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyResponseService.cs: SurveyResponseService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Services/SurveyRespondentNames.cs: SurveyRespondentNames"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning/Drivers/CoursePartDisplayDriver.cs: CoursePartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyInvitationLinkController.cs: SurveyInvitationLinkController"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyResponsesController.cs: SurveyResponsesController"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyRunnerController.cs: SurveyRunnerController"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/DataSources/SurveyDataSetAccess.cs: SurveyDataSetAccess"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Drivers/SurveyAccessDisplayDriver.cs: SurveyAccessDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/PersonalData/SurveysPersonalDataContributor.cs: SurveysPersonalDataContributor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Reports/SurveyParticipationReport.cs: SurveyParticipationReport"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Reports/SurveyReportData.cs: SurveyReportData"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Reports/SurveyReportFilterDisplayDriver.cs: SurveyReportFilterDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Services/CaptchaRule.cs: CaptchaRule"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Webhooks/SurveysWebhookObserver.cs: SurveysWebhookObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/CloseSurveyTask.cs: CloseSurveyTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/CreateSurveyLinkTask.cs: CreateSurveyLinkTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/GrantSurveyOverrideTask.cs: GrantSurveyOverrideTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/OpenSurveyTask.cs: OpenSurveyTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/RegradeSurveyResponseTask.cs: RegradeSurveyResponseTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/SendSurveyInvitationTask.cs: SendSurveyInvitationTask"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/SurveysWorkflowObserver.cs: SurveysWorkflowObserver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Workflows/VoidSurveyResponseTask.cs: VoidSurveyResponseTask"] = 1,
        // Existing debt from main's #1334 (AI agents), #1369 (mailing lists), #1499 (required certifications) and
        // #1503-#1525 (Bookings, whose store moved to Bookings.Core), baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Bookings.Core/Services/BookingStores.cs: BookingStore"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Services/ProgramsObservers.cs: RequiredLearningCertificateHeldObserver"] = 1,
        ["src/Core/CrestApps.OrchardCore.Learning.Programs.Core/Targets/RequiredLearningTargets.cs: CertificationHeldRequiredLearningTarget"] = 1,
        ["src/Core/CrestApps.OrchardCore.MailingLists.Core/Services/MailingListConsentSource.cs: MailingListConsentSource"] = 1,
        ["src/Core/CrestApps.OrchardCore.MailingLists.Core/Services/MailingListEmailPreferenceSource.cs: MailingListEmailPreferenceSource"] = 1,
        ["src/Core/CrestApps.OrchardCore.Skills.Core/Handlers/RequiredCertificationCatalogHandler.cs: RequiredCertificationCatalogHandler"] = 1,
        ["src/Core/CrestApps.OrchardCore.Skills.Core/Services/DefaultCertificationComplianceService.cs: DefaultCertificationComplianceService"] = 1,
        ["src/Core/CrestApps.OrchardCore.Skills.Core/Services/SkillsDailyCheck.cs: SkillsDailyCheck"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Editors/FormValuesModelUpdater.cs: FormValuesModelUpdater"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Profiles/AIRunningAssistantGuard.cs: AIRunningAssistantGuard"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/RecordTools/DeleteRecordTool.cs: DeleteVisitor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/RecordTools/GetRecordTool.cs: GetVisitor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/RecordTools/ListRecordsTool.cs: ListVisitor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/RecordTools/SaveRecordTool.cs: SaveVisitor"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIAgentUpgradeMigrations.cs: AIAgentUpgradeMigrations"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Bookings/Drivers/BookingPartDisplayDriver.cs: BookingPartDisplayDriver"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Bookings/Handlers/BookingHoldPaymentGate.cs: BookingHoldPaymentGate"] = 1,
        ["src/Modules/CrestApps.OrchardCore.ServiceLevels/AI/ServiceLevelTimerDescriber.cs: ServiceLevelTimerDescriber"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Skills/Drivers/RequiredCertificationDisplayDriver.cs: RequiredCertificationDisplayDriver"] = 1,
    };

    /// <summary>
    /// The remaining places that inject a collection and take the first element, with the reason each is not one
    /// of the optional contracts above. Adding to this list is a decision, not a formality.
    /// </summary>
    private static readonly DependencyInjectionException[] _optionalEnumerableExceptions =
    [
        new DependencyInjectionException(
            "_contractsWithNullObjectDefaults",
            "Only the contracts listed in that array are guarded; every other collection injection is out of this rule's scope until it, too, is given a default."),
    ];

    [Fact]
    public void SourceCode_DoesNotResolveItsCollaboratorsFromTheContainer()
    {
        // Arrange
        var violations = FindServiceLocators().Where(violation => !_knownServiceLocators.ContainsKey(violation)).ToList();

        // Assert
        AssertNoViolations(
            ServiceProviderRule,
            violations,
            "Inject the collaborator itself. When it is genuinely optional, register a null-object default in the " +
            "feature that declares the contract and replace it in the feature that implements it; when taking the " +
            "container is unavoidable, add the type to the exception list with the reason.");
    }

    [Fact]
    public void EveryKnownServiceLocator_StillTakesTheContainer()
    {
        // Arrange
        var actual = FindServiceLocators().Distinct(StringComparer.Ordinal).ToDictionary(violation => violation, _ => 1, StringComparer.Ordinal);

        // Assert
        Ratchet.AssertNothingStale(actual, _knownServiceLocators, $"{nameof(DependencyInjectionArchitectureTests)}.{nameof(_knownServiceLocators)}");
    }

    private static List<string> FindServiceLocators()
    {
        var violations = new List<string>();

        foreach (var file in EnumerateInScopeSourceFiles())
        {
            var source = Ratchet.ReadAllText(file);

            if (!source.Contains("IServiceProvider", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in _constructorRegex.Matches(source))
            {
                if (!_serviceProviderParameterRegex.IsMatch(match.Groups["parameters"].Value))
                {
                    continue;
                }

                var typeName = match.Groups["name"].Value;

                if (IsExcepted(typeName, _serviceProviderExceptions))
                {
                    continue;
                }

                violations.Add($"{file.RelativePath}: {typeName}");
            }
        }

        return violations;
    }

    [Fact]
    public void ContractsWithNullObjectDefaults_AreInjectedDirectly_NotScannedFor()
    {
        // Arrange
        var files = EnumerateInScopeSourceFiles();
        var violations = new List<string>();

        // Act
        foreach (var file in files)
        {
            var source = Ratchet.ReadAllText(file);

            foreach (var contract in _contractsWithNullObjectDefaults)
            {
                if (source.Contains($"IEnumerable<{contract}>", StringComparison.Ordinal))
                {
                    violations.Add($"{file.RelativePath}: IEnumerable<{contract}>");
                }

                if (source.Contains($"GetService<{contract}>", StringComparison.Ordinal))
                {
                    violations.Add($"{file.RelativePath}: GetService<{contract}>()");
                }
            }
        }

        // Assert
        AssertNoViolations(
            OptionalEnumerableRule,
            violations,
            "These contracts have a null-object default, so the collaborator is always resolvable. Take it as a " +
            "plain constructor parameter and delete the null check that went with the scan.");
    }

    [Fact]
    public void EveryException_NamesTheReasonItIsAnException()
    {
        // Assert
        // An exception list that is allowed to grow without reasons stops being a record of decisions and becomes
        // a place to put anything that fails.
        Assert.All(
            _serviceProviderExceptions.Concat(_optionalEnumerableExceptions),
            exception =>
            {
                Assert.False(string.IsNullOrWhiteSpace(exception.TypeName));
                Assert.False(string.IsNullOrWhiteSpace(exception.Reason));
                Assert.True(exception.Reason.Length > 40, $"The reason recorded for '{exception.TypeName}' is too short to be one.");
            });
    }

    // An authorization handler resolves what it checks lazily: the authorization service constructs every handler, so an
    // injected collaborator that authorizes would close a construction cycle (AGENTS.md).
    private static bool IsExcepted(string typeName, DependencyInjectionException[] exceptions)
        => exceptions.Any(exception => string.Equals(exception.TypeName, typeName, StringComparison.Ordinal))
            || typeName.EndsWith("ScopeContext", StringComparison.Ordinal)
            || typeName.EndsWith("BackgroundTask", StringComparison.Ordinal)
            || typeName.EndsWith("Hub", StringComparison.Ordinal)
            || typeName.EndsWith("AuthorizationHandler", StringComparison.Ordinal);

    private static void AssertNoViolations(string rule, List<string> violations, string guidance)
    {
        if (violations.Count == 0)
        {
            return;
        }

        var message = new StringBuilder()
            .AppendLine($"{rule} — {violations.Count} violation(s):")
            .AppendLine();

        foreach (var violation in violations.OrderBy(violation => violation, StringComparer.Ordinal))
        {
            message.Append("    ").AppendLine(violation);
        }

        message.AppendLine().AppendLine(guidance);

        Assert.Fail(message.ToString());
    }

    private static List<Ratchet.SourceFile> EnumerateInScopeSourceFiles()
        => Ratchet.EnumerateFiles("src").ToList();

    private sealed record DependencyInjectionException(string TypeName, string Reason);
}
