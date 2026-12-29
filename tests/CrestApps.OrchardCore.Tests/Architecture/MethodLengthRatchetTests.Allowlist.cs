namespace CrestApps.OrchardCore.Tests.Architecture;

public sealed partial class MethodLengthRatchetTests
{
    /// <summary>
    /// The methods over the limit when the ratchet was set, keyed by file and method name, with their length in lines.
    /// Lower a length or delete an entry as methods are split; never add one or raise a length.
    /// </summary>
    private static readonly Dictionary<string, int> _known = new(StringComparer.Ordinal)
    {
        ["src/Abstractions/CrestApps.OrchardCore.Calendars.Abstractions/Recurrence/RecurrenceRule.cs: TryParse"] = 207,
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/DataSourceIndexingService.cs: IndexSpecificDocumentsCoreAsync"] = 170, // raised for main's #1330 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/DataSourceIndexingService.cs: SyncDataSourceDocumentsAsync"] = 196, // raised for main's #1330 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Ach.Core/Services/AchFileWriter.cs: WriteBatch"] = 161, // from main's #1645-#1651 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.AgenticCommerce.Core/Services/AgentCheckoutService.cs: PayAsync"] = 166,
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementBalanceService.cs: CalculateAsync"] = 158, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Agreements.Core/Services/EntitlementCalculator.cs: Calculate"] = 290, // from main's #1648 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchFileService.cs: CreateAsync"] = 173, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/BankDebits/Services/BankDebitService.cs: SubmitAsync"] = 156, // from main's #1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Calendars.Core/ICalendar/ICalendarReader.cs: Read"] = 171,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutEngine.cs: BeginObligationAsync"] = 217, // from main's #1656-#1665 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityReservationService.Claim.cs: ClaimConnectedCallAsync"] = 168,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityReservationService.Expiry.cs: ReleaseAsync"] = 267,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityReservationService.cs: CompensateAsync"] = 163,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityReservationService.cs: ReserveAsync"] = 166, // raised for main's #1658 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterCallCommandService.cs: AcceptInboundOfferAsync"] = 252,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterMonitoringService.Supervision.cs: SwitchModeAsync"] = 177,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterRecordingService.cs: SetStateAsync"] = 161,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterSupervisorInterventionService.TakeOver.cs: TakeOverAsync"] = 153,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/DialerAttemptFinalizer.cs: FinalizeAsync"] = 152,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/DialerPacingScheduler.cs: RunAsync"] = 224,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ProviderVoiceEventService.Answer.cs: StageAnsweredOutboundBridgeAsync"] = 167,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ProviderVoiceEventService.cs: IngestCoreAsync"] = 279,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ProviderVoiceOfferSynchronizationService.cs: ReconcileEndedOfferAsync"] = 228,
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/Http/DataConnectorHttpClient.cs: SendWithRetriesAsync"] = 156,
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/Services/DataSetRefreshService.cs: ImportAsync"] = 169,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceDocumentBuilder.cs: BuildAsync"] = 188, // from main's #1650-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingConversationTransferService.cs: TransferAsync"] = 156,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingInboundProcessor.cs: ProcessLockedAsync"] = 173, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Pumps.cs: PumpAssistantAudioAsync"] = 465,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.cs: RunCoreAsync"] = 187, // raised for main's #1588-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Conclusion.cs: ConcludeAsync"] = 350,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.Handoff.cs: PerformVoiceHandoffAsync"] = 170,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.cs: OnAnsweredAsync"] = 219,
        ["src/Core/CrestApps.OrchardCore.Outreach.Core/Services/OutreachBatchProcessor.cs: ProcessBatchAsync"] = 174, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Designer/ReportDesignDocumentBuilder.Crosstab.cs: BuildCrosstab"] = 214,
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Designer/ReportQueryEngine.Aggregates.cs: AggregateInSourceAsync"] = 232,
        ["src/Core/CrestApps.OrchardCore.Scheduling.Core/Services/DefaultSchedulingAvailabilityService.cs: FindSlotsAsync"] = 191,
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/DefaultInstallmentPlanService.cs: ChargeAsync"] = 166, // from main's #1582-#1671 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/DefaultInstallmentPlanService.cs: CreatePlanAsync"] = 217, // raised for main's #1582-#1671 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxContactCenterVoiceProvider.cs: ConnectToAgentAsync"] = 153,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxOutboundBridgeOrchestrator.cs: AdvanceAsync"] = 295,
        ["src/Core/CrestApps.OrchardCore.TimeTracker.Core/Services/DefaultTimeTrackerService.cs: InsertAsync"] = 152, // from main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.TimeTracker.Core/Services/DefaultTimeTrackerService.cs: SyncAsync"] = 201, // raised for main's #1648-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Waivers.Core/Services/WaiverSignatureService.cs: SignAsync"] = 194, // from main's #1650 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultSchedulePlanningService.cs: PublishAsync"] = 202,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultTimeClockService.cs: PunchAsync"] = 167,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultTimesheetCalculator.cs: Calculate"] = 204,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/ApiKeys/SaveAIApiKeyTool.cs: InvokeCoreAsync"] = 158, // from main's #1590-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Contents/CreateOrUpdateContentTool.cs: InvokeCoreAsync"] = 258, // raised for main's #1590-#1663 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Tenants/SetupTenantTool.cs: InvokeCoreAsync"] = 210, // raised for main's #1590-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/AIProfileDocumentsDisplayDriver.cs: UpdateAsync"] = 154,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/AIProfileTemplateDocumentsDisplayDriver.cs: UpdateAsync"] = 151,
        ["src/Modules/CrestApps.OrchardCore.AI/Endpoints/Api/ApiAICompletionEndpoint.cs: HandleAsync"] = 223, // raised for main's #1704 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIChatSessionPromptDataMigrations.cs: Create"] = 160,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIDeploymentIndexMigrations.cs: ImportLegacyDeploymentsAsync"] = 168,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIDeploymentV1DocumentMigrations.cs: ImportLegacyDeploymentsAsync"] = 155,
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingCredits.cs: CreditAsync"] = 172, // from main's #1655 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingPayments.cs: FollowChargeAsync"] = 197, // from main's #1655-#1679 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingService.cs: EnsureAsync"] = 156, // from main's #1655-#1675 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Agreements/ContentTransfer/AgreementsImportTarget.cs: ImportAsync"] = 161, // from main's #1648-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Drivers/AsteriskSettingsDisplayDriver.cs: UpdateAsync"] = 232,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskContactCenterVoiceProvider.Conference.cs: AddAgentToConversationAsync"] = 184,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskContactCenterVoiceProvider.Monitoring.cs: EngageAsync"] = 192,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskContactCenterVoiceProvider.Transfer.cs: TransferAsync"] = 239,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskContactCenterVoiceProvider.cs: ConnectToAgentAsync"] = 259,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskInboundCallOfferBridge.cs: TryHandleAsync"] = 212,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskRealtimeVoiceListener.cs: ListenAsync"] = 165,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskTelephonyProviderBase.cs: GetCallStateAsync"] = 183,
        ["src/Modules/CrestApps.OrchardCore.Banking/Disbursements/DataPipelines/ReadDisbursementBatchFileStep.cs: ExecuteAsync"] = 188, // from main's #1651 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Banking/Drivers/BankAccountDisplayDriver.cs: UpdateAsync"] = 153, // from main's #1582-#1673 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Carts/Drivers/AddToCartDisplayDriver.cs: DisplayAsync"] = 226,
        ["src/Modules/CrestApps.OrchardCore.Checkout/Startup.cs: ConfigureServices"] = 158, // from main's #1649-#1674 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/BackgroundTasks/DialerPacingBackgroundTask.cs: DoWorkAsync"] = 187,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/BackgroundTasks/ReservationExpiryBackgroundTask.cs: RunAsync"] = 295,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Endpoints/SupervisorDashboardEndpoints.cs: HandleStateAsync"] = 229,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Drivers/ContactCenterReportFilterDisplayDriver.cs: PopulateAsync"] = 197, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Providers/CallQualityReportProvider.cs: RunCoreAsync"] = 180,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Providers/DialerDecisionLogReportProvider.cs: RunCoreAsync"] = 168,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Services/DialerQueueInventoryService.cs: GetInventoryAsync"] = 255,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Services/DefaultDialerEligibilityService.cs: EvaluateCoreAsync"] = 154,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Services/InboundVoiceCallProcessor.cs: RouteInboundCoreAsync"] = 290,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Startup.cs: ConfigureServices"] = 257,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/VoiceStartup.cs: ConfigureServices"] = 172,
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/BackgroundTasks/ExportFilesBackgroundTask.cs: ExportEntryAsync"] = 295, // raised for main's #1343 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/BackgroundTasks/ImportFilesBackgroundTask.cs: ProcessEntryAsync"] = 233, // raised for main's #1343 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/BackgroundTasks/ImportFilesBackgroundTask.cs: ProcessFileInBatchesAsync"] = 260, // raised for main's #1343 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/Controllers/AdminController.cs: DownloadExport"] = 310,
        ["src/Modules/CrestApps.OrchardCore.DataConnectors/AI/SaveConnectedDataSetTool.cs: InvokeAsync"] = 153, // from main's #1590-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DataConnectors/AI/SaveDataConnectionTool.cs: InvokeAsync"] = 156, // from main's #1590-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Services/DefaultLocalDncListManager.cs: DeleteAsync"] = 159,
        ["src/Modules/CrestApps.OrchardCore.DncRegistry/Services/DefaultLocalDncListManager.cs: ProcessImportCoreAsync"] = 192,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/AI/GetInvoiceTool.cs: InvokeAsync"] = 160, // from main's #1590-#1656 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.EventGrid/Endpoints/AzureEventGridEndpoint.cs: HandleCoreAsync"] = 214,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/BackgroundTasks/AutomatedActivitiesProcessorBackgroundTask.cs: ProcessAsync"] = 294, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Controllers/ActivitiesController.cs: ManageActivitiesBulkActionPost"] = 166,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/BulkManageActivityFilterDisplayDriver.cs: UpdateAsync"] = 195,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/OmnichannelActivityBatchDisplayDriver.cs: UpdateAsync"] = 241,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/OmnichannelActivityDisplayDriver.cs: Edit"] = 172,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/OmnichannelActivityDisplayDriver.cs: UpdateAsync"] = 154,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Handlers/OmnichannelContactImportRowFilter.cs: ShouldSkipRowAsync"] = 162,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Handlers/OmnichannelContactPartContentImportHandler.cs: ImportAsync"] = 172,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/OmnichannelActivitiesStartup.cs: ConfigureServices"] = 227, // raised for main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Services/DefaultContactActivityBatchLoader.cs: LoadAsync"] = 815,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Services/MessagingWorkspaceBuilder.cs: BuildInboxAsync"] = 151, // raised for main's #1556 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Startup.cs: ConfigureServices"] = 176, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/BackgroundTasks/SmsReEngagementBackgroundTask.cs: TryReEngageAsync"] = 278,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs: HandleAsync"] = 863, // raised for main's #1588-#1696 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.OpenAI.Azure/Migrations/AzureOpenAIDataSourceMetadataMigrations.cs: UpdateFrom1Async"] = 190,
        ["src/Modules/CrestApps.OrchardCore.OrTools/Services/OrToolsShiftScheduleSolver.cs: Build"] = 185,
        ["src/Modules/CrestApps.OrchardCore.PointOfSale/Services/PosSaleService.cs: StartAsync"] = 180,
        ["src/Modules/CrestApps.OrchardCore.Products/Feeds/ProductFeedBuilder.cs: BuildAsync"] = 192,
        ["src/Modules/CrestApps.OrchardCore.Products/Services/ProductListingService.cs: BuildAsync"] = 169,
        // Existing debt from main's #1389 (Report Builder run on request, sorting, filters), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Modules/CrestApps.OrchardCore.Reports/Designer/Services/ReportDesignRunner.cs: RunCoreAsync"] = 211,
        ["src/Modules/CrestApps.OrchardCore.Reports/Designer/ViewModels/ReportDesignerTexts.cs: Build"] = 499,
        ["src/Modules/CrestApps.OrchardCore.Seo/Audits/SeoPageReader.cs: Read"] = 160, // from main's #1609-#1612 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Staff/Recipes/StaffRecipeStep.cs: HandleAsync"] = 182, // raised for main's #1332 and #1394 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Stripe/Endpoints/CreateWebhookEndpoint.cs: DispatchCoreAsync"] = 365,
        ["src/Modules/CrestApps.OrchardCore.Telephony/Hubs/TelephonyHub.CallQuality.cs: ReportCallQuality"] = 156,
        ["src/Modules/CrestApps.OrchardCore.Telephony/Services/TelephonyInteractionSynchronizationService.cs: RefreshInteractionAsync"] = 195,
        ["src/Modules/CrestApps.OrchardCore.Telnyx/Endpoints/TelnyxWebhookEndpoint.cs: HandleCoreAsync"] = 252,

        // Existing debt from main's #1332 (Payroll, Banking, Approvals, Income Tax, PDF), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Banking.Core/Checks/Services/CheckPrinter.cs: PrintCoreAsync"] = 212, // raised for main's #1357 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunProcessing.cs: ProcessAsync"] = 167,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayStubDocument.cs: Write"] = 181,

        // Existing debt from main's #1331 (Invoicing and Billing), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultCreditNoteCommandService.cs: IssueAsync"] = 195, // raised for main's #1582-#1662 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceCommandService.cs: IssueCoreAsync"] = 247,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultRecurringPlanService.cs: RunOccurrenceAsync"] = 233, // raised for main's #1582-#1656 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/DefaultInstallmentPlanService.cs: CreateScheduleAsync"] = 152,
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/DefaultTransactionCommandService.cs: ChargeCardAsync"] = 152, // from main's #1582-#1674 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Services/TransactionCreditSettlement.cs: SettleAsync"] = 185,

        // Existing debt from main's #1330 (help desk), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketService.cs: ApplyAsync"] = 161,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketService.cs: CreateAsync"] = 224,
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketService.cs: ReplyAsync"] = 194,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Reports/TicketAccountHealthReport.cs: RunAsync"] = 154,

        // Existing debt from main's #1343 (Learning), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Moodle/MoodleBackupReader.cs: ReadActivities"] = 152,
        ["src/Core/CrestApps.OrchardCore.Learning.Core/Services/DefaultLearnerProgressService.cs: UpdateCoreAsync"] = 239, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Learning.Coursework.Core/Services/DefaultSubmissionService.cs: SubmitAsync"] = 168,
        ["src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Cmi5/Cmi5LaunchService.cs: LaunchAsync"] = 158,
        ["src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Cmi5/Cmi5Rules.cs: CheckAndApply"] = 151,
        ["src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Services/PackageRuntimeService.cs: ApplyAsync"] = 157,
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/Controllers/AdminController.cs: ImportPOST"] = 154,
        ["src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleCourseRows.cs: Write"] = 228,

        // Existing debt from main's #1359-#1365 (Plaid, Taxation returns and e-filing, Report Builder, Banking checks, Payroll),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Reports.Core/DataSources/ReportIndexAggregator.cs: Build"] = 153,

        // Existing debt from main's #1371-#1377 (admin forms grouped in cards, Taxation tax forms, Omnichannel routing rules),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/DialerFollowUpActivityHandler.cs: CreatingAsync"] = 153,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/OmnichannelActivityBatchDisplayDriver.cs: PopulateAsync"] = 231,

        // Existing debt from main's #1379-#1390 (Surveys, email channel and AI email automation, Payroll, Learning on Surveys),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Conclusion.cs: ConcludeAsync"] = 206,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.cs: ReplyAsync"] = 171,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedFollowUpService.cs: TryFollowUpAsync"] = 174,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingConversationService.cs: SendDirectAsync"] = 176, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingOutbox.cs: DispatchDueAsync"] = 196, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Indexes/SurveysIndexSchema.cs: CreateAsync"] = 231,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Invitations/SurveyInvitationService.cs: DeliverAsync"] = 170,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Invitations/SurveyInvitationService.cs: RemindAsync"] = 248,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyResponseService.cs: CompleteCoreAsync"] = 189,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyResponseService.cs: StartAsync"] = 341,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyResponseService.cs: SubmitPageCoreAsync"] = 185,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/SurveysControlsServiceCollectionExtensions.cs: AddSurveysControls"] = 311,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyResponsesController.cs: Index"] = 185,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Reports/SurveyResponsesReport.cs: RunAsync"] = 166,
        // Existing debt from main's #1410-#1555 (AI tools and agents, mailing lists, waivers, Bookings, Memberships and Skills),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.AI.Core/Services/AIProfileTemplateApplicator.cs: Apply"] = 186,
        ["src/Core/CrestApps.OrchardCore.MailingLists.Core/Services/DefaultMailingListMemberService.cs: TrySubscribeAsync"] = 167,
        ["src/Core/CrestApps.OrchardCore.Plaid.Core/Services/PlaidTransferDisbursementProvider.cs: SubmitAsync"] = 183,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/AIModels/SaveAIDeploymentTool.cs: InvokeCoreAsync"] = 156, // raised for main's #1590-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Connections/SaveA2AConnectionTool.cs: InvokeCoreAsync"] = 175,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Connections/SaveMcpConnectionTool.cs: InvokeCoreAsync"] = 194, // raised for main's #1590-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/ContentTypes/SaveContentPartFieldTool.cs: InvokeCoreAsync"] = 172,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/ContentTypes/SaveContentTypePartTool.cs: InvokeCoreAsync"] = 179,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Contents/GetContentItemTool.cs: InvokeCoreAsync"] = 152,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Contents/ListContentItemsTool.cs: InvokeCoreAsync"] = 161,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Flows/SaveNestedContentItemTool.cs: InvokeCoreAsync"] = 269, // raised for main's #1590-#1663 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/McpServer/SaveMcpPromptTool.cs: InvokeCoreAsync"] = 177,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/McpServer/SaveMcpResourceTool.cs: InvokeCoreAsync"] = 197,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Menus/SaveMenuItemTool.cs: InvokeCoreAsync"] = 174,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Roles/SaveRoleTool.cs: InvokeCoreAsync"] = 265,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Taxonomies/SaveTaxonomyTermTool.cs: InvokeCoreAsync"] = 203,
        ["src/Modules/CrestApps.OrchardCore.AI.Agent/Users/ResetUserSignInFactorsTool.cs: InvokeCoreAsync"] = 158,
        ["src/Modules/CrestApps.OrchardCore.AI/Startup.cs: ConfigureServices"] = 165, // raised for main's #1582-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Calendars/AI/UpdateCalendarEventTool.cs: PrepareAsync"] = 187,
        ["src/Modules/CrestApps.OrchardCore.Checkout/AI/SaveCouponTool.cs: ApplyArgumentsAsync"] = 161,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/AI/ActivityAnalyzer.cs: Analyze"] = 169, // from main's #1291 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/AI/DecisionLogTool.cs: InvokeAsync"] = 162, // from main's #1291 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/AI/ExplainActivityTool.cs: InvokeAsync"] = 166, // from main's #1291 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/AI/ListCallbackRequestsTool.cs: InvokeAsync"] = 151,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/AI/ListConfigurationTool.cs: InvokeAsync"] = 171, // from main's #1291 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/AI/StuckWorkTool.cs: InvokeAsync"] = 157, // from main's #1291 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContentAccessControl/AI/SetContentItemAccessRolesTool.cs: InvokeAsync"] = 160,
        ["src/Modules/CrestApps.OrchardCore.Inventory/AI/SavePurchaseOrderTool.cs: InvokeAsync"] = 153,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/AI/PreviewCreditNoteTool.cs: InvokeAsync"] = 241,
        ["src/Modules/CrestApps.OrchardCore.MailingLists.Mailchimp/Endpoints/MailchimpWebhookEndpoint.cs: HandleCoreAsync"] = 189,
        ["src/Modules/CrestApps.OrchardCore.Orders/AI/GetOrderTool.cs: InvokeAsync"] = 176,
        ["src/Modules/CrestApps.OrchardCore.Orders/AI/SaveDraftOrderTool.cs: InvokeAsync"] = 152,
        ["src/Modules/CrestApps.OrchardCore.Reports/AI/SaveReportDesignTool.cs: InvokeAsync"] = 167,
        ["src/Modules/CrestApps.OrchardCore.Staff/AI/SaveStaffMemberTool.cs: InvokeAsync"] = 241,
        ["src/Modules/CrestApps.OrchardCore.Transactions/AI/RecordTransactionPaymentTool.cs: InvokeAsync"] = 152,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/AI/SaveServiceAgreementTool.cs: OverlayAsync"] = 262,
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/AI/UpdateWorkOrderTool.cs: OverlayAsync"] = 152,
        ["src/Modules/CrestApps.OrchardCore.Workforce/AI/SaveDraftShiftTool.cs: InvokeAsync"] = 165,
    };
}
