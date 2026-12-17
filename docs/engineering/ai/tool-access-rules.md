# Who may call each AI tool

`AIToolAccessRuleListTests` writes this list and fails when it differs from the code. See [Who may call a tool](../../../src/CrestApps.Docs/docs/ai/tools.md#who-may-call-a-tool) for what the rules mean. A tool that is "not declared" runs for whoever may use the profile that offers it.

| Tool | Module | Kind | Who may call it |
| --- | --- | --- | --- |
| `addAdherenceException` | Workforce.ContactCenter | - | not declared |
| `addTicketReply` | Tickets | - | not declared |
| `addTimelineNote` | Timeline | - | not declared |
| `addTimesheetLine` | Workforce | Write | not declared |
| `addToAppointmentWaitlist` | Scheduling | - | not declared |
| `addToStoreCart` | AgenticCommerce | Write | Anyone |
| `addTransactionNote` | Transactions | - | not declared |
| `add_pdf_bookmarks` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `add_pdf_content` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `add_pdf_links` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `add_presentation_toc` | CrestApps.Core.AI.Documents | - | Anyone |
| `add_slide` | CrestApps.Core.AI.Documents | - | Anyone |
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
| `adjustCustomerLoyaltyPoints` | Customers | External | not declared |
| `adjustCustomerStoreCredit` | Customers | External | not declared |
| `adjustGiftCardBalance` | Orders | External | not declared |
| `adjustStock` | Inventory | - | not declared |
| `adjustTimeOffBalance` | Workforce | Destructive | not declared |
| `adjustTransaction` | Transactions | External | not declared |
| `analyze_pdf_images` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `analyze_pdf_layout` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `analyze_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `answerWorkOrderChecklist` | WorkOrders | - | not declared |
| `applyContentTypeDefinitionFromRecipe` | AI.Agent | Security | not declared |
| `applySiteSettings` | AI.Agent | Security | not declared |
| `applyTransactionCredit` | Transactions | External | not declared |
| `apply_presentation_branding` | CrestApps.Core.AI.Documents | - | Anyone |
| `apply_presentation_template` | CrestApps.Core.AI.Documents | - | Anyone |
| `apply_slide_layout` | CrestApps.Core.AI.Documents | - | Anyone |
| `arrange_slide_elements` | CrestApps.Core.AI.Documents | - | Anyone |
| `ask` | NLWeb | Read | Permission `QueryNLWeb` |
| `ask_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `assignTimeOffPolicy` | Workforce | - | not declared |
| `bookAppointment` | Scheduling | - | not declared |
| `buyShipmentLabel` | Shipping | External | not declared |
| `callBackSharedVoicemail` | ContactCenter | External | not declared |
| `cancelAIActivity` | Omnichannel.Managements | - | not declared |
| `cancelBooking` | Bookings | Destructive | not declared |
| `cancelCalendarEvent` | Calendars | - | not declared |
| `cancelInstallmentPlan` | Subscriptions | Destructive | not declared |
| `cancelMarketingCampaign` | Marketing | - | not declared |
| `cancelOpenShift` | Workforce | - | not declared |
| `cancelOrder` | Orders | Destructive | not declared |
| `cancelPurchaseOrder` | Inventory | Destructive | not declared |
| `cancelSubscription` | Subscriptions | Destructive | not declared |
| `cancelTransaction` | Transactions | Destructive | not declared |
| `cancelTransactionAutoCharge` | Transactions | Destructive | not declared |
| `cancelWorkflowInstances` | AI.Agent | Destructive | not declared |
| `changeAppointment` | Scheduling | - | not declared |
| `changeChildTenantState` | TenantHierarchy | Security | not declared |
| `changeContentItemOwner` | AI.Agent | Security | not declared |
| `changeParentTenantState` | TenantHierarchy | Security | not declared |
| `changePublishedShift` | Workforce | External | not declared |
| `chargeBookingBalance` | Bookings | External | not declared |
| `chargeInstallmentPayment` | Subscriptions | External | not declared |
| `checkBusinessHours` | ContactCenter | - | not declared |
| `checkContactConsent` | Omnichannel.Managements | - | not declared |
| `check_pdf_accessibility` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `check_pdf_quality` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `check_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `check_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `claimOpenShift` | Workforce | - | not declared |
| `classify_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `clearAIUserMemory` | AI.Agent | Destructive | not declared |
| `clockMyTime` | TimeTracker | - | not declared |
| `cloneContentItem` | AI.Agent | - | not declared |
| `cloneWorkflowType` | AI.Agent | - | not declared |
| `closeIntradayOffer` | Workforce.ContactCenter | - | not declared |
| `closeVisit` | Dispatch | Destructive | not declared |
| `closeWorkOrder` | WorkOrders | Destructive | not declared |
| `collectSecureDigits` | Omnichannel.Voice.Core | - | not declared |
| `compareContentItemVersions` | AI.Agent | - | not declared |
| `compare_pdfs` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `compare_presentations` | CrestApps.Core.AI.Documents | - | Anyone |
| `compare_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `compare_word_documents` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `completeBooking` | Bookings | - | not declared |
| `completeOmnichannelActivity` | Omnichannel.Managements | - | not declared |
| `completeWorkOrder` | WorkOrders | Destructive | not declared |
| `completeWorkflowUserTask` | AI.Agent | Destructive | not declared |
| `configureB2BPunchout` | Accounts.B2B | Security | not declared |
| `configureContentTypeSchemaOrg` | Seo | - | not declared |
| `configureSiteStructuredData` | Seo | - | not declared |
| `convertEstimateToInvoice` | Invoicing | - | not declared |
| `convertLead` | Omnichannel.Managements | - | not declared |
| `convert_from_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `convert_to_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `copy_slide_elements` | CrestApps.Core.AI.Documents | - | Anyone |
| `createAITestCaseFromConversation` | AI.Agent | - | not declared |
| `createCalendarEvent` | Calendars | - | not declared |
| `createInstallmentPlan` | Subscriptions | - | not declared |
| `createOrUpdateContentItem` | AI.Agent | - | not declared |
| `createOrUpdateWorkflow` | AI.Agent | Security | not declared |
| `createShiftSchedule` | Workforce | - | not declared |
| `createShiftTrade` | Workforce | External | not declared |
| `createShipment` | Shipping | - | not declared |
| `createTenant` | AI.Agent | - | not declared |
| `createTicket` | Tickets | - | not declared |
| `createVisits` | Dispatch | - | not declared |
| `createWorkersForAgents` | Workforce.ContactCenter | - | not declared |
| `create_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `create_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `create_survey_draft` | Surveys.AI | - | not declared |
| `create_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `cross_reference_pdfs` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `current_date_time` | CrestApps.Core.AI | - | Anyone |
| `decideApprovalRequest` | Approvals | Destructive | not declared |
| `decideAttendanceException` | Workforce | - | not declared |
| `decideInvoiceApproval` | Invoicing | Destructive | not declared |
| `decideOpenShiftClaim` | Workforce | External | not declared |
| `decidePredictabilityPay` | Workforce | External | not declared |
| `decidePunchCorrection` | Workforce | Write | not declared |
| `decideShiftTrade` | Workforce | External | not declared |
| `decideTimeOffRequest` | Workforce | External | not declared |
| `decideTimesheet` | Workforce | External | not declared |
| `declareShiftTips` | PointOfSale | External | not declared |
| `deleteA2AConnection` | AI.Agent | Destructive | not declared |
| `deleteAIApiKey` | AI.Agent | Security | not declared |
| `deleteAIConversation` | AI.Agent | Destructive | not declared |
| `deleteAIDataSource` | AI.Agent | Destructive | not declared |
| `deleteAIDeployment` | AI.Agent | Destructive | not declared |
| `deleteAIFileSource` | AI.FileSources | Destructive | Permission `ManageFileSources` |
| `deleteAIPersona` | AI.Agent | Destructive | not declared |
| `deleteAIProfile` | AI.Agent | Destructive | not declared |
| `deleteAIProfileTemplate` | AI.Agent | Destructive | not declared |
| `deleteAIToolInstance` | AI.Agent | Destructive | not declared |
| `deleteAIVoice` | AI.Agent | Destructive | not declared |
| `deleteAIWebCrawler` | AI.WebCrawlers | Destructive | Permission `ManageWebCrawlers` |
| `deleteAccountLocation` | Accounts | Destructive | not declared |
| `deleteActivityBatch` | Omnichannel.Managements | Destructive | not declared |
| `deleteAdherenceException` | Workforce.ContactCenter | - | not declared |
| `deleteAppointmentType` | Scheduling | Destructive | not declared |
| `deleteCalendar` | Calendars | Destructive | not declared |
| `deleteCalendarCategory` | Calendars | Destructive | not declared |
| `deleteCalendarEvent` | Calendars | Destructive | not declared |
| `deleteCertificate` | Skills | Destructive | not declared |
| `deleteCertificationType` | Skills | Destructive | not declared |
| `deleteConnectedDataSet` | DataConnectors | Destructive | not declared |
| `deleteContactCenterRecord` | ContactCenter | Destructive | not declared |
| `deleteContentItem` | AI.Agent | Destructive | not declared |
| `deleteContentTransferEntry` | ContentTransfer | Destructive | not declared |
| `deleteCoupon` | Checkout | Destructive | not declared |
| `deleteCustomerAddress` | Customers | Destructive | not declared |
| `deleteDataConnection` | DataConnectors | Destructive | not declared |
| `deleteDeploymentPlan` | AI.Agent | Destructive | not declared |
| `deleteDraftShift` | Workforce | - | not declared |
| `deleteIndexProfile` | AI.Agent | Destructive | not declared |
| `deleteLocalDncList` | DncRegistry | Destructive | not declared |
| `deleteMcpConnection` | AI.Agent | Destructive | not declared |
| `deleteMcpPrompt` | AI.Agent | Destructive | not declared |
| `deleteMcpResource` | AI.Agent | Destructive | not declared |
| `deleteMedia` | AI.Agent | Destructive | not declared |
| `deleteMenuItem` | AI.Agent | Destructive | not declared |
| `deleteOmnichannelRecord` | Omnichannel.Managements | Destructive | not declared |
| `deletePriceList` | Accounts.B2B | Destructive | not declared |
| `deleteProductReview` | Reviews | Destructive | not declared |
| `deletePurchaseOrder` | Inventory | Destructive | not declared |
| `deleteRecord` | AI.Agent | Destructive | not declared |
| `deleteReportDesign` | Reports | Destructive | not declared |
| `deleteReportGroup` | Reports | Destructive | not declared |
| `deleteReportSubscription` | Reports | Destructive | not declared |
| `deleteReportView` | Reports | Destructive | not declared |
| `deleteRole` | AI.Agent | Security | not declared |
| `deleteServiceAgreement` | WorkOrders | Destructive | not declared |
| `deleteServiceTerritory` | Geo | Destructive | not declared |
| `deleteSharedLink` | AI.Agent | Security | not declared |
| `deleteSharedVoicemail` | ContactCenter | Destructive | not declared |
| `deleteShiftSchedule` | Workforce | Destructive | not declared |
| `deleteShipment` | Shipping | Destructive | not declared |
| `deleteSitemap` | AI.Agent | Destructive | not declared |
| `deleteSkill` | Skills | Destructive | not declared |
| `deleteStaffCapability` | Staff | Destructive | not declared |
| `deleteStaffMember` | Staff | Destructive | not declared |
| `deleteStockLocation` | Inventory | Destructive | not declared |
| `deleteTaxonomyTerm` | AI.Agent | Destructive | not declared |
| `deleteTimeEntry` | TimeTracker | Destructive | not declared |
| `deleteUrlRewriteRule` | AI.Agent | Destructive | not declared |
| `deleteUser` | AI.Agent | Destructive | not declared |
| `deleteWebhook` | Webhooks | Destructive | not declared |
| `deleteWorkOrderSetting` | WorkOrders | Destructive | not declared |
| `deleteWorkflowInstances` | AI.Agent | Destructive | not declared |
| `deleteWorkflowType` | AI.Agent | Destructive | not declared |
| `delete_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `delete_slide_element` | CrestApps.Core.AI.Documents | - | Anyone |
| `detachChildTenant` | TenantHierarchy | Security | not declared |
| `detect_pdf_language` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `diagnoseAIProfile` | AI.Agent | - | not declared |
| `diagnoseOrder` | Orders | - | not declared |
| `dialFromSoftPhone` | Telephony | External | not declared |
| `disableSiteFeature` | AI.Agent | Security | not declared |
| `disableTenant` | AI.Agent | Security | not declared |
| `discardChildTenant` | TenantHierarchy | Destructive | not declared |
| `discardContentItemDraft` | AI.Agent | Destructive | not declared |
| `disconnectStripe` | Stripe | Security | not declared |
| `dispatchFindTechnician` | Dispatch | - | not declared |
| `dispatchOptimizeAndExplain` | Dispatch | - | not declared |
| `dispatchRescheduleVisit` | Dispatch | - | not declared |
| `dispatchWhereIsMyTechnician` | Dispatch | - | not declared |
| `draftEstimate` | Invoicing | - | not declared |
| `draftInvoice` | Invoicing | - | not declared |
| `duplicate_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `editWorkflowDraft` | AI.Agent | - | not declared |
| `edit_pdf_content` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `edit_pdf_form` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `edit_pdf_metadata` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `edit_pdf_pages` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `emailGiftCard` | Orders | External | not declared |
| `enableSiteFeature` | AI.Agent | - | not declared |
| `enableTenant` | AI.Agent | - | not declared |
| `endCall` | Omnichannel.Voice.Core | - | not declared |
| `endMembership` | Memberships | Destructive | not declared |
| `eraseCallRecording` | ContactCenter | Destructive | not declared |
| `eraseCustomerData` | Customers | Destructive | not declared |
| `executeNonStartupRecipe` | AI.Agent | Security | not declared |
| `execute_tabular_command` | CrestApps.Core.AI.Documents | - | Anyone |
| `explainMyQuizResult` | Learning.AI | - | not declared |
| `explainUserAccess` | AI.Agent | - | not declared |
| `exportCustomerData` | Customers | Security | not declared |
| `exportReport` | Reports | - | not declared |
| `export_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `export_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `export_presentation_content` | CrestApps.Core.AI.Documents | - | Anyone |
| `export_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `export_word` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `extract_pdf_data` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_entities` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_images` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_links` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_structure` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_tables` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_pdf_text` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `extract_presentation_content` | CrestApps.Core.AI.Documents | - | Anyone |
| `extract_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `fillShiftSchedule` | Workforce | - | not declared |
| `fill_empty_tabular_cells` | CrestApps.Core.AI.Documents | - | Anyone |
| `fill_pdf_form` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `findAdminPage` | AI.Agent | - | not declared |
| `findAgentForTask` | CrestApps.Core.AI.A2A | - | Anyone |
| `findAppointmentSlots` | Scheduling | - | not declared |
| `findCalendarEvents` | Calendars | - | not declared |
| `findFreeTime` | Calendars | - | not declared |
| `findInvoices` | Invoicing | - | not declared |
| `findParty` | Users | - | not declared |
| `findServiceTerritory` | Geo | External | not declared |
| `findSkillHolders` | Skills | - | not declared |
| `findToolsForTask` | CrestApps.Core.AI.A2A | - | Anyone |
| `find_pdf_sensitive_data` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `flatten_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `format_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `format_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `format_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `format_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `format_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `freeContactCenterAgent` | ContactCenter | Destructive | not declared |
| `generateCouponCodes` | Checkout | Write | not declared |
| `generate_chart` | CrestApps.Core.AI | - | Anyone |
| `generate_file` | CrestApps.Core.AI.Documents | - | Anyone |
| `generate_image` | CrestApps.Core.AI | - | Anyone |
| `generate_pdf_outline` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `generate_slide_diagram` | CrestApps.Core.AI.Documents | - | Anyone |
| `generate_slide_image` | CrestApps.Core.AI.Documents | - | Anyone |
| `getAIContactMemory` | AI.Agent | - | not declared |
| `getAccount` | Accounts | - | not declared |
| `getAdherenceDay` | Workforce.ContactCenter | - | not declared |
| `getAgentFeedStatus` | AgenticCommerce | - | not declared |
| `getAgreementBalance` | Agreements | - | not declared |
| `getAppointment` | Scheduling | - | not declared |
| `getAppointmentType` | Scheduling | - | not declared |
| `getApprovalRequest` | Approvals | - | not declared |
| `getAsset` | Assets | - | not declared |
| `getAuditTrailEvent` | AI.Agent | - | not declared |
| `getB2BAccountSummary` | Accounts.B2B | - | not declared |
| `getBooking` | Bookings | - | not declared |
| `getCalendar` | Calendars | - | not declared |
| `getCalendarEvent` | Calendars | - | not declared |
| `getCallRecording` | ContactCenter | - | not declared |
| `getCapacityPlanProjection` | Workforce.ContactCenter | - | not declared |
| `getConnectedDataSet` | DataConnectors | - | not declared |
| `getContactCenterHealth` | ContactCenter | - | not declared |
| `getContactCenterTimeStages` | Workforce.ContactCenter | - | not declared |
| `getContentItem` | AI.Agent | - | not declared |
| `getContentItemAccessRoles` | ContentAccessControl | - | not declared |
| `getContentItemById` | AI.Agent | - | not declared |
| `getContentItemSchema` | AI.Agent | - | not declared |
| `getContentItemStructuredData` | Seo | - | not declared |
| `getContentPartDefinition` | AI.Agent | - | not declared |
| `getContentTransferEntry` | ContentTransfer | - | not declared |
| `getContentTypeDefinition` | AI.Agent | - | not declared |
| `getCoupon` | Checkout | - | not declared |
| `getCustomer` | Customers | - | not declared |
| `getDispatchBoard` | Dispatch | - | not declared |
| `getFieldServiceKpis` | Dispatch | - | not declared |
| `getForecast` | Workforce.ContactCenter | - | not declared |
| `getFundraisingCampaignProgress` | Fundraising | - | not declared |
| `getGiftCard` | Orders | - | not declared |
| `getIndexProfile` | AI.Agent | - | not declared |
| `getInstallmentPlan` | Subscriptions | - | not declared |
| `getIntervalStatisticsStatus` | ContactCenter | - | not declared |
| `getIntradayStatus` | Workforce.ContactCenter | - | not declared |
| `getInvoice` | Invoicing | - | not declared |
| `getKnowledgeArticle` | KnowledgeBase | - | not declared |
| `getLinkForContentItem` | AI.Agent | - | not declared |
| `getLiveAIVoiceCallTranscript` | ContactCenter | - | not declared |
| `getMarketingSegment` | Marketing | - | not declared |
| `getMediaFile` | AI.Agent | - | not declared |
| `getMenuTree` | AI.Agent | - | not declared |
| `getMessagingConversation` | Omnichannel.Messaging | - | not declared |
| `getMyAgentWorkState` | ContactCenter | - | not declared |
| `getMyLearningProgress` | Learning.AI | - | not declared |
| `getMyNextLesson` | Learning.AI | - | not declared |
| `getMyTimeStatus` | TimeTracker | - | not declared |
| `getOmnichannelActivity` | Omnichannel.Managements | - | not declared |
| `getOpenIdApplication` | AI.Agent | - | not declared |
| `getOrchardCoreRecipeJsonSchema` | AI.Agent | - | not declared |
| `getOrder` | Orders | - | not declared |
| `getOrderFulfillment` | Shipping | - | not declared |
| `getOrderReturn` | Orders | - | not declared |
| `getProductFeedStatus` | Products | - | not declared |
| `getPurchaseOrder` | Inventory | - | not declared |
| `getRecord` | AI.Agent | - | not declared |
| `getReport` | Reports | - | not declared |
| `getReportDataSetSchema` | Reports | - | not declared |
| `getRobotsTxt` | AI.Agent | - | not declared |
| `getRole` | AI.Agent | - | not declared |
| `getRoleInfo` | AI.Agent | - | not declared |
| `getSampleContentItemForContentType` | AI.Agent | - | not declared |
| `getSchemaOrgOptions` | Seo | - | not declared |
| `getServiceAgreement` | WorkOrders | - | not declared |
| `getServiceLevelTimers` | ServiceLevels | - | not declared |
| `getShiftSchedule` | Workforce | - | not declared |
| `getShipmentLabelRates` | Shipping | - | not declared |
| `getSiteFeature` | AI.Agent | - | not declared |
| `getSiteSettings` | AI.Agent | - | not declared |
| `getStaffMember` | Staff | - | not declared |
| `getStockItem` | Inventory | - | not declared |
| `getStoreCart` | AgenticCommerce | Read | Anyone |
| `getStoreProduct` | AgenticCommerce | Read | Anyone |
| `getStoreSetupGuide` | Commerce | - | not declared |
| `getStripeConnectionStatus` | Stripe | - | not declared |
| `getSubjectSkills` | Skills | - | not declared |
| `getSubscription` | Subscriptions | - | not declared |
| `getTaxonomyTerms` | AI.Agent | - | not declared |
| `getTeamAvailability` | Calendars | - | not declared |
| `getTelnyxConnectionStatus` | Telnyx | - | not declared |
| `getTenant` | AI.Agent | - | not declared |
| `getTenantHierarchyOverview` | TenantHierarchy | - | not declared |
| `getTicket` | Tickets | - | not declared |
| `getTimeTotals` | TimeTracker | - | not declared |
| `getTimeline` | Timeline | - | not declared |
| `getTimesheet` | Workforce | - | not declared |
| `getTransaction` | Transactions | - | not declared |
| `getUser` | AI.Agent | - | not declared |
| `getUserInfo` | AI.Agent | - | not declared |
| `getVendor` | Marketplace | - | not declared |
| `getVisit` | Dispatch | - | not declared |
| `getWorkOrderSetting` | WorkOrders | - | not declared |
| `getWorkerTimeClock` | Workforce | - | not declared |
| `getWorkerTimeOff` | Workforce | - | not declared |
| `getWorkflowActivity` | AI.Agent | - | not declared |
| `getWorkflowInstance` | AI.Agent | - | not declared |
| `getWorkflowType` | AI.Agent | - | not declared |
| `get_document_metadata` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_pdf_form_fields` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `get_pdf_info` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `get_pdf_page_content` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `get_presentation_outline` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_presentation_theme` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_slide_content` | CrestApps.Core.AI.Documents | - | Anyone |
| `get_survey_results` | Surveys.AI | - | not declared |
| `get_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `get_word_document_outline` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `grantChildTenantAccess` | TenantHierarchy | Security | not declared |
| `group_slide_elements` | CrestApps.Core.AI.Documents | - | Anyone |
| `importLocalDncList` | DncRegistry | Write | not declared |
| `importMediaFromUrl` | AI.Agent | External | not declared |
| `importOrchardCoreRecipe` | AI.Agent | Security | not declared |
| `importStockCounts` | Inventory | - | not declared |
| `import_word` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `insert_slide_element` | CrestApps.Core.AI.Documents | - | Anyone |
| `inspect_image` | CrestApps.Core.AI.Documents | - | Anyone |
| `issueCreditNote` | Invoicing | External | not declared |
| `issueGiftCard` | Orders | External | not declared |
| `issueInvoice` | Invoicing | Destructive | not declared |
| `link_slide_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `listA2AConnections` | AI.Agent | - | not declared |
| `listAIAlerts` | AI.Agent | - | not declared |
| `listAIApiKeys` | AI.Agent | - | not declared |
| `listAIConversations` | AI.Agent | - | not declared |
| `listAIDataSources` | AI.DataSources | Read | Permission `ManageAIDataSources` |
| `listAIDeployments` | AI.Agent | - | not declared |
| `listAIFileSources` | AI.FileSources | Read | Permission `ManageFileSources` |
| `listAIPersonas` | AI.Agent | - | not declared |
| `listAIProfileDocuments` | AI.Documents | Read | Permission `ManageAIProfiles` |
| `listAIProfileTemplates` | AI.Agent | - | not declared |
| `listAIProfileVersions` | AI.Agent | - | not declared |
| `listAIProfiles` | AI.Agent | - | not declared |
| `listAIProviderConnections` | AI.Agent | - | not declared |
| `listAITestCases` | AI.Agent | - | not declared |
| `listAITestRuns` | AI.Agent | - | not declared |
| `listAIToolInstances` | AI.Agent | - | not declared |
| `listAITools` | AI.Agent | - | not declared |
| `listAIVoices` | AI.Agent | - | not declared |
| `listAIWebCrawlers` | AI.WebCrawlers | Read | Permission `ManageWebCrawlers` |
| `listAccounts` | Accounts | - | not declared |
| `listActivityBatches` | Omnichannel.Managements | - | not declared |
| `listAdherenceExceptions` | Workforce.ContactCenter | - | not declared |
| `listAdminMenus` | AI.Agent | - | not declared |
| `listAdminSchemes` | AI.Agent | - | not declared |
| `listAgentCheckouts` | AgenticCommerce | - | not declared |
| `listAppointmentTypes` | Scheduling | - | not declared |
| `listAppointmentWaitlist` | Scheduling | - | not declared |
| `listAppointments` | Scheduling | - | not declared |
| `listApprovalRequests` | Approvals | - | not declared |
| `listAssets` | Assets | - | not declared |
| `listAttendanceExceptions` | Workforce | - | not declared |
| `listAuditTrailEvents` | AI.Agent | - | not declared |
| `listAvailableAgents` | CrestApps.Core.AI.A2A | - | Anyone |
| `listBackgroundTasks` | AI.Agent | - | not declared |
| `listBookingDates` | Bookings | - | not declared |
| `listBookings` | Bookings | - | not declared |
| `listCalendarCategories` | Calendars | - | not declared |
| `listCalendars` | Calendars | - | not declared |
| `listCallRecordings` | ContactCenter | - | not declared |
| `listCallbackRequests` | ContactCenter | - | not declared |
| `listCertificates` | Skills | - | not declared |
| `listChildTenantAccessGrants` | TenantHierarchy | - | not declared |
| `listChildTenantFeatures` | TenantHierarchy | - | not declared |
| `listChildTenants` | TenantHierarchy | - | not declared |
| `listClassifieds` | Classifieds | - | not declared |
| `listConnectedDataSets` | DataConnectors | - | not declared |
| `listContactCenterAgents` | ContactCenter | - | not declared |
| `listContentFieldDefinitions` | AI.Agent | - | not declared |
| `listContentItemVersions` | AI.Agent | - | not declared |
| `listContentItems` | AI.Agent | - | not declared |
| `listContentPartsDefinitions` | AI.Agent | - | not declared |
| `listContentTransferEntries` | ContentTransfer | - | not declared |
| `listContentTransferTypes` | ContentTransfer | - | not declared |
| `listContentTypesDefinitions` | AI.Agent | - | not declared |
| `listCoupons` | Checkout | - | not declared |
| `listCustomers` | Customers | - | not declared |
| `listDataConnectionResources` | DataConnectors | - | not declared |
| `listDataConnections` | DataConnectors | - | not declared |
| `listDataPipelineStepTypes` | AI.Agent | - | not declared |
| `listDeploymentPlans` | AI.Agent | - | not declared |
| `listDynamicTranslations` | AI.Agent | - | not declared |
| `listForecasts` | Workforce.ContactCenter | - | not declared |
| `listFulfillmentRequests` | Fulfillment | - | not declared |
| `listGiftCards` | Orders | - | not declared |
| `listIndexProfiles` | AI.Agent | - | not declared |
| `listInstallmentPlans` | Subscriptions | - | not declared |
| `listLaborRuleOverrides` | Workforce | - | not declared |
| `listLearnersExpiringSoon` | Learning.AI | - | not declared |
| `listLiveAIVoiceCalls` | ContactCenter | - | not declared |
| `listLocalDncLists` | DncRegistry | - | not declared |
| `listMcpConnections` | AI.Agent | - | not declared |
| `listMcpPrompts` | AI.Agent | - | not declared |
| `listMcpResources` | AI.Agent | - | not declared |
| `listMediaFiles` | AI.Agent | - | not declared |
| `listMemberships` | Memberships | - | not declared |
| `listMessagingBroadcasts` | Omnichannel.Messaging | - | not declared |
| `listMessagingConversations` | Omnichannel.Messaging | - | not declared |
| `listMyOpenShifts` | Workforce | - | not declared |
| `listNonStartupRecipes` | AI.Agent | - | not declared |
| `listNotInServiceNumbers` | Omnichannel.Managements | - | not declared |
| `listNotifications` | AI.Agent | - | not declared |
| `listOmnichannelActivities` | Omnichannel.Managements | - | not declared |
| `listOpenIdApplications` | AI.Agent | - | not declared |
| `listOpenIdScopes` | AI.Agent | - | not declared |
| `listOpenShifts` | Workforce | - | not declared |
| `listOrchardCoreRecipeStepsAndSchemas` | AI.Agent | - | not declared |
| `listOrderDownloads` | Downloads | - | not declared |
| `listOrderReturns` | Orders | - | not declared |
| `listOrders` | Orders | - | not declared |
| `listOverdueLearners` | Learning.AI | - | not declared |
| `listPaymentIssues` | Transactions | - | not declared |
| `listPayments` | Transactions | - | not declared |
| `listPermissions` | AI.Agent | - | not declared |
| `listPhoneNumberVerifications` | PhoneNumbers.Verifications | - | not declared |
| `listPredictabilityPay` | Workforce | - | not declared |
| `listPriceLists` | Accounts.B2B | - | not declared |
| `listProductReviews` | Reviews | - | not declared |
| `listProducts` | Products | - | not declared |
| `listPurchaseOrders` | Inventory | - | not declared |
| `listQueries` | AI.Agent | - | not declared |
| `listRateLimitPolicies` | AI.Agent | - | not declared |
| `listRecords` | AI.Agent | - | not declared |
| `listRefunds` | Transactions | - | not declared |
| `listRegisterShifts` | PointOfSale | - | not declared |
| `listReportDataSets` | Reports | - | not declared |
| `listReportGroups` | Reports | - | not declared |
| `listReportSubscriptions` | Reports | - | not declared |
| `listReportViews` | Reports | - | not declared |
| `listReports` | Reports | - | not declared |
| `listRoles` | AI.Agent | - | not declared |
| `listSecrets` | AI.Agent | - | not declared |
| `listServiceLevelRisks` | ServiceLevels | - | not declared |
| `listServiceTerritories` | Geo | - | not declared |
| `listShapeAlternates` | AI.Agent | - | not declared |
| `listSharedLinks` | AI.Agent | - | not declared |
| `listSharedVoicemails` | ContactCenter | - | not declared |
| `listShiftSchedules` | Workforce | - | not declared |
| `listShiftTrades` | Workforce | - | not declared |
| `listShortcodes` | AI.Agent | - | not declared |
| `listSiteFeature` | AI.Agent | - | not declared |
| `listSiteProvisioningJobs` | Subscriptions | - | not declared |
| `listSiteSettingsGroups` | AI.Agent | - | not declared |
| `listSitemaps` | AI.Agent | - | not declared |
| `listSkills` | Skills | - | not declared |
| `listStaffCapabilities` | Staff | - | not declared |
| `listStartupRecipes` | AI.Agent | - | not declared |
| `listStockItems` | Inventory | - | not declared |
| `listStockLocations` | Inventory | - | not declared |
| `listSubjectFlows` | Omnichannel.Managements | - | not declared |
| `listSubscriptions` | Subscriptions | - | not declared |
| `listTeamMembers` | Teams | - | not declared |
| `listTelnyxNumbers` | Telnyx | - | not declared |
| `listTenant` | AI.Agent | - | not declared |
| `listTenantFeatureProfiles` | AI.Agent | - | not declared |
| `listTicketOptions` | Tickets | - | not declared |
| `listTimeEntries` | TimeTracker | - | not declared |
| `listTimeOffRequests` | Workforce | - | not declared |
| `listTimeZoneMaps` | TimeZones | - | not declared |
| `listTimeZones` | AI.Agent | - | not declared |
| `listTimesheets` | Workforce | - | not declared |
| `listTransactions` | Transactions | - | not declared |
| `listUrlRewriteRules` | AI.Agent | - | not declared |
| `listUsers` | AI.Agent | - | not declared |
| `listVisits` | Dispatch | - | not declared |
| `listVoiceMedia` | ContactCenter | - | not declared |
| `listWebhookDeliveries` | Webhooks | - | not declared |
| `listWebhookEvents` | Webhooks | - | not declared |
| `listWebhooks` | Webhooks | - | not declared |
| `listWorkOrderSettings` | WorkOrders | - | not declared |
| `listWorkOrders` | WorkOrders | - | not declared |
| `listWorkflowActivities` | AI.Agent | - | not declared |
| `listWorkflowInstances` | AI.Agent | - | not declared |
| `listWorkflowTypeVersions` | AI.Agent | - | not declared |
| `listWorkflowTypes` | AI.Agent | - | not declared |
| `list_recent_conversations` | CrestApps.Core.AI | - | Anyone |
| `list_surveys` | Surveys.AI | - | not declared |
| `list_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `list_user_memories` | CrestApps.Core.AI | - | Anyone |
| `loadActivityBatch` | Omnichannel.Managements | External | not declared |
| `localizeContentItem` | AI.Agent | - | not declared |
| `manage_pdf_annotations` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `manage_pdf_attachments` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `manage_pdf_layers` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `manage_word_comments` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `manage_word_protection` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `manage_word_revisions` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `manage_word_styles` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `markNotifications` | AI.Agent | - | not declared |
| `markPurchaseOrderOrdered` | Inventory | - | not declared |
| `mcp_invoke` | CrestApps.Core.AI.Mcp | - | Anyone |
| `moderateClassified` | Classifieds | External | not declared |
| `moderateProductReview` | Reviews | - | not declared |
| `moveCalendarEvent` | Calendars | - | not declared |
| `moveChildTenant` | TenantHierarchy | Security | not declared |
| `moveMediaFiles` | AI.Agent | - | not declared |
| `move_slide` | CrestApps.Core.AI.Documents | - | Anyone |
| `move_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `ocr_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `optimize_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `pauseOrResumeRecurringPlan` | Invoicing | Write | not declared |
| `payrollMyPayStatement` | Payroll | - | not declared |
| `payrollPayRunChanges` | Payroll | - | not declared |
| `postIntradayOffer` | Workforce.ContactCenter | Write | not declared |
| `postOpenShift` | Workforce | Write | not declared |
| `prepareTimesheets` | Workforce | - | not declared |
| `pressKeys` | Omnichannel.Voice.Core | - | not declared |
| `previewActivityBatch` | Omnichannel.Managements | - | not declared |
| `previewConnectedDataSet` | DataConnectors | - | not declared |
| `previewCreditNote` | Invoicing | - | not declared |
| `previewInvoiceAction` | Invoicing | - | not declared |
| `previewRefund` | Orders | - | not declared |
| `previewTransactionAction` | Transactions | - | not declared |
| `preview_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `preview_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `preview_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `preview_word` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `protect_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `publishContentItem` | AI.Agent | - | not declared |
| `publishShiftSchedule` | Workforce | External | not declared |
| `purgeOmnichannelActivities` | Omnichannel.Managements | Destructive | not declared |
| `pushAgentFeeds` | AgenticCommerce | External | not declared |
| `queryChatSessionMetrics` | AI.Agent | - | not declared |
| `queryReportData` | Reports | - | not declared |
| `query_tabular_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `read_document` | CrestApps.Core.AI.Documents | - | Anyone |
| `rebuildIndexProfile` | AI.Agent | Destructive | not declared |
| `rebuildIntervalStatistics` | ContactCenter | - | not declared |
| `receiveOrderReturn` | Orders | - | not declared |
| `receivePurchaseOrder` | Inventory | - | not declared |
| `recordAssetMeterReading` | Assets | - | not declared |
| `recordContactOptOut` | Omnichannel.Managements | - | not declared |
| `recordInvoicePayment` | Invoicing | External | not declared |
| `recordTransactionPayment` | Transactions | External | not declared |
| `recordWorkOrderPartUsed` | WorkOrders | - | not declared |
| `redact_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `reforecastIntraday` | Workforce.ContactCenter | - | not declared |
| `refreshConnectedDataSet` | DataConnectors | - | not declared |
| `refresh_slide_data` | CrestApps.Core.AI.Documents | - | Anyone |
| `refundOrder` | Orders | External | not declared |
| `refundPayment` | Transactions | External | not declared |
| `regenerateProductFeedKey` | Products | Security | not declared |
| `reloadTenant` | AI.Agent | - | not declared |
| `removeChildTenant` | TenantHierarchy | Destructive | not declared |
| `removeContentPartDefinition` | AI.Agent | Destructive | not declared |
| `removeContentPartField` | AI.Agent | Destructive | not declared |
| `removeContentTypeDefinition` | AI.Agent | Destructive | not declared |
| `removeContentTypePart` | AI.Agent | Destructive | not declared |
| `removeFromAppointmentWaitlist` | Scheduling | - | not declared |
| `removeNestedContentItem` | AI.Agent | Destructive | not declared |
| `removeParentTenant` | TenantHierarchy | Destructive | not declared |
| `removeTenant` | AI.Agent | Destructive | not declared |
| `removeTimesheetLine` | Workforce | Destructive | not declared |
| `removeTimesheetPunch` | Workforce | Destructive | not declared |
| `remove_pdf_security` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `remove_user_memory` | CrestApps.Core.AI | - | Anyone |
| `remove_word_content` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `rerunWorkflowInstances` | AI.Agent | Destructive | not declared |
| `resendOrderConfirmation` | Orders | External | not declared |
| `resetCalendarFeedAddress` | Calendars | Security | not declared |
| `resetUserSignInFactors` | AI.Agent | Security | not declared |
| `resolvePaymentIssue` | Transactions | - | not declared |
| `resolveRefund` | Transactions | External | not declared |
| `resolveSiteProvisioningJob` | Subscriptions | - | not declared |
| `respondToCalendarEvent` | Calendars | Write | not declared |
| `restoreAIProfileVersion` | AI.Agent | Security | not declared |
| `restoreChildTenant` | TenantHierarchy | Security | not declared |
| `restoreContentItemVersion` | AI.Agent | - | not declared |
| `restoreReportDesignVersion` | Reports | - | not declared |
| `resyncVoiceMedia` | ContactCenter | External | not declared |
| `retryChildTenantSetup` | TenantHierarchy | Security | not declared |
| `retryPhoneNumberVerifications` | PhoneNumbers.Verifications | External | not declared |
| `reverseTransactionEntry` | Transactions | External | not declared |
| `revokeChildTenantAccess` | TenantHierarchy | Security | not declared |
| `revokeSharedLink` | AI.Agent | Security | not declared |
| `rotateWebhookSecret` | Webhooks | Security | not declared |
| `runAIFileSource` | AI.FileSources | External | Permission `ManageFileSources` |
| `runAITests` | AI.Agent | - | not declared |
| `runAIWebCrawler` | AI.WebCrawlers | External | Permission `ManageWebCrawlers` |
| `runBackgroundTask` | AI.Agent | Destructive | not declared |
| `runQuery` | AI.Agent | - | not declared |
| `runReport` | Reports | - | not declared |
| `runServiceAgreement` | WorkOrders | Write | not declared |
| `runStoreSetupStep` | Commerce | Security | not declared |
| `runWorkflowType` | AI.Agent | Destructive | not declared |
| `sanitize_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `saveA2AConnection` | AI.Agent | External | not declared |
| `saveAIApiKey` | AI.Agent | Security | not declared |
| `saveAIDataSource` | AI.Agent | Write | not declared |
| `saveAIDeployment` | AI.Agent | External | not declared |
| `saveAIFileSource` | AI.FileSources | Write | Permission `ManageFileSources` |
| `saveAIPersona` | AI.Agent | - | not declared |
| `saveAIProfile` | AI.Agent | - | not declared |
| `saveAIProfileTemplate` | AI.Agent | - | not declared |
| `saveAIToolInstance` | AI.Agent | External | not declared |
| `saveAIWebCrawler` | AI.WebCrawlers | External | Permission `ManageWebCrawlers` |
| `saveAccountLocation` | Accounts | - | not declared |
| `saveActivityBatch` | Omnichannel.Managements | - | not declared |
| `saveAdminMenu` | AI.Agent | Write | not declared |
| `saveAdminScheme` | AI.Agent | Write | not declared |
| `saveAppointmentType` | Scheduling | - | not declared |
| `saveB2BAccountSettings` | Accounts.B2B | Write | not declared |
| `saveBookingDate` | Bookings | - | not declared |
| `saveBusinessHoursCalendar` | ContactCenter | Write | not declared |
| `saveCalendar` | Calendars | Security | not declared |
| `saveCalendarCategory` | Calendars | - | not declared |
| `saveCertificate` | Skills | - | not declared |
| `saveCertificationType` | Skills | - | not declared |
| `saveChildTenant` | TenantHierarchy | Security | not declared |
| `saveConnectedDataSet` | DataConnectors | - | not declared |
| `saveContactCenterAgent` | ContactCenter | Security | not declared |
| `saveContactCenterEntryPoint` | ContactCenter | - | not declared |
| `saveContactCenterQueue` | ContactCenter | - | not declared |
| `saveContactCenterTimeStages` | Workforce.ContactCenter | - | not declared |
| `saveContentPartField` | AI.Agent | - | not declared |
| `saveContentTypePart` | AI.Agent | - | not declared |
| `saveCoupon` | Checkout | Write | not declared |
| `saveCustomer` | Customers | - | not declared |
| `saveCustomerAddress` | Customers | - | not declared |
| `saveDataConnection` | DataConnectors | External | not declared |
| `saveDeploymentPlan` | AI.Agent | Write | not declared |
| `saveDraftOrder` | Orders | - | not declared |
| `saveDraftShift` | Workforce | - | not declared |
| `saveDynamicTranslations` | AI.Agent | - | not declared |
| `saveIndexProfile` | AI.Agent | - | not declared |
| `saveMcpConnection` | AI.Agent | External | not declared |
| `saveMcpPrompt` | AI.Agent | - | not declared |
| `saveMcpResource` | AI.Agent | Security | not declared |
| `saveMenuItem` | AI.Agent | - | not declared |
| `saveNestedContentItem` | AI.Agent | - | not declared |
| `saveOmnichannelAddress` | Omnichannel.Managements | Write | not declared |
| `saveOmnichannelCadence` | Omnichannel.Managements | - | not declared |
| `saveParentTenant` | TenantHierarchy | Security | not declared |
| `savePriceList` | Accounts.B2B | - | not declared |
| `saveProductVariants` | Products | - | not declared |
| `savePurchaseOrder` | Inventory | - | not declared |
| `saveRecord` | AI.Agent | - | not declared |
| `saveReportDesign` | Reports | - | not declared |
| `saveReportGroup` | Reports | - | not declared |
| `saveReportSubscription` | Reports | External | not declared |
| `saveReportView` | Reports | - | not declared |
| `saveRole` | AI.Agent | Security | not declared |
| `saveServiceAgreement` | WorkOrders | Write | not declared |
| `saveServiceTerritory` | Geo | - | not declared |
| `saveSitemap` | AI.Agent | - | not declared |
| `saveSkill` | Skills | - | not declared |
| `saveSkillAssignment` | Skills | - | not declared |
| `saveStaffCapability` | Staff | - | not declared |
| `saveStaffMember` | Staff | - | not declared |
| `saveStockLocation` | Inventory | - | not declared |
| `saveSubjectAction` | Omnichannel.Managements | - | not declared |
| `saveTaxonomyTerm` | AI.Agent | - | not declared |
| `saveTenantFeatureProfile` | AI.Agent | Security | not declared |
| `saveTimeEntry` | TimeTracker | - | not declared |
| `saveTimesheetPunch` | Workforce | Write | not declared |
| `saveUrlRewriteRule` | AI.Agent | Security | not declared |
| `saveUser` | AI.Agent | Security | not declared |
| `saveVoiceMedia` | ContactCenter | - | not declared |
| `saveWebhook` | Webhooks | External | not declared |
| `saveWorkOrderSetting` | WorkOrders | - | not declared |
| `save_user_memory` | CrestApps.Core.AI | - | Anyone |
| `scheduleContentItem` | AI.Agent | - | not declared |
| `searchAIDataSource` | AI.DataSources | Read | Permission `ManageAIDataSources` |
| `searchForContentItems` | AI.Agent | - | not declared |
| `searchForUsers` | AI.Agent | - | not declared |
| `searchIndex` | AI.Agent | - | not declared |
| `searchKnowledgeBase` | KnowledgeBase | - | not declared |
| `searchSiteFeature` | AI.Agent | - | not declared |
| `searchStoreProducts` | AgenticCommerce | Read | Anyone |
| `searchTelnyxAvailableNumbers` | Telnyx | - | not declared |
| `searchTickets` | Tickets | - | not declared |
| `search_conversation` | CrestApps.Core.AI | - | Anyone |
| `search_data_sources` | CrestApps.Core.AI | - | Anyone |
| `search_documents` | CrestApps.Core.AI.Documents | - | Anyone |
| `search_past_conversations` | CrestApps.Core.AI | - | Anyone |
| `search_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `search_presentation` | CrestApps.Core.AI.Documents | - | Anyone |
| `search_user_memories` | CrestApps.Core.AI | - | Anyone |
| `search_word_document` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `sendEmail` | AI.Agent | External | not declared |
| `sendEstimate` | Invoicing | External | not declared |
| `sendInvoiceReminder` | Invoicing | - | not declared |
| `sendInvoiceStatement` | Invoicing | External | not declared |
| `sendMarketingCampaign` | Marketing | External | not declared |
| `sendMarketingCampaignTest` | Marketing | External | not declared |
| `sendMessageToContactCenterAgent` | ContactCenter | - | not declared |
| `sendMessagingBroadcast` | Omnichannel.Messaging | External | not declared |
| `sendMessagingMessage` | Omnichannel.Messaging | External | not declared |
| `sendNoteToLiveAIVoiceCall` | ContactCenter | External | not declared |
| `sendNotification` | AI.Agent | - | not declared |
| `sendOrderInvoice` | Orders | External | not declared |
| `sendOrderToFulfillmentPartners` | Fulfillment | External | not declared |
| `sendReportSubscription` | Reports | External | not declared |
| `sendSmsMessage` | AI.Agent | External | not declared |
| `sendTestEmail` | AI.Agent | External | not declared |
| `sendTestSms` | AI.Agent | External | not declared |
| `sendTransactionNotice` | Transactions | External | not declared |
| `sendWebhookDelivery` | Webhooks | External | not declared |
| `setAIDeploymentPricing` | AI.Agent | - | not declared |
| `setAIProfileCapabilities` | AI.Agent | Security | not declared |
| `setAccountMembers` | Accounts | Security | not declared |
| `setAccountTeam` | Accounts | - | not declared |
| `setAppointmentStatus` | Scheduling | Write | not declared |
| `setCertificateStatus` | Skills | - | not declared |
| `setChildTenantFeatures` | TenantHierarchy | Security | not declared |
| `setContactCenterAgentState` | ContactCenter | - | not declared |
| `setContentImportState` | ContentTransfer | - | not declared |
| `setContentItemAccessRoles` | ContentAccessControl | Security | not declared |
| `setDefaultAdminScheme` | AI.Agent | Write | not declared |
| `setHomepage` | AI.Agent | Write | not declared |
| `setLocalDncListImportState` | DncRegistry | Write | not declared |
| `setMessagingAvailability` | Omnichannel.Messaging | - | not declared |
| `setNumberNotInService` | Omnichannel.Managements | - | not declared |
| `setOrderDownloadAccess` | Downloads | - | not declared |
| `setPartyCollectionSettings` | Transactions | - | not declared |
| `setRateLimitPolicyEnabled` | AI.Agent | Security | not declared |
| `setReportShareLink` | Reports | Security | not declared |
| `setSubscriptionPaused` | Subscriptions | External | not declared |
| `setTelnyxNumberCallerName` | Telnyx | External | not declared |
| `setUserAccountState` | AI.Agent | Security | not declared |
| `setUserAvatar` | Users | - | not declared |
| `setUserDisplayName` | Users | - | not declared |
| `setUserRoles` | AI.Agent | Security | not declared |
| `setVisitStatus` | Dispatch | External | not declared |
| `setWorkOrderStatus` | WorkOrders | - | not declared |
| `setWorkflowTypeEnabled` | AI.Agent | Security | not declared |
| `set_presentation_footer` | CrestApps.Core.AI.Documents | - | Anyone |
| `set_slide_background` | CrestApps.Core.AI.Documents | - | Anyone |
| `set_word_page_background` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `set_word_page_layout` | CrestApps.Core.AI.Documents.Word | - | Anyone |
| `setupTenant` | AI.Agent | Security | not declared |
| `shareCalendar` | Calendars | Security | not declared |
| `shareCallRecording` | ContactCenter | Security | not declared |
| `shareReportDesign` | Reports | Security | not declared |
| `shipShipment` | Shipping | External | not declared |
| `sign_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `staffFind` | Staff | - | not declared |
| `staffReportingLine` | Staff | - | not declared |
| `startAIActivity` | Omnichannel.Managements | External | not declared |
| `startStoreCheckout` | AgenticCommerce | Write | Anyone |
| `summarizeAIQuality` | AI.Agent | - | not declared |
| `summarizeReceivables` | Invoicing | - | not declared |
| `summarize_pdf` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `syncAIDataSource` | AI.DataSources | External | Permission `ManageAIDataSources` |
| `syncInventory` | Inventory | - | not declared |
| `synchronizeIndexProfile` | AI.Agent | - | not declared |
| `tag_pdf_accessibility` | CrestApps.Core.AI.Documents.Pdf | - | Anyone |
| `terminateStaffMember` | Staff | Destructive | not declared |
| `testAIProfile` | AI.Agent | External | not declared |
| `testDataConnection` | DataConnectors | - | not declared |
| `testShippingRates` | Shipping | - | not declared |
| `transferMessagingConversation` | Omnichannel.Messaging | - | not declared |
| `transferStock` | Inventory | - | not declared |
| `triggerWorkflowSignal` | AI.Agent | Destructive | not declared |
| `undo_presentation_change` | CrestApps.Core.AI.Documents | - | Anyone |
| `unmakeParentTenant` | TenantHierarchy | Security | not declared |
| `unpublishContentItem` | AI.Agent | - | not declared |
| `updateCalendarEvent` | Calendars | Write | not declared |
| `updateGiftCard` | Orders | - | not declared |
| `updateMessagingConversation` | Omnichannel.Messaging | - | not declared |
| `updateOrderReturnStatus` | Orders | External | not declared |
| `updateProductPricing` | Products | - | not declared |
| `updateSharedVoicemail` | ContactCenter | - | not declared |
| `updateShipmentStatus` | Shipping | - | not declared |
| `updateSiteSettings` | AI.Agent | Security | not declared |
| `updateTicket` | Tickets | - | not declared |
| `updateVisit` | Dispatch | - | not declared |
| `updateWorkOrder` | WorkOrders | - | not declared |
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
| `viewAIConversation` | AI.Agent | - | not declared |
| `viewAIProfile` | AI.Agent | - | not declared |
| `view_document_figure` | CrestApps.Core.AI.Documents | - | Anyone |
| `voidInvoice` | Invoicing | Destructive | not declared |
| `workOrderCreate` | Dispatch | - | not declared |
| `workOrderStatus` | Dispatch | - | not declared |
| `workOrderSummarize` | Dispatch | - | not declared |
| `workforceExplainViolations` | Workforce | - | not declared |
| `workforceFindCover` | Workforce | - | not declared |
| `workforceForecastSummary` | Workforce.ContactCenter | - | not declared |
| `workforceMySchedule` | Workforce | - | not declared |
| `workforceOutOfAdherence` | Workforce.ContactCenter | - | not declared |
| `workforceRequestTimeOff` | Workforce | - | not declared |
| `workforceTimeOffBalance` | Workforce | - | not declared |
| `workforceWhoIsWorking` | Workforce | - | not declared |
| `writeOffInvoice` | Invoicing | Destructive | not declared |
