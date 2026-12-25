namespace CrestApps.OrchardCore.Tests.Architecture;

public sealed partial class TestConventionTests
{
    /// <summary>
    /// The test classes that were neither sealed nor abstract when the ratchet was set, keyed by file and class. Delete
    /// an entry when the class is sealed; never add one.
    /// </summary>
    private static readonly Dictionary<string, int> _knownUnsealedTestClasses = new(StringComparer.Ordinal)
    {
        ["tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/AgentAllowedQueueIndexProviderTests.cs: AgentAllowedQueueIndexProviderTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/ContactCenterHandoffQueueOptionsProviderTests.cs: ContactCenterHandoffQueueOptionsProviderTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/VoiceAgentHandoffServiceTests.cs: VoiceAgentHandoffServiceTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: AliasPartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: ArchiveLaterPartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: AutoroutePartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: BooleanFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: CommonContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: ContentImportManagerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: DateFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: HtmlBodyPartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: HtmlFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: LinkFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: LiquidPartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: LocalizationSetContentPickerFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: MarkdownBodyPartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: MarkdownFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: MediaFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: MultiTextFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: NumberFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: PublishLaterPartContentImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: TaxonomyFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: TextFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: UserPickerFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ContentImportManagerTests.cs: YoutubeFieldImportHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/HandoffContainmentAggregatorTests.cs: HandoffContainmentAggregatorTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/OmnichannelHandoffHelperTests.cs: OmnichannelHandoffHelperTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/SubjectDispositionGuidanceTests.cs: SubjectDispositionGuidanceTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/TransferToAgentToolTests.cs: TransferToAgentToolTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/LeastLoadedSmsRoutingStrategyTests.cs: LeastLoadedSmsRoutingStrategyTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/MessagingConversationAuthorizationHandlerTests.cs: MessagingConversationAuthorizationHandlerTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/NumberRouteRouterTests.cs: NumberRouteRouterTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/RoutedQueueRouterTests.cs: RoutedQueueRouterTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsAgentAvailabilityServiceTests.cs: SmsAgentAvailabilityServiceTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsAgentHandoffServiceTests.cs: SmsAgentHandoffServiceTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsConversationAssignmentTests.cs: SmsConversationAssignmentTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsConversationServiceTests.cs: SmsConversationServiceTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsDispatcherTests.cs: SmsDispatcherTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsInboundProcessorTests.cs: SmsInboundProcessorTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsRoutedReassignmentServiceTests.cs: SmsRoutedReassignmentServiceTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsSendDirectTests.cs: SmsSendDirectTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Products/ProductTaxableItemProviderTests.cs: ProductTaxableItemProviderTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Subscriptions/CreateSubscriptionResponseTests.cs: CreateSubscriptionResponseTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Subscriptions/CreateWebhookEndpointDispatchTests.cs: CreateWebhookEndpointDispatchTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Subscriptions/SubscribedTenantWorkflowEventTests.cs: SubscribedTenantWorkflowEventTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Subscriptions/SubscriptionsFeatureDependencyTests.cs: SubscriptionsFeatureDependencyTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/Sms/TelnyxSmsWebhookParserTests.cs: TelnyxSmsWebhookParserTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Transactions/TransactionStateMachineTests.cs: TransactionStateMachineTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Validation/ActivityQueueHandlerValidationTests.cs: ActivityQueueHandlerValidationTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Validation/CatalogEntryValidationTests.cs: CatalogEntryValidationTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Validation/DialerProfileHandlerValidationTests.cs: DialerProfileHandlerValidationTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Validation/OmnichannelChannelEndpointHandlerCanonicalizationTests.cs: OmnichannelChannelEndpointHandlerCanonicalizationTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Validation/SubjectActionHandlerValidationTests.cs: SubjectActionHandlerValidationTests"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Validation/ValidationOwnershipArchitectureTests.cs: ValidationOwnershipArchitectureTests"] = 1,
    };

    /// <summary>
    /// The test files that called Task.Delay when the ratchet was set, with their number of calls. Lower a count or
    /// delete an entry as delays are replaced; never add one or raise a count.
    /// </summary>
    private static readonly Dictionary<string, int> _knownDelays = new(StringComparer.Ordinal)
    {
        ["tests/CrestApps.OrchardCore.Agreements.IntegrationTests/ProposalTests.cs"] = 1, // from main's #1666-#1672 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Banking.IntegrationTests/OriginSettingsUpgradeTests.cs"] = 1, // from main's #1651 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Commerce.IntegrationTests/WebhookDeliveryTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.ContactCenter.DistributedTests/TwoNodeRedisBackplaneTests.cs"] = 2,
        ["tests/CrestApps.OrchardCore.PlaywrightTests/Banking/BankAccountStalePageTests.cs"] = 1, // from main's #1673 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/Infrastructure/InMemoryTelephonyProvider.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/Infrastructure/SoftPhoneBrowserTest.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/Infrastructure/TestVoicemailInbox.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneBridgedDialTests.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneBridgedTransferTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneConferenceFollowUpTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneDialerLegTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneExtensionNameTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneInCallControlsTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneIncomingExtensionRingTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneKeypadExtensionTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneTelnyxSendAudioTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SoftPhoneTransferNameSearchTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Telephony.PlaywrightTests/SupervisorDashboardInterventionTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests/ChildTenantWorkflowTests.cs"] = 2, // from main's #1652 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests/LinkedSessionTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests/SecurityFlowTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.TenantHierarchy.IntegrationTests/TenantHierarchyTestHost.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Testing/OrchardTestHost.cs"] = 1, // from main's #1637-#1656 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Tests/AI/A2A/A2ARequestHandlerTests.cs"] = 1, // from main's #1635 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Tests/Abstractions/BackgroundWorkPacerTests.cs"] = 5,
        ["tests/CrestApps.OrchardCore.Tests/AchOrigination/AchReturnServiceTests.cs"] = 1, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Tests/AchOrigination/StubAchFileTransport.cs"] = 1, // from main's #1651 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Tests/Checkout/SavedPaymentMethodStoreSqliteTests.cs"] = 1, // from main's #1649-#1673 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Tests/Disbursements/DisbursementSettleRaceTests.cs"] = 3, // from main's #1651 when PR #1319 merged main; lower as it is paid down
        ["tests/CrestApps.OrchardCore.Tests/Dispatch/DispatchKit.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/AI/Api/CustomLlmChatClientTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/ContactCenterShutdownDrainTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/DirectRingTimeoutBackgroundTaskTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/ContactCenter/QueueTreatmentBackgroundTaskTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/CrestApps.OrchardCore.ContentTransfer/ImportRunSupervisorTests.cs"] = 3,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Managements/Migrations/OmnichannelActivityBatchIndexMigrationsTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Managements/Migrations/OmnichannelContactsMigrationsTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/AIVoiceCallShutdownTests.cs"] = 3,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/AIVoiceSessionTrackerTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/CallToolTimeLimitTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/CallerKeyBufferTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeCallCompletionRunnerTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.BargeIn.cs"] = 5,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.Guardrails.cs"] = 3,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.ProfileSwitch.cs"] = 8,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.SessionFailure.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.Shutdown.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.Usage.cs"] = 3,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.Voicemail.cs"] = 11,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Omnichannel/Voice/RealtimeVoiceConversationRunnerTests.cs"] = 39,
        ["tests/CrestApps.OrchardCore.Tests/Modules/Reports/Designer/ReportDesignerTestHelpers.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Omnichannel/Messaging/SmsFirstResponseSlaBackgroundTaskTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Telemetry/AI/AIModuleTelemetryTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/AsteriskRealtimeIngestionDrainerTests.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/AsteriskRealtimeIngestionWriterTests.cs"] = 5,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/TelephonyCommandExecutorTests.cs"] = 3,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/TelephonyInteractionStoreDatabaseBusyTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/TelnyxContactCenterVoiceMediaSessionTests.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Tests/Telephony/TelnyxMediaStreamReconnectTests.cs"] = 2,

        // Existing debt from main's #1332 (Payroll, Banking, Approvals, Income Tax, PDF), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["tests/CrestApps.OrchardCore.Tests/Disbursements/DisbursementReviewFixesTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Disbursements/DisbursementsTestContext.cs"] = 1,

        // Existing debt from main's #1331 (Invoicing and Billing), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["tests/CrestApps.OrchardCore.Tests/Invoicing/InvoiceNumberingTests.cs"] = 1,
        // Existing debt from main's #1338 (Fulfillment Partners), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["tests/CrestApps.OrchardCore.Tests/Fulfillment/FulfillmentSenderTests.cs"] = 1,

        // Existing debt from main's #1343 (Learning), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["tests/CrestApps.OrchardCore.Learning.IntegrationTests/LearningTutorRetrievalTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Learning.IntegrationTests/LtiDeepLinkingTests.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Learning.IntegrationTests/LtiServicesTests.cs"] = 2,
        ["tests/CrestApps.OrchardCore.Learning.IntegrationTests/ReadPathTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Learning.IntegrationTests/TimeOffLedgerCopyStartTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Learning/Classes/ClassRegistrationTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Learning/Lti/LtiReplayRound9Tests.cs"] = 1,

        // Existing debt from main's #1379-#1390 (Surveys, email channel and AI email automation, Payroll, Learning on Surveys),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["tests/CrestApps.OrchardCore.Tests/Doubles/SlowReadDistributedCache.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Surveys/Extras/SurveyInvitationDeliveryTests.cs"] = 5,
        // Existing debt from main's #1410-#1555 (AI tools and agents, mailing lists, waivers, Bookings, Memberships and Skills),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["tests/CrestApps.OrchardCore.Learning.IntegrationTests/KeyedHashKeyTenantStartTests.cs"] = 1,
        ["tests/CrestApps.OrchardCore.Tests/Transactions/LatePayments/UnansweredChargeTests.cs"] = 1, // from main's #1655-#1674 when PR #1319 merged main; lower as it is paid down
    };
}
