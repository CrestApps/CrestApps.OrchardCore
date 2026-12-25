namespace CrestApps.OrchardCore.Tests.Architecture;

public sealed partial class ConstructorDependencyRatchetTests
{
    /// <summary>
    /// The constructors over the limit when the ratchet was set, keyed by file and type, with their parameter count.
    /// Lower a count or delete an entry as types are split; never add one or raise a count.
    /// </summary>
    private static readonly Dictionary<string, int> _known = new(StringComparer.Ordinal)
    {
        ["src/Core/CrestApps.OrchardCore.AgenticCommerce.Core/Services/AgentCheckoutService.cs: AgentCheckoutService"] = 20,
        ["src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchFileService.cs: AchFileService"] = 23, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/AchOrigination/Services/AchReturnService.cs: AchReturnService"] = 21, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Banking.Core/BankDebits/Services/BankDebitService.cs: BankDebitService"] = 17, // from main's #1664 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Carts.Core/Services/CartService.cs: CartService"] = 15,
        ["src/Core/CrestApps.OrchardCore.Checkout.Core/Services/DefaultCheckoutEngine.cs: DefaultCheckoutEngine"] = 13,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityAssignmentService.cs: ActivityAssignmentService"] = 16,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ActivityReservationService.cs: ActivityReservationService"] = 19,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterCallCommandService.cs: ContactCenterCallCommandService"] = 18,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ContactCenterSupervisorInterventionService.cs: ContactCenterSupervisorInterventionService"] = 21,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/DialerAttemptService.cs: DialerAttemptService"] = 20,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/IvrCallRouter.cs: IvrCallRouter"] = 16,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PredictiveAgentConnector.cs: PredictiveAgentConnector"] = 22,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/PredictiveOverDialPacer.cs: PredictiveOverDialPacer"] = 21,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/ProviderVoiceEventService.cs: ProviderVoiceEventService"] = 17,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/QueueCallbackOfferResponder.cs: QueueCallbackOfferResponder"] = 13,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/StaleAgentWorkService.cs: StaleAgentWorkService"] = 17,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/TransferredCallRouter.cs: TransferredCallRouter"] = 15,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/WarmTransferService.cs: WarmTransferService"] = 16,
        ["src/Core/CrestApps.OrchardCore.Dispatch.Core/Services/DefaultDispatchService.cs: DefaultDispatchService"] = 17,
        ["src/Core/CrestApps.OrchardCore.Dispatch.Core/Services/FieldSyncService.cs: FieldSyncService"] = 14,
        ["src/Core/CrestApps.OrchardCore.FollowUps.Core/Services/FollowUpStepRunner.cs: FollowUpStepRunner"] = 13, // from main's #1646 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/MessagingInboundProcessor.cs: MessagingInboundProcessor"] = 17,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.cs: RealtimeVoiceConversationRunner"] = 15, // raised for main's #1588-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/VoiceAgentConversationLoop.cs: VoiceAgentConversationLoop"] = 37, // raised for main's #1588-#1635 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.PaymentAuthorizations.Core/Services/DefaultPaymentAuthorizationService.cs: DefaultPaymentAuthorizationService"] = 18, // from main's #1654-#1667 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Signatures.Core/Services/DefaultSignatureRequestService.cs: DefaultSignatureRequestService"] = 14, // from main's #1650-#1667 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/DefaultInstallmentPlanService.cs: DefaultInstallmentPlanService"] = 28, // raised for main's #1582-#1671 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/TenantProvisioningService.cs: TenantProvisioningService"] = 13, // from main's #1594 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Services/TaxService.cs: TaxService"] = 14, // raised for main's #1331 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxOutboundBridgeOrchestrator.cs: TelnyxOutboundBridgeOrchestrator"] = 15,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxWebhookService.cs: TelnyxWebhookService"] = 13,
        ["src/Core/CrestApps.OrchardCore.WorkOrders.Core/Services/WorkOrderService.cs: WorkOrderService"] = 15, // raised for main's #1582-#1655 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultOpenShiftService.cs: DefaultOpenShiftService"] = 18,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultSchedulePlanningService.cs: DefaultSchedulePlanningService"] = 21,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultTimeClockService.cs: DefaultTimeClockService"] = 18,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultTimeOffRequestService.cs: DefaultTimeOffRequestService"] = 19,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultTimesheetService.cs: DefaultTimesheetService"] = 18,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/ScheduleAutoScheduler.cs: ScheduleAutoScheduler"] = 16,
        ["src/Modules/CrestApps.OrchardCore.AI.Documents/Drivers/AIProfileDocumentsDisplayDriver.cs: AIProfileDocumentsDisplayDriver"] = 14,
        ["src/Modules/CrestApps.OrchardCore.AgenticCommerce/Ucp/EmbeddedCheckoutService.cs: EmbeddedCheckoutService"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Banking/AchOrigination/Controllers/AchFilesController.cs: AchFilesController"] = 14, // from main's #1651-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Banking/Disbursements/Controllers/DisbursementBatchesController.cs: DisbursementBatchesController"] = 13, // from main's #1645-#1664 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Bookings/Controllers/BookingsAdminController.cs: BookingsAdminController"] = 14, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Bookings/Services/BookingService.cs: BookingService"] = 17, // raised for main's #1582-#1665 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Checkout.BankDebits/Controllers/PartyBankAccountsController.cs: PartyBankAccountsController"] = 16, // from main's #1664-#1673 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Controllers/CallRecordingsController.cs: CallRecordingsController"] = 16,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Providers/AgentAvailabilityReportProvider.cs: AgentAvailabilityReportProvider"] = 20, // raised for main's #1582-#1632 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Reports/Providers/DialerDecisionLogReportProvider.cs: DialerDecisionLogReportProvider"] = 13,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Services/InboundVoiceCallProcessor.cs: InboundVoiceCallProcessor"] = 27,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Services/QueuedVoiceWorkOfferService.cs: QueuedVoiceWorkOfferService"] = 13,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Services/VoiceAgentHandoffService.cs: VoiceAgentHandoffService"] = 15,
        ["src/Modules/CrestApps.OrchardCore.ContentTransfer/Controllers/AdminController.cs: AdminController"] = 26,
        ["src/Modules/CrestApps.OrchardCore.Customers/Controllers/CustomersAdminController.cs: CustomersAdminController"] = 16, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.DataConnectors/Controllers/ConnectedDataSetsController.cs: ConnectedDataSetsController"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Dispatch/Controllers/VisitsController.cs: VisitsController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Inventory/Controllers/InventoryAdminController.cs: InventoryAdminController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Inventory/Controllers/PurchaseOrdersAdminController.cs: PurchaseOrdersAdminController"] = 16, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Controllers/ActivitiesController.cs: ActivitiesController"] = 19,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/OmnichannelActivityBatchDisplayDriver.cs: OmnichannelActivityBatchDisplayDriver"] = 17, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Drivers/OmnichannelActivityDisplayDriver.cs: OmnichannelActivityDisplayDriver"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Services/DefaultContactActivityBatchLoader.cs: DefaultContactActivityBatchLoader"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Controllers/AdminController.cs: AdminController"] = 18, // raised for main's #1410-#1555 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Services/MessagingWorkspaceBuilder.cs: MessagingWorkspaceBuilder"] = 23, // raised for main's #1330 and #1556 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs: SmsOmnichannelEventHandler"] = 31, // raised for main's #1588-#1696 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Services/SmsEntryPointAIConversationStarter.cs: SmsEntryPointAIConversationStarter"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Orders/Controllers/ReturnsAdminController.cs: ReturnsAdminController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Orders/Services/OrderOperationsService.cs: OrderOperationsService"] = 14, // raised for main's #1582-#1662 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.PointOfSale/Controllers/WebRegisterController.cs: WebRegisterController"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Products/Services/ProductListingService.cs: ProductListingService"] = 19,
        ["src/Modules/CrestApps.OrchardCore.Proposals/Services/ProposalOfferBuilder.cs: ProposalOfferBuilder"] = 18, // from main's #1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Staff/Controllers/StaffController.cs: StaffController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Services/ChildTenantManager.cs: ChildTenantManager"] = 16, // raised for main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Controllers/WorkOrdersController.cs: WorkOrdersController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/MyTeamController.cs: MyTeamController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/MyWorkController.cs: MyWorkController"] = 21, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/SchedulesController.cs: SchedulesController"] = 16, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/TimeOffController.cs: TimeOffController"] = 15, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/TimesheetsController.cs: TimesheetsController"] = 14,

        // Existing debt from main's #1332 (Payroll, Banking, Approvals, Income Tax, PDF), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Banking.Core/Disbursements/Services/DisbursementService.cs: DisbursementService"] = 15,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayProfileServices.cs: DefaultPayProfileService"] = 13,
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayRunServices.cs: DefaultPayRunService"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Approvals/Controllers/ApprovalRequestsController.cs: ApprovalRequestsController"] = 15, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Banking/Checks/Controllers/ChecksController.cs: ChecksController"] = 18, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Payroll/Controllers/MyPayController.cs: MyPayController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Controllers/PayRunsController.cs: PayRunsController"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Drivers/PayProfileDisplayDriver.cs: PayProfileDisplayDriver"] = 14,

        // Existing debt from main's #1331 (Invoicing and Billing), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultCreditNoteCommandService.cs: DefaultCreditNoteCommandService"] = 15,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultEstimateCommandService.cs: DefaultEstimateCommandService"] = 14,
        ["src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceCommandService.cs: DefaultInvoiceCommandService"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/InvoicesAdminController.cs: InvoicesAdminController"] = 16, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Transactions/Controllers/AdminController.cs: AdminController"] = 17, // raised for main's #1582-#1656 when PR #1319 merged main; lower as it is paid down

        // Existing debt from main's #1330 (help desk), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Tickets.Core/Services/DefaultTicketService.cs: DefaultTicketService"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Controllers/TicketBoardsController.cs: TicketBoardsController"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Tickets/Controllers/TicketsController.cs: TicketsController"] = 20, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Tickets/Drivers/TicketPartDisplayDriver.cs: TicketPartDisplayDriver"] = 14, // raised for main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalController.cs: TicketPortalController"] = 15,

        // Existing debt from main's #1343 (Learning), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Learning.Certifications.Core/Services/DefaultCertificationPathService.cs: DefaultCertificationPathService"] = 16,
        ["src/Core/CrestApps.OrchardCore.Scheduling.Core/Services/DefaultSchedulingSessionService.cs: DefaultSchedulingSessionService"] = 13,
        ["src/Core/CrestApps.OrchardCore.Workforce.Core/Services/DefaultShiftService.cs: DefaultShiftService"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Learning.Assessments/ContentTransfer/Moodle/MoodleImportHandler.cs: MoodleImportHandler"] = 18, // raised for main's #1379-#1390 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Learning.Commerce/Services/LearningPurchaseProcessor.cs: LearningPurchaseProcessor"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Learning.Credentials/Controllers/CredentialAwardsAdminController.cs: CredentialAwardsAdminController"] = 16, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Learning/Controllers/EnrollmentsController.cs: EnrollmentsController"] = 15, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Learning/Services/LearnerPageService.cs: LearnerPageService"] = 13,
        // Existing debt from main's #1351 (protected files in Azure Blob Storage) and #1356 (US state and local payroll
        // taxes), baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Learning.Packages.Core/Services/PackageRuntimeService.cs: PackageRuntimeService"] = 13,

        // Existing debt from main's #1359-#1365 (Plaid, Taxation returns and e-filing, Report Builder, Banking checks, Payroll),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Modules/CrestApps.OrchardCore.Taxation/Controllers/TaxReturnsController.cs: TaxReturnsController"] = 16, // raised for main's #1371-#1377 when PR #1319 merged main; lower as it is paid down

        // Existing debt from main's #1371-#1377 (admin forms grouped in cards, Taxation tax forms, Omnichannel routing rules),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollFilings.cs: PayrollFilingService"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/EstimatesAdminController.cs: EstimatesAdminController"] = 15, // raised for main's #1650-#1666 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/RecurringPlansAdminController.cs: RecurringPlansAdminController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Marketplace/Controllers/VendorsAdminController.cs: VendorsAdminController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Managements/Services/DefaultSubjectActionExecutor.cs: DefaultSubjectActionExecutor"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Orders/Controllers/GiftCardsAdminController.cs: GiftCardsAdminController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.PointOfSale/Controllers/RegistersAdminController.cs: RegistersAdminController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Subscriptions/Controllers/InstallmentPlansController.cs: InstallmentPlansController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.TenantHierarchy/Controllers/ChildTenantsController.cs: ChildTenantsController"] = 14, // raised for main's #1652 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.WorkOrders/Controllers/WorkOrderSettingsController.cs: WorkOrderSettingsController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/OpenShiftsController.cs: OpenShiftsController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Workforce/Controllers/ShiftTradesController.cs: ShiftTradesController"] = 14,

        // Existing debt from main's #1379-#1390 (Surveys, email channel and AI email automation, Payroll, Learning on Surveys),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.cs: AutomatedConversationHandler"] = 29, // raised for main's #1635-#1696 when PR #1319 merged main; lower as it is paid down
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationProcessor.cs: AutomatedConversationProcessor"] = 13,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedEntryPointConversationStarter.cs: AutomatedEntryPointConversationStarter"] = 14,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedFollowUpService.cs: AutomatedFollowUpService"] = 22,
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Runtime/SurveyResponseService.cs: SurveyResponseService"] = 25,
        ["src/Modules/CrestApps.OrchardCore.Payroll/Controllers/PayrollFilingsController.cs: PayrollFilingsController"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/QuestionBanksController.cs: QuestionBanksController"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyDesignerController.cs: SurveyDesignerController"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyInvitationsController.cs: SurveyInvitationsController"] = 15,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyResponsesController.cs: SurveyResponsesController"] = 17,
        ["src/Modules/CrestApps.OrchardCore.Surveys/Controllers/SurveyRunnerController.cs: SurveyRunnerController"] = 14,
        // Existing debt from main's #1410-#1555 (mailing lists, calendar hierarchy, messaging routing, certificates),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Calendars.Core/Services/DefaultCalendarEventManager.cs: DefaultCalendarEventManager"] = 13,
        ["src/Core/CrestApps.OrchardCore.MailingLists.Core/Services/DefaultMailingListMemberService.cs: DefaultMailingListMemberService"] = 13,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Core/Services/RoutingRules/MessagingRoutingRuleEvaluator.cs: MessagingRoutingRuleEvaluator"] = 13,
        ["src/Modules/CrestApps.OrchardCore.MailingLists/Controllers/MailingListMembersController.cs: MailingListMembersController"] = 14,
        ["src/Modules/CrestApps.OrchardCore.Marketing/Controllers/CampaignsAdminController.cs: CampaignsAdminController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Marketing/Services/CampaignService.cs: CampaignService"] = 16,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Messaging/Controllers/BroadcastsController.cs: BroadcastsController"] = 13,
        ["src/Modules/CrestApps.OrchardCore.Skills/Controllers/CertificationRecordsController.cs: CertificationRecordsController"] = 13,
    };
}
