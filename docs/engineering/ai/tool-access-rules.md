# Who may call each AI tool

`AIToolAccessRuleListTests` writes this list and fails when it differs from the code. See [Who may call a tool](../../../src/CrestApps.Docs/docs/ai/tools.md#who-may-call-a-tool) for what the rules mean. A tool without a rule does not run.

| Tool | Module | Kind | Who may call it |
| --- | --- | --- | --- |
| `activateRecurringPlan` | Invoicing | External | Permission `ManageRecurringInvoices` |
| `addAdherenceException` | Workforce.ContactCenter | Write | Policy `TeamAdherencePolicy` |
| `addBillableChargesToInvoice` | Invoicing | Write | Permission `ManageInvoices` |
| `addPayRunInput` | Payroll | Write | Policy `AddPayRunInputPolicy` |
| `addTicketReply` | Tickets | External | Policy `TicketPolicy` |
| `addTimeToInvoice` | Invoicing | Write | Permission `ManageInvoices` |
| `addTimelineNote` | Timeline | Write | Policy `TimelineRecordPolicy` |
| `addTimesheetLine` | Workforce | Write | Policy `TeamTimesheetsPolicy` |
| `addToAppointmentWaitlist` | Scheduling | Write | Permission `ManageAppointments` |
| `addToStoreCart` | AgenticCommerce | Write | Anyone |
| `addTransactionNote` | Transactions | Write | Permission `ManageTransactions` |
| `add_pdf_bookmarks` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `add_pdf_content` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `add_pdf_links` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `add_presentation_toc` | CrestApps.Core.AI.Documents | - | Anyone |
| `add_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `add_survey_pages` | Surveys.AI | Write | Policy `ManageSurveyPolicy` |
| `add_word_bookmark` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_caption` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_cross_reference` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_header_footer` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_hyperlink` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_index` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_page_break` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_section` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `add_word_toc` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `adjustCustomerLoyaltyPoints` | Customers | External | Permission `ManageCustomers` |
| `adjustCustomerStoreCredit` | Customers | External | Permission `ManageCustomers` |
| `adjustGiftCardBalance` | Orders | External | Permission `ManageGiftCards` |
| `adjustStock` | Inventory | Write | Permission `ManageInventory` |
| `adjustTimeOffBalance` | Workforce | Destructive | Policy `TeamTimeOffPolicy` |
| `adjustTransaction` | Transactions | External | Permission `ManageTransactions` |
| `analyze_pdf_images` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `analyze_pdf_layout` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `analyze_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `answerWorkOrderChecklist` | WorkOrders | Write | Permission `ManageWorkOrders` |
| `applyContentTypeDefinitionFromRecipe` | AI.Agent | Security | Policy `ImportContentTypeDefinitionsPolicy` |
| `applySiteSettings` | AI.Agent | Security | Permission `Import` |
| `applyTransactionCredit` | Transactions | External | Permission `ManageTransactions` |
| `apply_presentation_branding` | CrestApps.Core.AI.Documents | - | Anyone |
| `apply_presentation_template` | CrestApps.Core.AI.Documents | - | Anyone |
| `apply_slide_layout` | CrestApps.Core.AI.Documents | - | Anyone |
| `arrange_slide_elements` | CrestApps.Core.AI.Documents | - | Anyone |
| `ask` | NLWeb | Read | Permission `QueryNLWeb` |
| `ask_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `assessLateFee` | Invoicing | External | Permission `IssueInvoices` |
| `assignTimeOffPolicy` | Workforce | Write | Policy `WorkerTimeOffPoliciesPolicy` |
| `auditSeoPage` | Seo | Write | Policy `AuditSeoPagePolicy` |
| `billAgreements` | Agreements.Invoicing | External | Policy `BillAgreementsPolicy` |
| `bookAppointment` | Scheduling | Write | Anyone |
| `buyShipmentLabel` | Shipping | External | Permission `FulfillOrders` |
| `calculatePayRun` | Payroll | Write | Policy `PreparePayRunPolicy`, and the person's password again |
| `callBackSharedVoicemail` | ContactCenter | External | Policy `SharedVoicemailPolicy` |
| `cancelAIActivity` | Omnichannel.Managements | Write | Permission `EditActivity` |
| `cancelBooking` | Bookings | Destructive | Permission `ManageBookings` |
| `cancelCalendarEvent` | Calendars | External | Permission `AccessCalendars` |
| `cancelInstallmentPlan` | Subscriptions | Destructive | Permission `ManageInstallmentPlans` |
| `cancelMarketingCampaign` | Marketing | Write | Permission `ManageMarketing` |
| `cancelOpenShift` | Workforce | Write | Policy `TeamShiftExchangePolicy` |
| `cancelOrder` | Orders | Destructive | Permission `ManageOrders` |
| `cancelPayRun` | Payroll | Destructive | Policy `PreparePayRunPolicy`, and the person's password again |
| `cancelPurchaseOrder` | Inventory | Destructive | Permission `ManageInventory` |
| `cancelRecurringPlan` | Invoicing | Destructive | Permission `ManageRecurringInvoices` |
| `cancelSubscription` | Subscriptions | Destructive | Permission `ManageSubscriptions` |
| `cancelTransaction` | Transactions | Destructive | Permission `ManageTransactions` |
| `cancelTransactionAutoCharge` | Transactions | Destructive | Permission `ManageTransactions` |
| `cancelWorkflowInstances` | AI.Agent | Destructive | Permission `ManageWorkflows` |
| `changeAppointment` | Scheduling | Write | Anyone |
| `changeChildTenantState` | TenantHierarchy | Security | Permission `ManageChildTenants` |
| `changeContentItemOwner` | AI.Agent | Security | Policy `ChangeContentItemOwnerPolicy` |
| `changeParentTenantState` | TenantHierarchy | Security | Permission `ManageTenantHierarchy` |
| `changePublishedShift` | Workforce | External | Policy `TeamSchedulesPolicy` |
| `chargeBookingBalance` | Bookings | External | Permission `ManageBookings` |
| `chargeInstallmentPayment` | Subscriptions | External | Permission `ManageInstallmentPlans` |
| `checkBusinessHours` | ContactCenter | Read | Permission `ManageBusinessHoursSchedules` |
| `checkContactConsent` | Omnichannel.Managements | Read | Policy `ContactConsentPolicy` |
| `check_pdf_accessibility` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `check_pdf_quality` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `check_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `check_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `claimOpenShift` | Workforce | Write | Permission `UseWorkforcePortal` |
| `classify_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `clearAIUserMemory` | AI.Agent | Destructive | Policy `ClearAIUserMemoryPolicy` |
| `clockMyTime` | TimeTracker | Write | Policy `OwnTimePolicy` |
| `cloneContentItem` | AI.Agent | Write | Policy `CloneContentItemPolicy` |
| `cloneWorkflowType` | AI.Agent | Write | Permission `ManageWorkflows` |
| `closeIntradayOffer` | Workforce.ContactCenter | Write | Permission `ManageWorkforceForecasts` |
| `closeVisit` | Dispatch | Destructive | Permission `ManageDispatch` |
| `closeWorkOrder` | WorkOrders | Destructive | Permission `ManageWorkOrders` |
| `collectSecureDigits` | Omnichannel.Voice.Core | Write | Anyone |
| `compareContentItemVersions` | AI.Agent | Read | Policy `EditContentItemVersionsPolicy` |
| `compare_pdfs` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `compare_presentations` | CrestApps.Core.AI.Documents | - | Anyone |
| `compare_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `compare_word_documents` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `completeBooking` | Bookings | Write | Permission `ManageBookings` |
| `completeOmnichannelActivity` | Omnichannel.Managements | Write | Policy `OmnichannelActivityPolicy` |
| `completeWorkOrder` | WorkOrders | Destructive | Permission `ManageWorkOrders` |
| `completeWorkflowUserTask` | AI.Agent | Destructive | Policy `EditContentItemPolicy` |
| `configureAICrawlers` | Seo | Write | Permission `ManageAdvancedSeoSettings` |
| `configureB2BPunchout` | Accounts.B2B | Security | Policy `EditB2BAccountPolicy` |
| `configureContentTypeSchemaOrg` | Seo | Security | Permission `EditContentTypes` |
| `configureIndexNow` | Seo | Write | Permission `ManageAdvancedSeoSettings` |
| `configureLlmsTxt` | Seo | Write | Permission `ManageAdvancedSeoSettings` |
| `configureSeoAudits` | Seo | Write | Permission `ManageAdvancedSeoSettings` |
| `configureSiteStructuredData` | Seo | Write | Permission `ManageAdvancedSeoSettings` |
| `contactCenterAgentRoster` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `contactCenterDecisionLog` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `contactCenterDispatchDiagnostics` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `contactCenterExplainActivity` | ContactCenter | External | Policy `ExplainActivityPolicy` |
| `contactCenterExplainAgentNoCalls` | ContactCenter | Read | Policy `ExplainAgentPolicy` |
| `contactCenterListConfiguration` | ContactCenter | Read | Policy `ListConfigurationPolicy` |
| `contactCenterQueueInventory` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `contactCenterStuckWork` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `convertEstimateToInvoice` | Invoicing | Write | Policy `ConvertEstimatePolicy` |
| `convertLead` | Omnichannel.Managements | Write | Permission `ConvertLead` |
| `convert_from_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `convert_to_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `copy_slide_elements` | CrestApps.Core.AI.Documents | - | Anyone |
| `createAITestCaseFromConversation` | AI.Agent | Write | Permission `ManageAIQuality` |
| `createCalendarEvent` | Calendars | External | Permission `AccessCalendars` |
| `createInstallmentPlan` | Subscriptions | Write | Permission `ManageInstallmentPlans` |
| `createOmnichannelActivity` | Omnichannel.Managements | External | Policy `OmnichannelActivityEditPolicy` |
| `createOrUpdateContentItem` | AI.Agent | Write | Policy `SaveContentItemPolicy` |
| `createOrUpdateWorkflow` | AI.Agent | Security | Policy `ImportWorkflowPolicy` |
| `createOrderReturn` | Orders | Write | Permission `ManageOrders` |
| `createPayRun` | Payroll | Write | Policy `CreatePayRunPolicy` |
| `createShiftSchedule` | Workforce | Write | Policy `TeamSchedulesPolicy` |
| `createShiftTrade` | Workforce | External | Policy `TeamShiftExchangePolicy` |
| `createShipment` | Shipping | Write | Permission `FulfillOrders` |
| `createTenant` | AI.Agent | Security | Permission `ManageTenants` |
| `createTicket` | Tickets | Write | Policy `TicketDeskPolicy` |
| `createVisits` | Dispatch | Write | Permission `ManageDispatch` |
| `createWorkersForAgents` | Workforce.ContactCenter | Write | Permission `ManageWorkers` |
| `create_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `create_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `create_survey_draft` | Surveys.AI | Write | Permission `ManageOwnSurveys` |
| `create_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `cross_reference_pdfs` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `current_date_time` | CrestApps.Core.AI | Read | Anyone |
| `decideApprovalRequest` | Approvals | Destructive | Policy `ApprovalRequestPolicy` |
| `decideAttendanceException` | Workforce | Write | Policy `TeamTimesheetsPolicy` |
| `decideInvoiceApproval` | Invoicing | Destructive | Permission `ApproveInvoices` |
| `decideOpenShiftClaim` | Workforce | External | Policy `TeamShiftExchangePolicy` |
| `decidePredictabilityPay` | Workforce | External | Policy `TeamLaborRulesPolicy` |
| `decidePunchCorrection` | Workforce | Write | Policy `TeamTimesheetsPolicy` |
| `decideShiftTrade` | Workforce | External | Policy `TeamShiftExchangePolicy` |
| `decideTicketApproval` | Tickets | Destructive | Policy `TicketApprovalPolicy` |
| `decideTimeOffRequest` | Workforce | External | Policy `TeamTimeOffPolicy` |
| `decideTimesheet` | Workforce | External | Policy `TeamTimesheetsPolicy` |
| `declareShiftTips` | PointOfSale | External | Permission `ManageRegisters` |
| `deductInvoiceDeposit` | Invoicing | Write | Permission `ManageInvoices` |
| `deleteA2AConnection` | AI.Agent | Destructive | Permission `ManageA2AConnections` |
| `deleteAIApiKey` | AI.Agent | Security | Permission `ManageAIApiKeys` |
| `deleteAIConversation` | AI.Agent | Destructive | Policy `DeleteAIConversationPolicy` |
| `deleteAIDataSource` | AI.Agent | Destructive | Permission `ManageAIDataSources` |
| `deleteAIDeployment` | AI.Agent | Destructive | Permission `ManageAIDeployments` |
| `deleteAIFileSource` | AI.FileSources | Destructive | Permission `ManageFileSources` |
| `deleteAIPersona` | AI.Agent | Destructive | Permission `ManageAIPersonas` |
| `deleteAIProfile` | AI.Agent | Destructive | Permission `ManageAIProfiles` |
| `deleteAIProfileTemplate` | AI.Agent | Destructive | Permission `ManageAIProfileTemplates` |
| `deleteAIToolInstance` | AI.Agent | Destructive | Policy `ManageAIToolInstancePolicy` |
| `deleteAIVoice` | AI.Agent | Destructive | Permission `ManageAIDeployments` |
| `deleteAIWebCrawler` | AI.WebCrawlers | Destructive | Permission `ManageWebCrawlers` |
| `deleteAccountLocation` | Accounts | Destructive | Policy `EditAccountPolicy` |
| `deleteActivityBatch` | Omnichannel.Managements | Destructive | Policy `DeleteOmnichannelRecordPolicy` |
| `deleteAdherenceException` | Workforce.ContactCenter | Destructive | Policy `TeamAdherencePolicy` |
| `deleteAppointmentType` | Scheduling | Destructive | Permission `ManageScheduling` |
| `deleteCalendar` | Calendars | Destructive | Permission `AccessCalendars` |
| `deleteCalendarCategory` | Calendars | Destructive | Policy `ChangeCalendarCategoryPolicy` |
| `deleteCalendarEvent` | Calendars | Destructive | Permission `AccessCalendars` |
| `deleteCertificate` | Skills | Destructive | Policy `ChangeSkillSubjectPolicy` |
| `deleteCertificationType` | Skills | Destructive | Permission `ManageSkills` |
| `deleteConnectedDataSet` | DataConnectors | Destructive | Permission `ManageConnectedDataSets` |
| `deleteContactCenterRecord` | ContactCenter | Destructive | Policy `DeleteContactCenterRecordPolicy` |
| `deleteContentItem` | AI.Agent | Destructive | Policy `DeleteContentItemPolicy` |
| `deleteContentTransferEntry` | ContentTransfer | Destructive | Permission `DeleteContentTransferEntries` |
| `deleteCoupon` | Checkout | Destructive | Permission `ManageCoupons` |
| `deleteCustomerAddress` | Customers | Destructive | Permission `ManageCustomers` |
| `deleteDataConnection` | DataConnectors | Destructive | Permission `ManageDataConnections` |
| `deleteDeploymentPlan` | AI.Agent | Destructive | Permission `ManageDeploymentPlan` |
| `deleteDraftInvoice` | Invoicing | Destructive | Permission `ManageInvoices` |
| `deleteDraftShift` | Workforce | Write | Policy `TeamSchedulesPolicy` |
| `deleteIndexProfile` | AI.Agent | Destructive | Permission `ManageIndexes` |
| `deleteLocalDncList` | DncRegistry | Destructive | Permission `ManageDncRegistrySettings` |
| `deleteMcpConnection` | AI.Agent | Destructive | Permission `ManageMcpConnections` |
| `deleteMcpPrompt` | AI.Agent | Destructive | Permission `ManageMcpPrompts` |
| `deleteMcpResource` | AI.Agent | Destructive | Permission `ManageMcpResources` |
| `deleteMedia` | AI.Agent | Destructive | Policy `ManageMediaPathPolicy` |
| `deleteMenuItem` | AI.Agent | Destructive | Policy `EditMenuPolicy` |
| `deleteOmnichannelRecord` | Omnichannel.Managements | Destructive | Policy `DeleteOmnichannelRecordPolicy` |
| `deletePayRunInput` | Payroll | Destructive | Policy `DeletePayRunInputPolicy`, and the person's password again |
| `deletePriceList` | Accounts.B2B | Destructive | Permission `ManageB2BAccounts` |
| `deleteProductReview` | Reviews | Destructive | Permission `ManageProductReviews` |
| `deletePurchaseOrder` | Inventory | Destructive | Permission `ManageInventory` |
| `deleteRecord` | AI.Agent | Destructive | Policy `WriteAIRecordKindPolicy` |
| `deleteReportDesign` | Reports | Destructive | Policy `ChangeReportDesignPolicy` |
| `deleteReportGroup` | Reports | Destructive | Permission `ManageReportGroups` |
| `deleteReportSubscription` | Reports | Destructive | Permission `ManageReportSubscriptions` |
| `deleteReportView` | Reports | Destructive | Policy `ReportViewPolicy` |
| `deleteRole` | AI.Agent | Security | Permission `ManageRoles` |
| `deleteServiceAgreement` | WorkOrders | Destructive | Permission `ManageAgreements` |
| `deleteServiceTerritory` | Geo | Destructive | Permission `ManageGeoTerritories` |
| `deleteSharedLink` | AI.Agent | Security | Permission `ManageSharedLinks` |
| `deleteSharedVoicemail` | ContactCenter | Destructive | Policy `SharedVoicemailPolicy` |
| `deleteShiftSchedule` | Workforce | Destructive | Policy `TeamSchedulesPolicy` |
| `deleteShipment` | Shipping | Destructive | Permission `FulfillOrders` |
| `deleteSitemap` | AI.Agent | Destructive | Permission `ManageSitemaps` |
| `deleteSkill` | Skills | Destructive | Permission `ManageSkills` |
| `deleteStaffCapability` | Staff | Destructive | Permission `ManageStaff` |
| `deleteStaffMember` | Staff | Destructive | Permission `ManageStaff` |
| `deleteStockLocation` | Inventory | Destructive | Permission `ManageInventory` |
| `deleteTaxonomyTerm` | AI.Agent | Destructive | Policy `EditTaxonomyPolicy` |
| `deleteTimeEntry` | TimeTracker | Destructive | Permission `ManageTimeEntries` |
| `deleteUrlRewriteRule` | AI.Agent | Destructive | Permission `ManageUrlRewritingRules` |
| `deleteUser` | AI.Agent | Destructive | Policy `DeleteUserPolicy` |
| `deleteWebhook` | Webhooks | Destructive | Permission `ManageCommerceWebhooks` |
| `deleteWorkOrderSetting` | WorkOrders | Destructive | Policy `WorkOrderSettingPolicy` |
| `deleteWorkflowInstances` | AI.Agent | Destructive | Permission `ManageWorkflows` |
| `deleteWorkflowType` | AI.Agent | Destructive | Permission `ManageWorkflows` |
| `delete_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `delete_slide_element` | CrestApps.Core.AI.Documents | - | Anyone |
| `detachChildTenant` | TenantHierarchy | Security | Permission `ManageTenantHierarchy` |
| `detect_pdf_language` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `diagnoseAIProfile` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `diagnoseOrder` | Orders | Read | Policy `DiagnoseOrderPolicy` |
| `dialFromSoftPhone` | Telephony | External | Permission `UseTelephonySoftPhone` |
| `disableSiteFeature` | AI.Agent | Security | Permission `ManageFeatures` |
| `disableTenant` | AI.Agent | Security | Permission `ManageTenants` |
| `discardChildTenant` | TenantHierarchy | Security | Policy `CreateOrManageChildTenantPolicy` |
| `discardContentItemDraft` | AI.Agent | Destructive | Policy `DeleteContentItemPolicy` |
| `disconnectStripe` | Stripe | Security | Permission `ManageStripeSettings` |
| `dispatchFindTechnician` | Dispatch | Read | Permission `ViewDispatch` |
| `dispatchOptimizeAndExplain` | Dispatch | Write | Permission `ManageDispatch` |
| `dispatchRescheduleVisit` | Dispatch | Write | Permission `ManageDispatch` |
| `dispatchWhereIsMyTechnician` | Dispatch | Read | Anyone |
| `draftEstimate` | Invoicing | Write | Permission `ManageEstimates` |
| `draftInvoice` | Invoicing | Write | Permission `ManageInvoices` |
| `duplicate_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `editWorkflowDraft` | AI.Agent | Write | Policy `EditWorkflowDraftPolicy` |
| `edit_pdf_content` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `edit_pdf_form` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `edit_pdf_metadata` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `edit_pdf_pages` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `emailGiftCard` | Orders | External | Permission `ManageGiftCards` |
| `enableSiteFeature` | AI.Agent | Security | Permission `ManageFeatures` |
| `enableTenant` | AI.Agent | Security | Permission `ManageTenants` |
| `endCall` | Omnichannel.Voice.Core | Write | Anyone |
| `endMembership` | Memberships | Destructive | Permission `ManageMemberships` |
| `enrollLearners` | Learning | External | Policy `EnrollLearnersPolicy` |
| `eraseCallRecording` | ContactCenter | Destructive | Policy `CallRecordingPolicy` |
| `eraseCustomerData` | Customers | Destructive | Permission `ManageCustomers` |
| `executeNonStartupRecipe` | AI.Agent | Security | Permission `ManageRecipes` |
| `execute_tabular_command` | CrestApps.Core.AI.Documents | - | Anyone |
| `explainMyQuizResult` | Learning.AI | Read | Permission `AccessLearning` |
| `explainUserAccess` | AI.Agent | Read | Policy `ExplainUserAccessPolicy` |
| `exportCustomerData` | Customers | Security | Permission `ManageCustomers` |
| `exportReport` | Reports | Read | Policy `OpenReportPolicy` |
| `export_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `export_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `export_presentation_content` | CrestApps.Core.AI.Documents | - | Anyone |
| `export_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `export_word` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `extendEnrollment` | Learning | Write | Policy `ManageEnrollmentPolicy` |
| `extract_pdf_data` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_entities` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_images` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_links` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_structure` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_tables` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_text` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_presentation_content` | CrestApps.Core.AI.Documents | - | Anyone |
| `extract_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `fillShiftSchedule` | Workforce | Write | Policy `TeamSchedulesPolicy` |
| `fill_empty_tabular_cells` | CrestApps.Core.AI.Documents | - | Anyone |
| `fill_pdf_form` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `findAdminPage` | AI.Agent | Read | Permission `AccessAdminPanel` |
| `findAgentForTask` | CrestApps.Core.AI.A2A | - | Anyone |
| `findAppointmentSlots` | Scheduling | Read | Anyone |
| `findCalendarEvents` | Calendars | Read | Permission `AccessCalendars` |
| `findFreeTime` | Calendars | Read | Permission `AccessCalendars` |
| `findInvoices` | Invoicing | Read | Permission `ViewInvoices` |
| `findParty` | Users | Read | Policy `FindPartyPolicy` |
| `findSeoPages` | Seo | Read | Permission `ViewSeoReports` |
| `findServiceTerritory` | Geo | External | Policy `FindServiceTerritoryPolicy` |
| `findSkillHolders` | Skills | Read | Permission `ViewSkills` |
| `findToolsForTask` | CrestApps.Core.AI.A2A | - | Anyone |
| `find_pdf_sensitive_data` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `flatten_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `format_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `format_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `format_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `format_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `format_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `freeContactCenterAgent` | ContactCenter | Destructive | Policy `SupervisedAgentPolicy` |
| `generateCouponCodes` | Checkout | Write | Permission `ManageCoupons` |
| `generate_chart` | CrestApps.Core.AI | - | Anyone |
| `generate_file` | CrestApps.Core.AI.Documents | - | Anyone |
| `generate_image` | CrestApps.Core.AI | - | Anyone |
| `generate_pdf_outline` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `generate_slide_diagram` | CrestApps.Core.AI.Documents | - | Anyone |
| `generate_slide_image` | CrestApps.Core.AI.Documents | - | Anyone |
| `getAIContactMemory` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `getAccount` | Accounts | Read | Policy `ViewAccountPolicy` |
| `getAdherenceDay` | Workforce.ContactCenter | Read | Policy `TeamAdherencePolicy` |
| `getAgentFeedStatus` | AgenticCommerce | Read | Permission `ManageAgentFeeds` |
| `getAgreementBalance` | Agreements | Read | Policy `GetAgreementBalancePolicy` |
| `getAppointment` | Scheduling | Read | Permission `ViewAppointments` |
| `getAppointmentType` | Scheduling | Read | Permission `ManageScheduling` |
| `getApprovalRequest` | Approvals | Read | Policy `ApprovalRequestPolicy` |
| `getAsset` | Assets | Read | Permission `ViewAssets` |
| `getAuditTrailEvent` | AI.Agent | Read | Policy `ViewAuditTrailEventPolicy` |
| `getB2BAccountSummary` | Accounts.B2B | Read | Policy `ViewB2BAccountPolicy` |
| `getBooking` | Bookings | Read | Permission `ManageBookings` |
| `getCalendar` | Calendars | Read | Permission `AccessCalendars` |
| `getCalendarEvent` | Calendars | Read | Policy `ViewCalendarEventPolicy` |
| `getCallRecording` | ContactCenter | Read | Policy `CallRecordingPolicy` |
| `getCapacityPlanProjection` | Workforce.ContactCenter | Read | Permission `ManageWorkforceForecasts` |
| `getConnectedDataSet` | DataConnectors | Read | Permission `ManageConnectedDataSets` |
| `getContactCenterHealth` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `getContactCenterTimeStages` | Workforce.ContactCenter | Read | Permission `ManageTimeTrackerSettings` |
| `getContentItem` | AI.Agent | Read | Policy `ViewContentItemPolicy` |
| `getContentItemAccessRoles` | ContentAccessControl | Read | Policy `ContentItemAccessRolesPolicy` |
| `getContentItemById` | AI.Agent | Read | Policy `ViewPublishedContentItemPolicy` |
| `getContentItemSchema` | AI.Agent | Read | Policy `EditContentTypeItemsPolicy` |
| `getContentItemStructuredData` | Seo | Read | Policy `ViewStructuredDataPolicy` |
| `getContentPartDefinition` | AI.Agent | Read | Permission `ViewContentTypes` |
| `getContentTransferEntry` | ContentTransfer | Read | Policy `ContentTransferEntryPolicy` |
| `getContentTypeDefinition` | AI.Agent | Read | Permission `ViewContentTypes` |
| `getCoupon` | Checkout | Read | Permission `ManageCoupons` |
| `getCustomer` | Customers | Read | Permission `ViewCustomers` |
| `getCustomerStatement` | Invoicing | Read | Permission `ViewInvoices` |
| `getDispatchBoard` | Dispatch | Read | Permission `ViewDispatch` |
| `getFieldServiceKpis` | Dispatch | Read | Permission `ViewDispatch` |
| `getForecast` | Workforce.ContactCenter | Read | Permission `ManageWorkforceForecasts` |
| `getFundraisingCampaignProgress` | Fundraising | Read | Permission `ManageFundraising` |
| `getGiftCard` | Orders | Read | Permission `ManageGiftCards` |
| `getIndexProfile` | AI.Agent | Read | Permission `ManageIndexes` |
| `getInstallmentPlan` | Subscriptions | Read | Permission `ManageInstallmentPlans` |
| `getIntervalStatisticsStatus` | ContactCenter | Read | Permission `ViewContactCenterReports` |
| `getIntradayStatus` | Workforce.ContactCenter | Read | Permission `ManageWorkforceForecasts` |
| `getInvoice` | Invoicing | Read | Permission `ViewInvoices` |
| `getKnowledgeArticle` | KnowledgeBase | Read | Permission `View_KnowledgeArticle` |
| `getLearnerRecord` | Learning | Read | Policy `LearnerRecordPolicy` |
| `getLinkForContentItem` | AI.Agent | Read | Policy `LinkContentItemPolicy` |
| `getLiveAIVoiceCallTranscript` | ContactCenter | Read | Policy `LiveAIVoiceCallPolicy` |
| `getMarketingSegment` | Marketing | Read | Permission `ManageMarketing` |
| `getMediaFile` | AI.Agent | Read | Policy `ManageMediaPathPolicy` |
| `getMenuTree` | AI.Agent | Read | Policy `ViewMenuPolicy` |
| `getMessagingConversation` | Omnichannel.Messaging | Read | Policy `MessagingConversationPolicy` |
| `getMyAgentWorkState` | ContactCenter | Read | Permission `ContactCenterSignIntoQueues` |
| `getMyLearningProgress` | Learning.AI | Read | Permission `AccessLearning` |
| `getMyNextLesson` | Learning.AI | Read | Permission `AccessLearning` |
| `getMyTimeStatus` | TimeTracker | Read | Policy `OwnTimePolicy` |
| `getOmnichannelActivity` | Omnichannel.Managements | Read | Policy `OmnichannelActivityPolicy` |
| `getOpenIdApplication` | AI.Agent | Read | Permission `ManageApplications` |
| `getOrchardCoreRecipeJsonSchema` | AI.Agent | Read | Permission `Import` |
| `getOrder` | Orders | Read | Permission `ManageOrders` |
| `getOrderFulfillment` | Shipping | Read | Permission `FulfillOrders` |
| `getOrderReturn` | Orders | Read | Permission `ManageOrders` |
| `getPageMarkdown` | Seo | Read | Permission `ViewSeoReports` |
| `getPageSeoReport` | Seo | Read | Permission `ViewSeoReports` |
| `getPayProfile` | Payroll | Read | Policy `ViewPayProfilesPolicy`, and the person's password again |
| `getPayRun` | Payroll | Read | Policy `ViewPayRunPolicy`, and the person's password again |
| `getPayStatement` | Payroll | Read | Policy `ViewPayStatementPolicy`, and the person's password again |
| `getProductFeedStatus` | Products | Read | Permission `ManageProductFeeds` |
| `getPurchaseOrder` | Inventory | Read | Permission `ViewInventory` |
| `getRecord` | AI.Agent | Read | Policy `ReadAIRecordKindPolicy` |
| `getReport` | Reports | Read | Policy `OpenReportPolicy` |
| `getReportDataSetSchema` | Reports | Read | Permission `ManageOwnReportDesigns` |
| `getRobotsTxt` | AI.Agent | Read | Permission `ManageSeoSettings` |
| `getRole` | AI.Agent | Read | Permission `ViewRoles` |
| `getRoleInfo` | AI.Agent | Read | Permission `ViewRoles` |
| `getSampleContentItemForContentType` | AI.Agent | Read | Policy `EditContentTypeItemsPolicy` |
| `getSchemaOrgOptions` | Seo | Read | Permission `ViewContentTypes` |
| `getServiceAgreement` | WorkOrders | Read | Permission `ViewAgreements` |
| `getServiceLevelTimers` | ServiceLevels | Read | Policy `ServiceLevelTimersPolicy` |
| `getShiftSchedule` | Workforce | Read | Policy `TeamSchedulesPolicy` |
| `getShipmentLabelRates` | Shipping | Read | Permission `FulfillOrders` |
| `getSiteFeature` | AI.Agent | Read | Permission `ManageFeatures` |
| `getSiteSeoOverview` | Seo | Read | Permission `ViewSeoReports` |
| `getSiteSettings` | AI.Agent | Read | Policy `ManageSiteSettingsGroupPolicy` |
| `getStaffMember` | Staff | Read | Policy `ViewStaffRecordPolicy` |
| `getStaffPay` | Staff | Read | Policy `ViewStaffPayPolicy`, and the person's password again |
| `getStockItem` | Inventory | Read | Permission `ViewInventory` |
| `getStoreCart` | AgenticCommerce | Read | Anyone |
| `getStoreProduct` | AgenticCommerce | Read | Anyone |
| `getStoreSetupGuide` | Commerce | Read | Permission `SetUpStore` |
| `getStripeConnectionStatus` | Stripe | Read | Permission `ManageStripeSettings` |
| `getSubjectSkills` | Skills | Read | Permission `ViewSkills` |
| `getSubscription` | Subscriptions | Read | Permission `ManageSubscriptions` |
| `getTaxonomyTerms` | AI.Agent | Read | Policy `ViewTaxonomyPolicy` |
| `getTeamAvailability` | Calendars | Read | Permission `AccessCalendars` |
| `getTeamRequiredLearning` | Learning.Programs | Read | Permission `ViewTeamLearning` |
| `getTelnyxConnectionStatus` | Telnyx | Read | Permission `ManageTelephonySettings` |
| `getTenant` | AI.Agent | Read | Permission `ManageTenants` |
| `getTenantHierarchyOverview` | TenantHierarchy | Read | Permission `ManageTenantHierarchy` |
| `getTicket` | Tickets | Read | Policy `TicketPolicy` |
| `getTicketApproval` | Tickets | Read | Policy `TicketApprovalPolicy` |
| `getTimeTotals` | TimeTracker | Read | Permission `ViewTimeEntries` |
| `getTimeline` | Timeline | Read | Policy `TimelineRecordPolicy` |
| `getTimesheet` | Workforce | Read | Policy `TeamTimesheetsPolicy` |
| `getTransaction` | Transactions | Read | Permission `ManageTransactions` |
| `getUser` | AI.Agent | Read | Policy `ViewUserPolicy` |
| `getUserInfo` | AI.Agent | Read | Permission `View Users` |
| `getVendor` | Marketplace | Read | Permission `ManageMarketplace` |
| `getVisit` | Dispatch | Read | Permission `ViewDispatch` |
| `getWorkOrderSetting` | WorkOrders | Read | Policy `WorkOrderSettingPolicy` |
| `getWorkerTimeClock` | Workforce | Read | Policy `TeamTimesheetsPolicy` |
| `getWorkerTimeOff` | Workforce | Read | Policy `TeamTimeOffPolicy` |
| `getWorkflowActivity` | AI.Agent | Read | Permission `ManageWorkflows` |
| `getWorkflowInstance` | AI.Agent | Read | Permission `ManageWorkflows` |
| `getWorkflowType` | AI.Agent | Read | Permission `ManageWorkflows` |
| `get_document_metadata` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_pdf_form_fields` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `get_pdf_info` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `get_pdf_page_content` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `get_presentation_outline` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_presentation_theme` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_slide_content` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_survey_results` | Surveys.AI | Read | Policy `ViewSurveyResultsPolicy` |
| `get_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `get_word_document_outline` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `grantChildTenantAccess` | TenantHierarchy | Security | Permission `ManageChildAccess` |
| `group_slide_elements` | CrestApps.Core.AI.Documents | - | Anyone |
| `importLocalDncList` | DncRegistry | Write | Policy `ImportLocalDncListPolicy` |
| `importMediaFromUrl` | AI.Agent | External | Policy `ManageMediaPathPolicy` |
| `importOrchardCoreRecipe` | AI.Agent | Security | Permission `Import` |
| `importStockCounts` | Inventory | Write | Permission `ManageInventory` |
| `import_word` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `insert_slide_element` | CrestApps.Core.AI.Documents | - | Anyone |
| `inspect_image` | CrestApps.Core.AI.Documents | - | Anyone |
| `issueCreditNote` | Invoicing | External | Permission `ManageCreditNotes` |
| `issueGiftCard` | Orders | External | Permission `ManageGiftCards` |
| `issueInvoice` | Invoicing | Destructive | Policy `IssueInvoicePolicy` |
| `linkTicket` | Tickets | Write | Policy `TicketPolicy` |
| `link_slide_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `listA2AConnections` | AI.Agent | Read | Permission `ManageA2AConnections` |
| `listAIAlerts` | AI.Agent | Read | Permission `ManageAIQuality` |
| `listAIApiKeys` | AI.Agent | Read | Permission `ManageAIApiKeys` |
| `listAIConversations` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `listAIDataSources` | AI.DataSources | Read | Permission `ManageAIDataSources` |
| `listAIDeployments` | AI.Agent | Read | Permission `ManageAIDeployments` |
| `listAIFileSources` | AI.FileSources | Read | Permission `ManageFileSources` |
| `listAIPersonas` | AI.Agent | Read | Permission `ManageAIPersonas` |
| `listAIProfileDocuments` | AI.Documents | Read | Permission `ManageAIProfiles` |
| `listAIProfileTemplates` | AI.Agent | Read | Permission `ManageAIProfileTemplates` |
| `listAIProfileVersions` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `listAIProfiles` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `listAIProviderConnections` | AI.Agent | Read | Permission `ManageProviderConnections` |
| `listAITestCases` | AI.Agent | Read | Permission `ManageAIQuality` |
| `listAITestRuns` | AI.Agent | Read | Permission `ManageAIQuality` |
| `listAIToolInstances` | AI.Agent | Read | Permission `ManageAIToolInstances` |
| `listAITools` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `listAIVoices` | AI.Agent | Read | Permission `ManageAIDeployments` |
| `listAIWebCrawlers` | AI.WebCrawlers | Read | Permission `ManageWebCrawlers` |
| `listAccounts` | Accounts | Read | Policy `ListAccountsPolicy` |
| `listActivityBatches` | Omnichannel.Managements | Read | Permission `ManageActivityBatches` |
| `listAdherenceExceptions` | Workforce.ContactCenter | Read | Policy `TeamAdherencePolicy` |
| `listAdminMenus` | AI.Agent | Read | Permission `ManageAdminMenu` |
| `listAdminSchemes` | AI.Agent | Read | Permission `ApplyTheme` |
| `listAgentCheckouts` | AgenticCommerce | Read | Permission `ManageAgentPlatforms` |
| `listAppointmentTypes` | Scheduling | Read | Anyone |
| `listAppointmentWaitlist` | Scheduling | Read | Permission `ManageAppointments` |
| `listAppointments` | Scheduling | Read | Permission `ViewAppointments` |
| `listApprovalRequests` | Approvals | Read | Policy `ApprovalRequestPolicy` |
| `listAssets` | Assets | Read | Permission `ViewAssets` |
| `listAttendanceExceptions` | Workforce | Read | Policy `TeamTimesheetsPolicy` |
| `listAuditTrailEvents` | AI.Agent | Read | Permission `ViewAuditTrail` |
| `listAvailableAgents` | CrestApps.Core.AI.A2A | - | Anyone |
| `listBackgroundTasks` | AI.Agent | Read | Permission `ManageBackgroundTasks` |
| `listBookingDates` | Bookings | Read | Permission `ManageBookings` |
| `listBookings` | Bookings | Read | Permission `ManageBookings` |
| `listCalendarCategories` | Calendars | Read | Permission `AccessCalendars` |
| `listCalendars` | Calendars | Read | Permission `AccessCalendars` |
| `listCallRecordings` | ContactCenter | Read | Policy `CallRecordingPolicy` |
| `listCallbackRequests` | ContactCenter | Read | Policy `ListCallbackRequestsPolicy` |
| `listCertificates` | Skills | Read | Permission `ViewSkills` |
| `listChildTenantAccessGrants` | TenantHierarchy | Read | Permission `ManageChildAccess` |
| `listChildTenantFeatures` | TenantHierarchy | Read | Permission `ManageChildFeatures` |
| `listChildTenants` | TenantHierarchy | Read | Permission `ViewChildTenants` |
| `listClassifieds` | Classifieds | Read | Permission `ModerateClassifieds` |
| `listConnectedDataSets` | DataConnectors | Read | Permission `ManageConnectedDataSets` |
| `listContactCenterAgents` | ContactCenter | Read | Permission `ManageContactCenterAgents` |
| `listContentFieldDefinitions` | AI.Agent | Read | Permission `ViewContentTypes` |
| `listContentItemVersions` | AI.Agent | Read | Policy `ViewContentItemVersionsPolicy` |
| `listContentItems` | AI.Agent | Read | Policy `ListContentItemsPolicy` |
| `listContentPartsDefinitions` | AI.Agent | Read | Permission `ViewContentTypes` |
| `listContentTransferEntries` | ContentTransfer | Read | Policy `ListContentTransferEntriesPolicy` |
| `listContentTransferTypes` | ContentTransfer | Read | Policy `ListContentTransferTypesPolicy` |
| `listContentTypesDefinitions` | AI.Agent | Read | Permission `ViewContentTypes` |
| `listCoupons` | Checkout | Read | Permission `ManageCoupons` |
| `listCrmRecords` | Omnichannel.Managements | Read | Policy `ListCrmRecordsPolicy` |
| `listCustomers` | Customers | Read | Permission `ViewCustomers` |
| `listDataConnectionResources` | DataConnectors | Read | Permission `ManageConnectedDataSets` |
| `listDataConnections` | DataConnectors | Read | Permission `ManageDataConnections` |
| `listDataPipelineStepTypes` | AI.Agent | Read | Permission `ViewDataPipelines` |
| `listDeploymentPlans` | AI.Agent | Read | Policy `ListDeploymentPlansPolicy` |
| `listDisbursements` | Banking | Read | Policy `ListDisbursementsPolicy` |
| `listDynamicTranslations` | AI.Agent | Read | Permission `ViewDynamicTranslations` |
| `listEnrollments` | Learning | Read | Policy `ListEnrollmentsPolicy` |
| `listForecasts` | Workforce.ContactCenter | Read | Permission `ManageWorkforceForecasts` |
| `listFulfillmentRequests` | Fulfillment | Read | Permission `FulfillOrders` |
| `listGiftCards` | Orders | Read | Permission `ManageGiftCards` |
| `listIndexProfiles` | AI.Agent | Read | Permission `ManageIndexes` |
| `listInstallmentPlans` | Subscriptions | Read | Permission `ManageInstallmentPlans` |
| `listLaborRuleOverrides` | Workforce | Read | Policy `TeamLaborRulesPolicy` |
| `listLearnersExpiringSoon` | Learning.AI | Read | Permission `ViewLearnerRecords` |
| `listLiveAIVoiceCalls` | ContactCenter | Read | Permission `MonitorContactCenter` |
| `listLocalDncLists` | DncRegistry | Read | Permission `ManageDncRegistrySettings` |
| `listMcpConnections` | AI.Agent | Read | Permission `ManageMcpConnections` |
| `listMcpPrompts` | AI.Agent | Read | Permission `ManageMcpPrompts` |
| `listMcpResources` | AI.Agent | Read | Permission `ManageMcpResources` |
| `listMediaFiles` | AI.Agent | Read | Policy `ManageMediaPathPolicy` |
| `listMemberships` | Memberships | Read | Permission `ManageMemberships` |
| `listMessagingBroadcasts` | Omnichannel.Messaging | Read | Permission `SendGroupMessages` |
| `listMessagingConversations` | Omnichannel.Messaging | Read | Policy `ListMessagingConversationsPolicy` |
| `listMyOpenShifts` | Workforce | Read | Permission `UseWorkforcePortal` |
| `listNonStartupRecipes` | AI.Agent | Read | Permission `ManageRecipes` |
| `listNotInServiceNumbers` | Omnichannel.Managements | Read | Permission `ManageActivities` |
| `listNotifications` | AI.Agent | Read | Permission `ManageNotifications` |
| `listOmnichannelActivities` | Omnichannel.Managements | Read | Policy `OmnichannelActivityPolicy` |
| `listOpenIdApplications` | AI.Agent | Read | Permission `ManageApplications` |
| `listOpenIdScopes` | AI.Agent | Read | Permission `ManageScopes` |
| `listOpenShifts` | Workforce | Read | Policy `TeamShiftExchangePolicy` |
| `listOrchardCoreRecipeStepsAndSchemas` | AI.Agent | Read | Permission `Import` |
| `listOrderDownloads` | Downloads | Read | Permission `ManageDigitalDownloads` |
| `listOrderReturns` | Orders | Read | Permission `ManageOrders` |
| `listOrders` | Orders | Read | Permission `ManageOrders` |
| `listOverdueLearners` | Learning.AI | Read | Permission `ViewLearnerRecords` |
| `listPayProfiles` | Payroll | Read | Policy `ViewPayProfilesPolicy`, and the person's password again |
| `listPayRuns` | Payroll | Read | Policy `ListPayRunsPolicy` |
| `listPaymentIssues` | Transactions | Read | Permission `ManageRefunds` |
| `listPayments` | Transactions | Read | Permission `ManageRefunds` |
| `listPermissions` | AI.Agent | Read | Permission `ViewRoles` |
| `listPhoneNumberVerifications` | PhoneNumbers.Verifications | Read | Permission `RunPhoneNumberVerificationsReport` |
| `listPredictabilityPay` | Workforce | Read | Policy `TeamLaborRulesPolicy` |
| `listPriceLists` | Accounts.B2B | Read | Permission `ManageB2BAccounts` |
| `listProductReviews` | Reviews | Read | Permission `ManageProductReviews` |
| `listProducts` | Products | Read | Policy `ListProductsPolicy` |
| `listPurchaseOrders` | Inventory | Read | Permission `ViewInventory` |
| `listQueries` | AI.Agent | Read | Permission `ManageQueries` |
| `listRateLimitPolicies` | AI.Agent | Read | Permission `ManageRateLimits` |
| `listRecords` | AI.Agent | Read | Policy `ReadAIRecordKindPolicy` |
| `listRefunds` | Transactions | Read | Permission `ManageRefunds` |
| `listRegisterShifts` | PointOfSale | Read | Permission `ManageRegisters` |
| `listReportDataSets` | Reports | Read | Permission `ManageOwnReportDesigns` |
| `listReportGroups` | Reports | Read | Permission `ManageReportGroups` |
| `listReportSubscriptions` | Reports | Read | Permission `ManageReportSubscriptions` |
| `listReportViews` | Reports | Read | Policy `ReportViewPolicy` |
| `listReports` | Reports | Read | Policy `OpenReportPolicy` |
| `listRequiredLearningPeople` | Learning.Programs | Read | Permission `ManageRequiredLearning` |
| `listRoles` | AI.Agent | Read | Permission `ViewRoles` |
| `listSecrets` | AI.Agent | Read | Permission `ViewSecrets` |
| `listServiceLevelRisks` | ServiceLevels | Read | Policy `ListServiceLevelRisksPolicy` |
| `listServiceTerritories` | Geo | Read | Permission `ManageGeoTerritories` |
| `listShapeAlternates` | AI.Agent | Read | Permission `ViewContentTypes` |
| `listSharedLinks` | AI.Agent | Read | Permission `ManageSharedLinks` |
| `listSharedVoicemails` | ContactCenter | Read | Policy `SharedVoicemailPolicy` |
| `listShiftSchedules` | Workforce | Read | Policy `TeamSchedulesPolicy` |
| `listShiftTrades` | Workforce | Read | Policy `TeamShiftExchangePolicy` |
| `listShortcodes` | AI.Agent | Read | Any signed-in user |
| `listSiteFeature` | AI.Agent | Read | Permission `ManageFeatures` |
| `listSiteProvisioningJobs` | Subscriptions | Read | Permission `ManageSubscriptions` |
| `listSiteSettingsGroups` | AI.Agent | Read | Permission `AccessAdminPanel` |
| `listSitemaps` | AI.Agent | Read | Permission `ManageSitemaps` |
| `listSkills` | Skills | Read | Permission `ViewSkills` |
| `listStaffCapabilities` | Staff | Read | Permission `ViewStaff` |
| `listStartupRecipes` | AI.Agent | Read | Permission `ManageTenants` |
| `listStockItems` | Inventory | Read | Permission `ViewInventory` |
| `listStockLocations` | Inventory | Read | Permission `ViewInventory` |
| `listSubjectFlows` | Omnichannel.Managements | Read | Permission `ManageSubjectFlows` |
| `listSubscriptions` | Subscriptions | Read | Permission `ManageSubscriptions` |
| `listTeamMembers` | Teams | Read | Permission `ManageTeams` |
| `listTelnyxNumbers` | Telnyx | Read | Permission `ManageTelephonySettings` |
| `listTenant` | AI.Agent | Read | Permission `ManageTenants` |
| `listTenantFeatureProfiles` | AI.Agent | Read | Permission `ManageTenantFeatureProfiles` |
| `listTicketOptions` | Tickets | Read | Policy `TicketDeskPolicy` |
| `listTimeEntries` | TimeTracker | Read | Permission `ViewTimeEntries` |
| `listTimeOffRequests` | Workforce | Read | Policy `TeamTimeOffPolicy` |
| `listTimeZoneMaps` | TimeZones | Read | Permission `ManageTimeZoneMaps` |
| `listTimeZones` | AI.Agent | Read | Anyone |
| `listTimesheets` | Workforce | Read | Policy `TeamTimesheetsPolicy` |
| `listTransactions` | Transactions | Read | Permission `ManageTransactions` |
| `listUrlRewriteRules` | AI.Agent | Read | Permission `ManageUrlRewritingRules` |
| `listUsers` | AI.Agent | Read | Permission `ListUsers` |
| `listVisits` | Dispatch | Read | Permission `ViewDispatch` |
| `listVoiceMedia` | ContactCenter | Read | Permission `ManageContactCenterVoiceMedia` |
| `listWebhookDeliveries` | Webhooks | Read | Permission `ManageCommerceWebhooks` |
| `listWebhookEvents` | Webhooks | Read | Permission `ManageCommerceWebhooks` |
| `listWebhooks` | Webhooks | Read | Permission `ManageCommerceWebhooks` |
| `listWorkOrderSettings` | WorkOrders | Read | Policy `WorkOrderSettingPolicy` |
| `listWorkOrders` | WorkOrders | Read | Permission `ViewWorkOrders` |
| `listWorkflowActivities` | AI.Agent | Read | Permission `ManageWorkflows` |
| `listWorkflowInstances` | AI.Agent | Read | Permission `ManageWorkflows` |
| `listWorkflowTypeVersions` | AI.Agent | Read | Permission `ManageWorkflows` |
| `listWorkflowTypes` | AI.Agent | Read | Permission `ManageWorkflows` |
| `list_recent_conversations` | CrestApps.Core.AI | - | Anyone |
| `list_surveys` | Surveys.AI | Read | Permission `ViewSurveyResponses` |
| `list_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `list_user_memories` | CrestApps.Core.AI | - | Anyone |
| `loadActivityBatch` | Omnichannel.Managements | External | Permission `ManageActivityBatches` |
| `localizeContentItem` | AI.Agent | Write | Policy `LocalizeContentItemPolicy` |
| `logTicketTime` | Tickets | Write | Policy `TicketPolicy` |
| `manage_pdf_annotations` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `manage_pdf_attachments` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `manage_pdf_layers` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `manage_word_comments` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `manage_word_protection` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `manage_word_revisions` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `manage_word_styles` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `markNotifications` | AI.Agent | Write | Permission `ManageNotifications` |
| `markPurchaseOrderOrdered` | Inventory | Write | Permission `ManageInventory` |
| `mcp_invoke` | CrestApps.Core.AI.Mcp | - | Anyone |
| `mergeTickets` | Tickets | Destructive | Policy `TicketPolicy` |
| `moderateClassified` | Classifieds | External | Permission `ModerateClassifieds` |
| `moderateProductReview` | Reviews | Write | Permission `ManageProductReviews` |
| `moveCalendarEvent` | Calendars | External | Permission `AccessCalendars` |
| `moveChildTenant` | TenantHierarchy | Security | Permission `ManageTenantHierarchy` |
| `moveMediaFiles` | AI.Agent | Write | Policy `ManageMediaPathPolicy` |
| `move_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `move_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `ocr_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `optimize_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `pauseOrResumeRecurringPlan` | Invoicing | Write | Permission `ManageRecurringInvoices` |
| `payrollMyPayStatement` | Payroll | Read | Policy `ViewOwnPayPolicy`, and the person's password again |
| `payrollPayRunChanges` | Payroll | Read | Policy `ViewPayRunPolicy`, and the person's password again |
| `postIntradayOffer` | Workforce.ContactCenter | Write | Permission `ManageWorkforceForecasts` |
| `postOpenShift` | Workforce | Write | Policy `TeamShiftExchangePolicy` |
| `prepareInvoiceBatch` | Invoicing | Read | Permission `ManageInvoices` |
| `prepareTicketReplies` | Tickets | Read | Policy `TicketRepliesPolicy` |
| `prepareTimesheets` | Workforce | Write | Policy `TeamTimesheetsPolicy` |
| `pressKeys` | Omnichannel.Voice.Core | Write | Anyone |
| `previewActivityBatch` | Omnichannel.Managements | Read | Permission `ManageActivityBatches` |
| `previewAgreementBilling` | Agreements.Invoicing | Read | Policy `PreviewAgreementBillingPolicy` |
| `previewConnectedDataSet` | DataConnectors | Read | Policy `PreviewConnectedDataSetPolicy` |
| `previewCreditNote` | Invoicing | Write | Permission `ManageCreditNotes` |
| `previewInvoiceAction` | Invoicing | Read | Policy `PreviewInvoiceActionPolicy` |
| `previewPay` | Payroll | Read | Policy `ViewPayProfilesPolicy`, and the person's password again |
| `previewRecurringPlan` | Invoicing | Read | Permission `ManageRecurringInvoices` |
| `previewRefund` | Orders | Read | Permission `ManageOrders` |
| `previewRequiredLearning` | Learning.Programs | Read | Permission `ManageRequiredLearning` |
| `previewTransactionAction` | Transactions | Read | Permission `ManageTransactions` |
| `preview_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `preview_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `preview_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `preview_word` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `processPayRun` | Payroll | External | Policy `ProcessPayRunPolicy`, and the person's password again |
| `proposeContentEdit` | Seo | Write | Policy `EditSeoContentItemPolicy` |
| `protect_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `publishContentItem` | AI.Agent | Write | Policy `PublishContentItemDraftPolicy` |
| `publishShiftSchedule` | Workforce | External | Policy `TeamSchedulesPolicy` |
| `purgeOmnichannelActivities` | Omnichannel.Managements | Destructive | Permission `PurgeActivity` |
| `pushAgentFeeds` | AgenticCommerce | External | Permission `ManageAgentFeeds` |
| `queryChatSessionMetrics` | AI.Agent | Read | Permission `ViewChatAnalytics` |
| `queryReportData` | Reports | Read | Permission `ManageOwnReportDesigns` |
| `query_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `queueSeoAudits` | Seo | Write | Permission `RunSeoAudits` |
| `read_document` | CrestApps.Core.AI.Documents | - | Anyone |
| `rebuildIndexProfile` | AI.Agent | Destructive | Permission `ManageIndexes` |
| `rebuildIntervalStatistics` | ContactCenter | Write | Permission `ManageContactCenter` |
| `receiveOrderReturn` | Orders | Write | Permission `ManageOrders` |
| `receivePurchaseOrder` | Inventory | Write | Permission `ManageInventory` |
| `recordAssetMeterReading` | Assets | Write | Permission `ManageAssets` |
| `recordContactOptOut` | Omnichannel.Managements | Write | Policy `ContactConsentPolicy` |
| `recordInvoicePayment` | Invoicing | External | Permission `RecordInvoicePayments` |
| `recordTransactionPayment` | Transactions | External | Permission `ManageTransactions` |
| `recordWorkOrderPartUsed` | WorkOrders | Write | Permission `ManageWorkOrders` |
| `redact_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `reforecastIntraday` | Workforce.ContactCenter | Write | Permission `ManageWorkforceForecasts` |
| `refreshConnectedDataSet` | DataConnectors | External | Permission `RefreshConnectedDataSets` |
| `refresh_slide_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `refundOrder` | Orders | External | Permission `ManageOrders` |
| `refundPayment` | Transactions | External | Permission `ManageRefunds` |
| `regenerateProductFeedKey` | Products | Security | Permission `ManageProductFeeds` |
| `reissuePayStatementPayment` | Payroll | External | Policy `VoidPayStatementPolicy`, and the person's password again |
| `reloadTenant` | AI.Agent | Write | Permission `ManageTenants` |
| `removeChildTenant` | TenantHierarchy | Security | Permission `RemoveChildTenants` |
| `removeContentPartDefinition` | AI.Agent | Destructive | Permission `EditContentTypes` |
| `removeContentPartField` | AI.Agent | Destructive | Permission `EditContentTypes` |
| `removeContentTypeDefinition` | AI.Agent | Destructive | Permission `EditContentTypes` |
| `removeContentTypePart` | AI.Agent | Destructive | Permission `EditContentTypes` |
| `removeFromAppointmentWaitlist` | Scheduling | Write | Permission `ManageAppointments` |
| `removeNestedContentItem` | AI.Agent | Destructive | Policy `EditNestedContentItemPolicy` |
| `removeParentTenant` | TenantHierarchy | Security | Permission `ManageTenantHierarchy` |
| `removeTenant` | AI.Agent | Security | Permission `ManageTenants` |
| `removeTimesheetLine` | Workforce | Destructive | Policy `TeamTimesheetsPolicy` |
| `removeTimesheetPunch` | Workforce | Destructive | Policy `TeamTimesheetsPolicy` |
| `remove_pdf_security` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `remove_user_memory` | CrestApps.Core.AI | - | Anyone |
| `remove_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `requestInvoiceDeposit` | Invoicing | Write | Permission `ManageInvoices` |
| `requestTimeOffForWorker` | Workforce | Write | Policy `TeamTimeOffPolicy` |
| `rerunWorkflowInstances` | AI.Agent | Destructive | Policy `RerunWorkflowInstancesPolicy` |
| `resendOrderConfirmation` | Orders | External | Permission `ManageOrders` |
| `resetCalendarFeedAddress` | Calendars | Security | Permission `AccessCalendars` |
| `resetUserSignInFactors` | AI.Agent | Security | Policy `ResetUserSignInFactorsPolicy` |
| `resolvePaymentIssue` | Transactions | Write | Permission `ManageRefunds` |
| `resolveRefund` | Transactions | External | Permission `ManageRefunds` |
| `resolveSiteProvisioningJob` | Subscriptions | Write | Permission `ManageSubscriptions` |
| `respondToCalendarEvent` | Calendars | Write | Permission `AccessCalendars` |
| `restoreAIProfileVersion` | AI.Agent | Security | Policy `RestoreAIProfileVersionPolicy` |
| `restoreChildTenant` | TenantHierarchy | Security | Permission `RemoveChildTenants` |
| `restoreContentItemVersion` | AI.Agent | Write | Policy `RestoreContentItemVersionPolicy` |
| `restoreReportDesignVersion` | Reports | Write | Policy `ChangeReportDesignPolicy` |
| `resyncVoiceMedia` | ContactCenter | External | Permission `ManageContactCenterVoiceMedia` |
| `retryChildTenantSetup` | TenantHierarchy | Security | Permission `CreateChildTenants` |
| `retryPhoneNumberVerifications` | PhoneNumbers.Verifications | External | Permission `VerifyPhoneNumbers` |
| `reverseTransactionEntry` | Transactions | External | Permission `ManageTransactions` |
| `reviseInvoice` | Invoicing | Write | Policy `ReviseInvoicePolicy` |
| `revokeChildTenantAccess` | TenantHierarchy | Security | Permission `ManageChildAccess` |
| `revokeSharedLink` | AI.Agent | Security | Permission `ManageSharedLinks` |
| `rotateWebhookSecret` | Webhooks | Security | Permission `ManageCommerceWebhooks` |
| `runAIFileSource` | AI.FileSources | External | Permission `ManageFileSources` |
| `runAITests` | AI.Agent | Write | Permission `ManageAIQuality` |
| `runAIWebCrawler` | AI.WebCrawlers | External | Permission `ManageWebCrawlers` |
| `runBackgroundTask` | AI.Agent | Destructive | Permission `ManageBackgroundTasks` |
| `runQuery` | AI.Agent | Read | Policy `RunQueryPolicy` |
| `runRecurringPlanNow` | Invoicing | External | Permission `ManageRecurringInvoices` |
| `runReport` | Reports | Read | Policy `OpenReportPolicy` |
| `runRequiredLearning` | Learning.Programs | External | Permission `ManageRequiredLearning` |
| `runServiceAgreement` | WorkOrders | Write | Permission `ManageAgreements` |
| `runStoreSetupStep` | Commerce | Security | Permission `SetUpStore` |
| `runWorkflowType` | AI.Agent | Destructive | Permission `ExecuteWorkflows` |
| `sanitize_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `saveA2AConnection` | AI.Agent | External | Permission `ManageA2AConnections` |
| `saveAIApiKey` | AI.Agent | Security | Permission `ManageAIApiKeys` |
| `saveAIDataSource` | AI.Agent | Write | Policy `SaveAIDataSourcePolicy` |
| `saveAIDeployment` | AI.Agent | External | Permission `ManageAIDeployments` |
| `saveAIFileSource` | AI.FileSources | Write | Permission `ManageFileSources` |
| `saveAIPersona` | AI.Agent | Security | Permission `ManageAIPersonas` |
| `saveAIProfile` | AI.Agent | Security | Policy `SaveAIProfilePolicy` |
| `saveAIProfileTemplate` | AI.Agent | Security | Permission `ManageAIProfileTemplates` |
| `saveAIToolInstance` | AI.Agent | External | Policy `ManageAIToolInstancePolicy` |
| `saveAIWebCrawler` | AI.WebCrawlers | External | Permission `ManageWebCrawlers` |
| `saveAccountLocation` | Accounts | Write | Policy `EditAccountPolicy` |
| `saveActivityBatch` | Omnichannel.Managements | Write | Permission `ManageActivityBatches` |
| `saveAdminMenu` | AI.Agent | Write | Permission `ManageAdminMenu` |
| `saveAdminScheme` | AI.Agent | Write | Permission `ApplyTheme` |
| `saveAppointmentType` | Scheduling | Write | Permission `ManageScheduling` |
| `saveB2BAccountSettings` | Accounts.B2B | Write | Policy `EditB2BAccountPolicy` |
| `saveBookingDate` | Bookings | Write | Permission `ManageBookings` |
| `saveBusinessHoursCalendar` | ContactCenter | Write | Permission `ManageBusinessHoursSchedules` |
| `saveCalendar` | Calendars | Security | Policy `SaveCalendarPolicy` |
| `saveCalendarCategory` | Calendars | Write | Policy `ChangeCalendarCategoryPolicy` |
| `saveCertificate` | Skills | Write | Policy `ChangeSkillSubjectPolicy` |
| `saveCertificationType` | Skills | Write | Permission `ManageSkills` |
| `saveChildTenant` | TenantHierarchy | Security | Policy `CreateOrManageChildTenantPolicy` |
| `saveConnectedDataSet` | DataConnectors | Write | Permission `ManageConnectedDataSets` |
| `saveContactCenterAgent` | ContactCenter | Security | Permission `ManageContactCenterAgents` |
| `saveContactCenterEntryPoint` | ContactCenter | Write | Permission `ManageContactCenterQueues` |
| `saveContactCenterQueue` | ContactCenter | Write | Permission `ManageContactCenterQueues` |
| `saveContactCenterTimeStages` | Workforce.ContactCenter | Write | Permission `ManageTimeTrackerSettings` |
| `saveContentPartField` | AI.Agent | Security | Permission `EditContentTypes` |
| `saveContentTypePart` | AI.Agent | Security | Permission `EditContentTypes` |
| `saveCoupon` | Checkout | Write | Permission `ManageCoupons` |
| `saveCrmRecord` | Omnichannel.Managements | Write | Policy `SaveCrmRecordPolicy` |
| `saveCustomer` | Customers | Write | Permission `ManageCustomers` |
| `saveCustomerAddress` | Customers | Write | Permission `ManageCustomers` |
| `saveDataConnection` | DataConnectors | External | Permission `ManageDataConnections` |
| `saveDeploymentPlan` | AI.Agent | Write | Permission `ManageDeploymentPlan` |
| `saveDraftOrder` | Orders | Write | Permission `ManageOrders` |
| `saveDraftShift` | Workforce | Write | Policy `TeamSchedulesPolicy` |
| `saveDynamicTranslations` | AI.Agent | Write | Policy `ManageCultureTranslationsPolicy` |
| `saveIndexProfile` | AI.Agent | Write | Permission `ManageIndexes` |
| `saveMcpConnection` | AI.Agent | External | Permission `ManageMcpConnections` |
| `saveMcpPrompt` | AI.Agent | Security | Permission `ManageMcpPrompts` |
| `saveMcpResource` | AI.Agent | Security | Permission `ManageMcpResources` |
| `saveMenuItem` | AI.Agent | Write | Policy `EditMenuPolicy` |
| `saveNestedContentItem` | AI.Agent | Write | Policy `EditNestedContentItemPolicy` |
| `saveOmnichannelAddress` | Omnichannel.Managements | Write | Permission `ManageChannelEndpoints` |
| `saveOmnichannelCadence` | Omnichannel.Managements | Write | Permission `ManageCadences` |
| `saveParentTenant` | TenantHierarchy | Security | Permission `ManageTenantHierarchy` |
| `savePriceList` | Accounts.B2B | Write | Permission `ManageB2BAccounts` |
| `saveProductVariants` | Products | Write | Policy `EditProductPolicy` |
| `savePurchaseOrder` | Inventory | Write | Permission `ManageInventory` |
| `saveRecord` | AI.Agent | Write | Policy `WriteAIRecordKindPolicy` |
| `saveRecurringInvoicePlan` | Invoicing | Write | Permission `ManageRecurringInvoices` |
| `saveReportDesign` | Reports | Write | Policy `ChangeReportDesignPolicy` |
| `saveReportGroup` | Reports | Write | Permission `ManageReportGroups` |
| `saveReportSubscription` | Reports | External | Policy `ReportSubscriptionPolicy` |
| `saveReportView` | Reports | Write | Policy `ReportViewPolicy` |
| `saveRole` | AI.Agent | Security | Permission `ManageRoles` |
| `saveServiceAgreement` | WorkOrders | Write | Permission `ManageAgreements` |
| `saveServiceTerritory` | Geo | Write | Permission `ManageGeoTerritories` |
| `saveSitemap` | AI.Agent | Write | Permission `ManageSitemaps` |
| `saveSkill` | Skills | Write | Permission `ManageSkills` |
| `saveSkillAssignment` | Skills | Write | Policy `ChangeSkillSubjectPolicy` |
| `saveStaffCapability` | Staff | Write | Permission `ManageStaff` |
| `saveStaffMember` | Staff | Write | Policy `ManageStaffMemberPolicy` |
| `saveStockLocation` | Inventory | Write | Permission `ManageInventory` |
| `saveSubjectAction` | Omnichannel.Managements | Write | Permission `ManageSubjectFlows` |
| `saveTaxonomyTerm` | AI.Agent | Write | Policy `EditTaxonomyPolicy` |
| `saveTenantFeatureProfile` | AI.Agent | Security | Permission `ManageTenantFeatureProfiles` |
| `saveTimeEntry` | TimeTracker | Write | Permission `ManageTimeEntries` |
| `saveTimesheetPunch` | Workforce | Write | Policy `TeamTimesheetsPolicy` |
| `saveUrlRewriteRule` | AI.Agent | Security | Permission `ManageUrlRewritingRules` |
| `saveUser` | AI.Agent | Security | Policy `EditUserPolicy` |
| `saveVoiceMedia` | ContactCenter | Write | Policy `SaveVoiceMediaPolicy` |
| `saveWebhook` | Webhooks | External | Permission `ManageCommerceWebhooks` |
| `saveWorkOrderSetting` | WorkOrders | Write | Policy `WorkOrderSettingPolicy` |
| `save_user_memory` | CrestApps.Core.AI | - | Anyone |
| `scheduleContentItem` | AI.Agent | Write | Policy `PublishContentItemPolicy` |
| `searchAIDataSource` | AI.DataSources | Read | Permission `ManageAIDataSources` |
| `searchForContentItems` | AI.Agent | Read | Permission `EditContent` |
| `searchForUsers` | AI.Agent | Read | Permission `ManageUsers` |
| `searchIndex` | AI.Agent | Read | Policy `SearchIndexPolicy` |
| `searchKnowledgeBase` | KnowledgeBase | Read | Permission `View_KnowledgeArticle` |
| `searchSiteFeature` | AI.Agent | Read | Permission `ManageFeatures` |
| `searchStoreProducts` | AgenticCommerce | Read | Anyone |
| `searchTelnyxAvailableNumbers` | Telnyx | Read | Permission `ManageTelephonySettings` |
| `searchTickets` | Tickets | Read | Policy `TicketDeskPolicy` |
| `search_conversation` | CrestApps.Core.AI | - | Anyone |
| `search_data_sources` | CrestApps.Core.AI | - | Anyone |
| `search_documents` | CrestApps.Core.AI.Documents | - | Anyone |
| `search_past_conversations` | CrestApps.Core.AI | - | Anyone |
| `search_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `search_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `search_user_memories` | CrestApps.Core.AI | - | Anyone |
| `search_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `sendEmail` | AI.Agent | External | Policy `SendEmailPolicy` |
| `sendEstimate` | Invoicing | External | Permission `ManageEstimates` |
| `sendInvoiceReminder` | Invoicing | External | Permission `ManageInvoices` |
| `sendInvoiceStatement` | Invoicing | External | Permission `ManageInvoices` |
| `sendMarketingCampaign` | Marketing | External | Permission `ManageMarketing` |
| `sendMarketingCampaignTest` | Marketing | External | Permission `ManageMarketing` |
| `sendMessageToContactCenterAgent` | ContactCenter | Write | Policy `SupervisedAgentPolicy` |
| `sendMessagingBroadcast` | Omnichannel.Messaging | External | Policy `SendMessagingBroadcastPolicy` |
| `sendMessagingMessage` | Omnichannel.Messaging | External | Policy `MessagingConversationPolicy` |
| `sendNoteToLiveAIVoiceCall` | ContactCenter | External | Policy `SendNoteToLiveAIVoiceCallPolicy` |
| `sendNotification` | AI.Agent | External | Permission `SendNotificationsWithAITools` |
| `sendOrderInvoice` | Orders | External | Permission `ManageOrders` |
| `sendOrderToFulfillmentPartners` | Fulfillment | External | Permission `FulfillOrders` |
| `sendReportSubscription` | Reports | External | Policy `ReportSubscriptionPolicy` |
| `sendSmsMessage` | AI.Agent | External | Anyone |
| `sendTestEmail` | AI.Agent | External | Permission `ManageEmailSettings` |
| `sendTestSms` | AI.Agent | External | Permission `ManageSmsSettings` |
| `sendTicketReplies` | Tickets | External | Policy `TicketRepliesPolicy` |
| `sendTransactionNotice` | Transactions | External | Permission `ManageTransactions` |
| `sendWebhookDelivery` | Webhooks | External | Permission `ManageCommerceWebhooks` |
| `setAIDeploymentPricing` | AI.Agent | Write | Permission `ManageAIDeployments` |
| `setAIProfileCapabilities` | AI.Agent | Security | Policy `SetAIProfileCapabilitiesPolicy` |
| `setAccountMembers` | Accounts | Security | Policy `EditAccountMembersPolicy` |
| `setAccountTeam` | Accounts | Security | Policy `EditAccountTeamPolicy` |
| `setAppointmentStatus` | Scheduling | Write | Permission `ManageAppointments` |
| `setCertificateStatus` | Skills | Write | Policy `ChangeSkillSubjectPolicy` |
| `setChildTenantFeatures` | TenantHierarchy | Security | Permission `ManageChildFeatures` |
| `setContactCenterAgentState` | ContactCenter | Write | Policy `SupervisedAgentPolicy` |
| `setContentImportState` | ContentTransfer | Write | Policy `ContentTransferEntryPolicy` |
| `setContentItemAccessRoles` | ContentAccessControl | Security | Policy `ContentItemAccessRolesPolicy` |
| `setContentItemSchemaOrg` | Seo | Write | Policy `EditSeoContentItemPolicy` |
| `setDefaultAdminScheme` | AI.Agent | Write | Permission `ApplyTheme` |
| `setEnrollmentStatus` | Learning | Destructive | Policy `ManageEnrollmentPolicy` |
| `setHomepage` | AI.Agent | Write | Policy `SetHomepagePolicy` |
| `setLocalDncListImportState` | DncRegistry | Write | Permission `ManageDncRegistrySettings` |
| `setMessagingAvailability` | Omnichannel.Messaging | Write | Permission `UseMessagingWorkspace` |
| `setNumberNotInService` | Omnichannel.Managements | Write | Permission `ManageActivities` |
| `setOrderDownloadAccess` | Downloads | Write | Permission `ManageDigitalDownloads` |
| `setPartyCollectionSettings` | Transactions | Write | Permission `ManageTransactions` |
| `setRateLimitPolicyEnabled` | AI.Agent | Security | Permission `ManageRateLimits` |
| `setReportShareLink` | Reports | Security | Policy `ChangeReportDesignPolicy` |
| `setSubscriptionPaused` | Subscriptions | External | Permission `ManageSubscriptions` |
| `setTelnyxNumberCallerName` | Telnyx | External | Permission `ManageTelephonySettings` |
| `setTransactionRemindersPaused` | Transactions | Write | Permission `ManageTransactions` |
| `setUserAccountState` | AI.Agent | Security | Policy `EditUserAccountsPolicy` |
| `setUserAvatar` | Users | Write | Policy `EditUserProfilePolicy` |
| `setUserDisplayName` | Users | Write | Policy `EditUserProfilePolicy` |
| `setUserRoles` | AI.Agent | Security | Policy `SetUserRolesPolicy` |
| `setVisitStatus` | Dispatch | External | Permission `ManageDispatch` |
| `setWorkOrderStatus` | WorkOrders | Write | Permission `ManageWorkOrders` |
| `setWorkflowTypeEnabled` | AI.Agent | Security | Permission `ManageWorkflows` |
| `set_presentation_footer` | CrestApps.Core.AI.Documents | - | Anyone |
| `set_slide_background` | CrestApps.Core.AI.Documents | - | Anyone |
| `set_word_page_background` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `set_word_page_layout` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `setupTenant` | AI.Agent | Security | Permission `ManageTenants` |
| `shareCalendar` | Calendars | Security | Permission `AccessCalendars` |
| `shareCallRecording` | ContactCenter | Security | Permission `ListenToAllCallRecordings` |
| `shareReportDesign` | Reports | Security | Policy `ChangeReportDesignPolicy` |
| `shipShipment` | Shipping | External | Permission `FulfillOrders` |
| `sign_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `staffFind` | Staff | Read | Permission `ViewStaff` |
| `staffReportingLine` | Staff | Read | Permission `ViewStaff` |
| `startAIActivity` | Omnichannel.Managements | External | Permission `EditActivity` |
| `startStoreCheckout` | AgenticCommerce | Write | Anyone |
| `submitPayRun` | Payroll | Write | Policy `PreparePayRunPolicy` |
| `submitToIndexNow` | Seo | External | Permission `ManageAdvancedSeoSettings` |
| `summarizeAIQuality` | AI.Agent | Read | Permission `ManageAIQuality` |
| `summarizeReceivables` | Invoicing | Read | Permission `ViewInvoices` |
| `summarize_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `syncAIDataSource` | AI.DataSources | External | Permission `ManageAIDataSources` |
| `syncInventory` | Inventory | Write | Permission `ManageInventory` |
| `synchronizeIndexProfile` | AI.Agent | Write | Permission `ManageIndexes` |
| `tag_pdf_accessibility` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `terminateStaffMember` | Staff | Destructive | Policy `ManageStaffMemberPolicy` |
| `testAIProfile` | AI.Agent | External | Policy `QueryAIProfilePolicy` |
| `testDataConnection` | DataConnectors | External | Permission `ManageDataConnections` |
| `testShippingRates` | Shipping | Read | Permission `ManageShipping` |
| `transferMessagingConversation` | Omnichannel.Messaging | Write | Policy `MessagingConversationPolicy` |
| `transferStock` | Inventory | Write | Permission `ManageInventory` |
| `triggerWorkflowSignal` | AI.Agent | Destructive | Permission `ExecuteWorkflows` |
| `undo_presentation_change` | CrestApps.Core.AI.Documents | - | Anyone |
| `unmakeParentTenant` | TenantHierarchy | Security | Permission `ManageTenantHierarchy` |
| `unpublishContentItem` | AI.Agent | Write | Policy `PublishContentItemPolicy` |
| `updateCalendarEvent` | Calendars | External | Permission `AccessCalendars` |
| `updateDraftInvoice` | Invoicing | Write | Permission `ManageInvoices` |
| `updateGiftCard` | Orders | Write | Permission `ManageGiftCards` |
| `updateMessagingConversation` | Omnichannel.Messaging | Write | Policy `MessagingConversationPolicy` |
| `updateOmnichannelActivities` | Omnichannel.Managements | External | Policy `OmnichannelActivityEditPolicy` |
| `updateOrderReturnStatus` | Orders | External | Permission `ManageOrders` |
| `updateProductPricing` | Products | Write | Policy `EditProductPolicy` |
| `updateSearchOptimization` | Seo | Write | Policy `EditSeoContentItemPolicy` |
| `updateSeoMetadata` | Seo | Write | Policy `EditSeoContentItemPolicy` |
| `updateSharedVoicemail` | ContactCenter | Write | Policy `SharedVoicemailPolicy` |
| `updateShipmentStatus` | Shipping | Write | Permission `FulfillOrders` |
| `updateSiteSettings` | AI.Agent | Security | Policy `ManageSiteSettingsGroupPolicy` |
| `updateTicket` | Tickets | Write | Policy `TicketPolicy` |
| `updateVisit` | Dispatch | Write | Permission `ManageDispatch` |
| `updateWorkOrder` | WorkOrders | Write | Permission `ManageWorkOrders` |
| `update_presentation_sections` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_presentation_theme` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_slide_chart` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_slide_element` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_slide_master` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_slide_table` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_slide_text` | CrestApps.Core.AI.Documents | - | Anyone |
| `update_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `update_word_table` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `validate_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `validate_pdf_compliance` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `validate_pdf_form` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `verify_pdf_signature` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `viewAIConversation` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `viewAIProfile` | AI.Agent | Read | Permission `ManageAIProfiles` |
| `view_document_figure` | CrestApps.Core.AI.Documents | - | Anyone |
| `voidInvoice` | Invoicing | Destructive | Permission `VoidInvoices` |
| `voidPayStatement` | Payroll | Destructive | Policy `VoidPayStatementPolicy`, and the person's password again |
| `workOrderCreate` | Dispatch | Write | Permission `ManageWorkOrders` |
| `workOrderStatus` | Dispatch | Read | Permission `ViewWorkOrders` |
| `workOrderSummarize` | Dispatch | Read | Permission `ViewWorkOrders` |
| `workforceExplainViolations` | Workforce | Read | Policy `TeamOverviewPolicy` |
| `workforceFindCover` | Workforce | Read | Policy `TeamOverviewPolicy` |
| `workforceForecastSummary` | Workforce.ContactCenter | Read | Permission `ManageWorkforceForecasts` |
| `workforceMySchedule` | Workforce | Read | Any signed-in user |
| `workforceOutOfAdherence` | Workforce.ContactCenter | Read | Policy `TeamAdherencePolicy` |
| `workforceRequestTimeOff` | Workforce | Write | Permission `RequestTimeOff` |
| `workforceTimeOffBalance` | Workforce | Read | Any signed-in user |
| `workforceWhoIsWorking` | Workforce | Read | Policy `TeamOverviewPolicy` |
| `writeOffInvoice` | Invoicing | Destructive | Permission `VoidInvoices` |
