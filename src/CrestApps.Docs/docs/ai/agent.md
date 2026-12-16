---
sidebar_label: AI Agents
sidebar_position: 8
title: AI Agents
description: Orchard Core module guidance for agent profiles and agent-enabled AI experiences.
user_manual:
  - user-manual/ai/tools-and-agents
---

# AI Agents

| | |
| --- | --- |
| **Feature Name** | Orchard Core AI Agent |
| **Feature ID** | `CrestApps.OrchardCore.AI.Agent` |

The Orchard agent module surfaces agent profiles inside Orchard Core so they can participate in module-driven AI experiences such as profile-based chat, A2A hosting, and other Orchard-managed orchestration flows.

This video creates an agent, lets an assistant use it, shows the agents that come with the site and sets who may use them:

<YouTube video="ai-agents" title="Video overview of AI agents" />

Creating agent profiles and giving profiles tools in the admin is described in the User Manual under [Tools and agents](../user-manual/ai/tools-and-agents.md).

## What this module adds in Orchard Core

- Orchard-aware AI tools for system, recipe, tenant, content, role, user, workflow, analytics, and communication scenarios
- agent-related profile editing support through the Orchard AI profile experience
- compatibility with Orchard modules such as A2A host, recipes, tenants, content types, contents, and workflows when those features are enabled

## How to use it in Orchard

Enable **Orchard Core AI Agent** (listed under **Artificial Intelligence** in **Tools** → **Features**) together with the base AI features. Its tools then appear, grouped by category, in the **Tools** section of the **Capabilities** tab of AI profiles, profile templates and chat interactions. The **Agent** profile type itself (with its **Description** and **Availability** fields) comes from the base AI module. Enable the related Orchard features if you want additional tool categories to appear.

The exact tool set available to agents depends on which Orchard modules are enabled. For example, tenant-management tools only light up when Orchard tenants support is enabled, and recipe tools depend on Orchard recipes support.

For the complete Orchard-specific AI function catalog, including the feature that enables each function and its description, see [AI Tools](tools).

## Orchard-specific role of agent profiles

In Orchard Core, agent profiles are useful when you want:

- specialized AI capabilities that can be attached to other AI experiences
- locally hosted agents that can be exposed through [A2A Host](a2a/host)
- Orchard-aware AI automation over content, tenants, recipes, roles, users, and workflows

## Agent tools and permissions

An agent profile runs its own tools, ticked on its **Capabilities** tab, only when **Let this agent use its tools** is on. That box stores `AgentMetadata.AllowToolInvocation`. When it is off, `AgentProxyTool` in CrestApps.Core runs the agent as a single completion with no tools, whatever is ticked. An agent called by another agent never delegates further, so delegation is one level deep.

In a recipe, set it on the profile's `AgentMetadata`:

```json
{
  "name": "AIProfile",
  "Profiles": [
    {
      "Name": "content-agent",
      "Type": "Agent",
      "Properties": {
        "AgentMetadata": {
          "Availability": "OnDemand",
          "AllowToolInvocation": true
        }
      }
    }
  ]
}
```

A profile template sets it with the `AllowToolInvocation` front-matter key, or the box of the same name in the template editor (see [AI Profile Templates](profile-templates.md#agent-starting-points-for-running-the-site)).

The permission to use a tool is checked per user only in chat interactions. An AI profile, and every agent it calls, offers exactly the tools it was configured with, and its conversations may be anonymous. The Orchard tools in this module that change the site then check the signed-in user's own permission, as the matching admin page does, and refuse a caller who is not signed in; [AI Tools](tools.md) says what each one needs. The older lookup tools, such as `getContentItemById` and `searchForContentItems`, and `sendEmail`, `sendSmsMessage` and `sendNotification` do not: anyone who can chat with a profile that has them can use them. An agent adds no access the calling profile could not have had by ticking the same tools, but an **Always available** agent is offered to every profile on the site, including public chat widgets. Keep agents that change the site **On demand**.

## Agents or tools

Splitting tools into agents trades extra model calls for smaller, focused tool sets. Each delegation is at least one more completion, plus the calling model reading the agent's answer, and details can be lost in the hand-off. The default orchestrator already trims a large tool set without agents: above `ScopingThreshold` (30) tools it keeps the ones most relevant to the message, and above `PlanningThreshold` (100) it runs a planning step first. Use an agent when an area needs many tools and its own instructions, such as content; tick tools directly when an assistant needs only a few. Do not give one profile both an agent and that agent's tools.

## Feature composition

The agent module becomes more useful as you add Orchard features:

- **Recipes** adds recipe-related tools
- **Tenants** adds tenant-management tools
- **Contents** and **Content Types** add content-management tools
- **Workflows** adds workflow-related tools


{/* agent-roster */}

## Built-in agent roster

The table lists the tools an agent can request when all contributing features are available. A tenant can have fewer tools. Selecting an agent grants no additional permissions. For individual operations and approval requirements see [AI tools](tools.md).

| Agent | Tools | Functions |
| --- | ---: | --- |
| `account-agent` | 18 | `configureB2BPunchout`, `deleteAccountLocation`, `deletePriceList`, `getAccount`, `getB2BAccountSummary`, `getRecord`, `listAccounts`, `listPriceLists`, `listRecords`, `saveAccount`, `saveAccountLocation`, `saveB2BAccountSettings`, `savePriceList`, `setAccountEmailDomains`, `setAccountMembers`, `setAccountTeam`, `setRecordAccount`, `staffFind` |
| `admin-design-agent` | 7 | `arrangeAdminDashboardWidgets`, `getSiteSettings`, `listAdminSchemes`, `listSiteSettingsGroups`, `saveAdminScheme`, `setDefaultAdminScheme`, `updateSiteSettings` |
| `admin-inbox-agent` | 19 | `addTimelineNote`, `decideApprovalRequest`, `findAdminPage`, `findParty`, `getApprovalRequest`, `getAuditTrailEvent`, `getMyNotificationPreferences`, `getTimeline`, `listApprovalRequests`, `listAuditTrailEvents`, `listNotifications`, `markNotifications`, `redactTimelineEntry`, `restoreDeletedContentItem`, `sendEmail`, `sendNotification`, `sendSmsMessage`, `setMyNotificationPreferences`, `withdrawApprovalRequest` |
| `agreements-agent` | 7 | `cloneAgreement`, `deleteAgreement`, `getAgreementBalance`, `getRecord`, `listAccounts`, `listRecords`, `saveAgreement` |
| `ai-integrations-agent` | 18 | `deleteA2AConnection`, `deleteAIToolInstance`, `deleteMcpConnection`, `deleteMcpPrompt`, `deleteMcpResource`, `getSiteSettings`, `listA2AConnections`, `listAIToolInstances`, `listMcpConnections`, `listMcpPrompts`, `listMcpResources`, `listSiteSettingsGroups`, `saveA2AConnection`, `saveAIToolInstance`, `saveMcpConnection`, `saveMcpPrompt`, `saveMcpResource`, `updateSiteSettings` |
| `ai-knowledge-agent` | 17 | `addAIProfileDocument`, `deleteAIDataSource`, `deleteAIFileSource`, `deleteAIWebCrawler`, `listAIDataSources`, `listAIFileSources`, `listAIProfileDocuments`, `listAIProfiles`, `listAIWebCrawlers`, `removeAIProfileDocument`, `runAIFileSource`, `runAIWebCrawler`, `saveAIDataSource`, `saveAIFileSource`, `saveAIWebCrawler`, `searchAIDataSource`, `syncAIDataSource` |
| `ai-models-agent` | 16 | `cloneAIVoice`, `deleteAIApiKey`, `deleteAIDeployment`, `deleteAIProviderConnection`, `deleteAIVoice`, `getSiteSettings`, `listAIApiKeys`, `listAIDeployments`, `listAIProviderConnections`, `listAIVoices`, `listSiteSettingsGroups`, `saveAIApiKey`, `saveAIDeployment`, `saveAIProviderConnection`, `setAIDeploymentPricing`, `updateSiteSettings` |
| `ai-operations-agent` | 14 | `clearAIUserMemory`, `deleteAIConversation`, `deleteChatInteraction`, `findParty`, `getAIContactMemory`, `listAIConversations`, `listAIProfiles`, `listChatInteractions`, `queryChatSessionMetrics`, `reanalyzeAIConversation`, `rebuildContactAIMemory`, `setAIContactMemory`, `viewAIConversation`, `viewAIProfile` |
| `ai-profiles-agent` | 19 | `deleteAIPersona`, `deleteAIProfile`, `deleteAIProfileTemplate`, `diagnoseAIProfile`, `getAIProfileSettings`, `listAIPersonas`, `listAIProfileTemplates`, `listAIProfileVersions`, `listAIProfiles`, `listAIPromptTemplates`, `listAITools`, `restoreAIProfileVersion`, `saveAIPersona`, `saveAIProfile`, `saveAIProfileTemplate`, `setAIProfileCapabilities`, `testAIProfile`, `updateAIProfileSettings`, `viewAIProfile` |
| `ai-quality-agent` | 14 | `createAITestCaseFromConversation`, `deleteRecord`, `evaluateAIConversation`, `getRecord`, `listAIAlerts`, `listAIConversations`, `listAIProfiles`, `listAITestCases`, `listAITestRuns`, `listRecords`, `runAITests`, `saveRecord`, `simulateAIConversation`, `summarizeAIQuality` |
| `appointments-agent` | 10 | `addToAppointmentWaitlist`, `bookAppointment`, `changeAppointment`, `findAppointmentSlots`, `getAppointment`, `listAppointmentTypes`, `listAppointmentWaitlist`, `listAppointments`, `removeFromAppointmentWaitlist`, `setAppointmentStatus` |
| `assets-agent` | 10 | `deleteAsset`, `deleteAssetType`, `findParty`, `getAsset`, `getRecord`, `listAssets`, `listRecords`, `recordAssetMeterReading`, `saveAsset`, `saveAssetType` |
| `audiences-agent` | 12 | `addCohortMembers`, `checkAudienceMembership`, `deleteCohort`, `deleteUserAudience`, `listAudienceMembers`, `listAudienceRuleOptions`, `listCohortMembers`, `listCohorts`, `listUserAudiences`, `removeCohortMembers`, `saveCohort`, `saveUserAudience` |
| `banking-agent` | 18 | `deleteBankAccount`, `deleteRecord`, `getBankAccount`, `getRecord`, `issueCheck`, `listBankAccounts`, `listChecks`, `listRecords`, `reissueCheck`, `saveRecord`, `setBankAccountStatus`, `setCheckCleared`, `setNextCheckNumber`, `stopCheckPayment`, `testPlaidConnection`, `updateCheck`, `verifyBankAccount`, `voidCheck` |
| `billing-agent` | 18 | `activateRecurringPlan`, `addBillableChargesToInvoice`, `addTimeToInvoice`, `assessLateFee`, `cancelRecurringPlan`, `deductInvoiceDeposit`, `deleteRecord`, `deleteRecurringPlan`, `findParty`, `getMeterUsage`, `getRecord`, `listRecords`, `pauseOrResumeRecurringPlan`, `recordMeterUsage`, `requestInvoiceDeposit`, `runRecurringPlanNow`, `saveRecord`, `saveRecurringInvoicePlan` |
| `bookings-agent` | 10 | `cancelBooking`, `chargeBookingBalance`, `completeBooking`, `getBooking`, `listBookingDates`, `listBookings`, `listProducts`, `saveBookingDate`, `setProductBooking`, `syncBookingCalendar` |
| `calendar-agent` | 15 | `cancelCalendarEvent`, `createCalendarEvent`, `deleteCalendarEvent`, `exportCalendar`, `findCalendarEvents`, `findFreeTime`, `getCalendarEvent`, `getTeamAvailability`, `importCalendarEvents`, `listCalendarCategories`, `listCalendars`, `moveCalendarEvent`, `respondToCalendarEvent`, `searchForUsers`, `updateCalendarEvent` |
| `calendar-setup-agent` | 20 | `deleteAppointmentType`, `deleteCalendar`, `deleteCalendarCategory`, `deleteRecord`, `getAppointmentType`, `getCalendar`, `getRecord`, `listAppointmentTypes`, `listCalendarCategories`, `listCalendars`, `listRecords`, `resetCalendarFeedAddress`, `saveAppointmentType`, `saveCalendar`, `saveCalendarCategory`, `saveRecord`, `searchForUsers`, `setCalendarSubscription`, `shareCalendar`, `syncCalendarSubscription` |
| `catalog-agent` | 17 | `getProduct`, `listProducts`, `saveProduct`, `saveProductPlans`, `saveProductVariants`, `setGroupedProducts`, `setProductAddOns`, `setProductBundleItems`, `setProductDownloadLimits`, `setProductMarkets`, `setProductMembership`, `setProductPriceTiers`, `setProductRecommendations`, `setProductShippingDetails`, `setProductStatus`, `setProductStockTracking`, `updateProductPricing` |
| `contact-center-records-agent` | 13 | `callBackSharedVoicemail`, `deleteSharedVoicemail`, `eraseCallRecording`, `findParty`, `getCallRecording`, `listCallRecordings`, `listCallbackRequests`, `listContactCenterAgents`, `listRecords`, `listSharedVoicemails`, `scheduleContactCenterCallback`, `shareCallRecording`, `updateSharedVoicemail` |
| `contact-center-setup-agent` | 21 | `checkBusinessHours`, `deleteContactCenterRecord`, `deleteRecord`, `getIntervalStatisticsStatus`, `getRecord`, `getSiteSettings`, `listContactCenterAgents`, `listRecords`, `listSiteSettingsGroups`, `listVoiceMedia`, `rebuildIntervalStatistics`, `resyncVoiceMedia`, `saveBusinessHoursCalendar`, `saveContactCenterAgent`, `saveContactCenterEntryPoint`, `saveContactCenterExternalDestinations`, `saveContactCenterQueue`, `saveRecord`, `saveVoiceMedia`, `setOutboundLineAgents`, `updateSiteSettings` |
| `contact-center-supervisor-agent` | 11 | `checkBusinessHours`, `controlLiveAIVoiceCall`, `freeContactCenterAgent`, `getContactCenterHealth`, `getLiveAIVoiceCallTranscript`, `listAIProfiles`, `listContactCenterAgents`, `listLiveAIVoiceCalls`, `listRecords`, `sendMessageToContactCenterAgent`, `sendNoteToLiveAIVoiceCall` |
| `contact-center-workspace-agent` | 13 | `completeOmnichannelActivity`, `controlMySoftPhoneCall`, `deleteMyVoicemail`, `dialFromSoftPhone`, `getMyAgentWorkState`, `listMySoftPhoneHistory`, `markMyVoicemailsRead`, `respondToMyCallOffer`, `setContactCenterAgentState`, `setMessagingAvailability`, `setMyCallRecordingPaused`, `setMyVoicemailGreeting`, `transferMyContactCenterCall` |
| `content-agent` | 20 | `cloneContentItem`, `compareContentItemVersions`, `createOrUpdateContentItem`, `deleteContentItem`, `discardContentItemDraft`, `getContentItem`, `getContentItemSchema`, `getLinkForContentItem`, `getSampleContentItemForContentType`, `listContentItemVersions`, `listContentItems`, `listContentTypesDefinitions`, `localizeContentItem`, `publishContentItem`, `removeNestedContentItem`, `restoreContentItemVersion`, `saveNestedContentItem`, `scheduleContentItem`, `searchForContentItems`, `unpublishContentItem` |
| `content-transfer-agent` | 7 | `deleteContentTransferEntry`, `getContentTransferEntry`, `listContentTransferEntries`, `listContentTransferTypes`, `setContentImportState`, `startContentExport`, `startContentImport` |
| `content-type-agent` | 13 | `applyContentTypeDefinitionFromRecipe`, `getContentPartDefinition`, `getContentTypeDefinition`, `listContentFieldDefinitions`, `listContentPartsDefinitions`, `listContentTypesDefinitions`, `listShapeAlternates`, `removeContentPartDefinition`, `removeContentPartField`, `removeContentTypeDefinition`, `removeContentTypePart`, `saveContentPartField`, `saveContentTypePart` |
| `crm-agent` | 20 | `cancelAIActivity`, `checkContactConsent`, `completeOmnichannelActivity`, `convertLead`, `createOmnichannelActivity`, `deleteActivityBatch`, `getOmnichannelActivity`, `getRecord`, `listActivityBatches`, `listCrmRecords`, `listOmnichannelActivities`, `loadActivityBatch`, `previewActivityBatch`, `purgeOmnichannelActivities`, `recordContactOptOut`, `saveActivityBatch`, `saveCrmRecord`, `saveRecord`, `startAIActivity`, `updateOmnichannelActivities` |
| `customer-agent` | 8 | `deleteCustomerAddress`, `eraseCustomerData`, `exportCustomerData`, `getAddressFormat`, `getCustomer`, `listCustomers`, `saveCustomer`, `saveCustomerAddress` |
| `customer-service-agent` | 14 | `findParty`, `getKnowledgeArticle`, `getMessagingConversation`, `listMailingLists`, `listMessagingBroadcasts`, `listMessagingConversations`, `listMessagingReplyTemplates`, `listRecords`, `searchKnowledgeBase`, `sendMessagingBroadcast`, `sendMessagingMessage`, `setMessagingAvailability`, `transferMessagingConversation`, `updateMessagingConversation` |
| `data-connectors-agent` | 11 | `deleteConnectedDataSet`, `deleteDataConnection`, `getConnectedDataSet`, `listConnectedDataSets`, `listDataConnectionResources`, `listDataConnections`, `previewConnectedDataSet`, `refreshConnectedDataSet`, `saveConnectedDataSet`, `saveDataConnection`, `testDataConnection` |
| `data-pipelines-agent` | 19 | `cancelDataPipelineRun`, `deleteDataPipeline`, `deleteSharedLink`, `discardDataPipelineDraft`, `getDataPipeline`, `getDataPipelineRun`, `getReportDataSetSchema`, `listDataPipelineRuns`, `listDataPipelineStepTypes`, `listDataPipelineVersions`, `listDataPipelines`, `listReportDataSets`, `listSharedLinks`, `previewDataPipeline`, `publishDataPipeline`, `restoreDataPipelineVersion`, `revokeSharedLink`, `runDataPipeline`, `saveDataPipelineDraft` |
| `deployment-agent` | 10 | `applySiteSettings`, `deleteDeploymentPlan`, `executeNonStartupRecipe`, `getOrchardCoreRecipeJsonSchema`, `importDeploymentPackage`, `importOrchardCoreRecipe`, `listDeploymentPlans`, `listNonStartupRecipes`, `listOrchardCoreRecipeStepsAndSchemas`, `saveDeploymentPlan` |
| `disbursements-agent` | 10 | `batchDisbursements`, `cancelDisbursement`, `cancelDisbursementBatch`, `createDisbursement`, `listBankAccounts`, `listDisbursementBatches`, `listDisbursements`, `releaseDisbursementBatch`, `reopenDisbursementBatch`, `settleDisbursementBatch` |
| `dispatch-agent` | 13 | `closeVisit`, `createVisits`, `dispatchFindTechnician`, `dispatchOptimizeAndExplain`, `dispatchRescheduleVisit`, `findServiceTerritory`, `getDispatchBoard`, `getFieldServiceKpis`, `getVisit`, `listVisits`, `setVisitStatus`, `updateVisit`, `workOrderStatus` |
| `estimates-agent` | 11 | `cancelEstimate`, `convertEstimateToInvoice`, `deleteDraftEstimate`, `draftEstimate`, `findParty`, `getRecord`, `listRecords`, `recordEstimateDecision`, `reviseEstimate`, `sendEstimate`, `updateDraftEstimate` |
| `field-service-setup-agent` | 20 | `deleteRecord`, `deleteServiceAgreement`, `deleteServiceTerritory`, `deleteWorkOrderSetting`, `findParty`, `getFieldServiceSetupStatus`, `getRecord`, `getServiceAgreement`, `getSiteSettings`, `getWorkOrderSetting`, `listRecords`, `listServiceTerritories`, `listSiteSettingsGroups`, `listWorkOrderSettings`, `runServiceAgreement`, `saveRecord`, `saveServiceAgreement`, `saveServiceTerritory`, `saveWorkOrderSetting`, `updateSiteSettings` |
| `finance-setup-agent` | 15 | `checkTaxFormFormula`, `deleteIncomeTaxRule`, `deleteRecord`, `deleteTaxRule`, `deleteTaxTable`, `getExchangeRate`, `getRecord`, `listProducts`, `listRecords`, `saveIncomeTaxRule`, `saveRecord`, `saveTaxRule`, `saveTaxTable`, `setProductTaxCategory`, `verifyIncomeTaxRule` |
| `fulfillment-agent` | 11 | `buyShipmentLabel`, `createShipment`, `deleteShipment`, `getOrder`, `getOrderFulfillment`, `getShipmentLabelRates`, `listFulfillmentRequests`, `sendOrderToFulfillmentPartners`, `shipShipment`, `testShippingRates`, `updateShipmentStatus` |
| `inventory-agent` | 19 | `adjustStock`, `cancelPurchaseOrder`, `deletePurchaseOrder`, `deleteStockLocation`, `exportStockLevels`, `getPurchaseOrder`, `getStockItem`, `importStockCounts`, `listProducts`, `listPurchaseOrders`, `listStockItems`, `listStockLocations`, `markPurchaseOrderOrdered`, `receivePurchaseOrder`, `savePurchaseOrder`, `saveStockLocation`, `setProductStockTracking`, `syncInventory`, `transferStock` |
| `invoicing-agent` | 20 | `decideInvoiceApproval`, `deleteDraftCreditNote`, `deleteDraftInvoice`, `draftInvoice`, `findInvoices`, `getCustomerStatement`, `getInvoice`, `issueCreditNote`, `issueInvoice`, `previewCreditNote`, `previewInvoiceAction`, `recordInvoicePayment`, `reinstateInvoice`, `reviseInvoice`, `sendInvoiceReminder`, `sendInvoiceStatement`, `summarizeReceivables`, `updateDraftInvoice`, `voidInvoice`, `writeOffInvoice` |
| `learning-admin-agent` | 20 | `approveCourseCompletion`, `approveEnrollment`, `cancelClassSession`, `clearEnrollmentReview`, `completeCourseItemForLearner`, `enrollLearners`, `extendEnrollment`, `findCourses`, `getClassSessionRoster`, `getEnrollment`, `getLearnerRecord`, `listClassSessions`, `listEnrollments`, `listLearnersExpiringSoon`, `listOverdueLearners`, `recordClassAttendance`, `rejectEnrollment`, `saveClassSession`, `setEnrollmentStatus`, `setLearningCohorts` |
| `learning-authoring-agent` | 17 | `addCourseItems`, `createCourse`, `deleteExternalTool`, `draftCourseOutline`, `draftQuizQuestions`, `draftRubric`, `findCourses`, `getCourse`, `importLearningPackage`, `listExternalTools`, `saveCourseItemSettings`, `saveCourseOutline`, `saveCourseSettings`, `saveCourseworkSettings`, `saveExternalTool`, `setCourseStaff`, `translateCourseItem` |
| `learning-credentials-agent` | 20 | `awardCredential`, `deleteRecord`, `getCredentialAward`, `getRecord`, `listCertificationPathPeople`, `listCertificationPaths`, `listCredentialAwards`, `listEnrollments`, `listExternalLearning`, `listRecords`, `recheckCertificationPath`, `reverseEnrollmentCredits`, `reviewExternalLearning`, `revokeCertificateFromReview`, `revokeCredentialAward`, `saveCertificationPath`, `saveCredentialDefinition`, `saveRecord`, `startCertificationPathForUser`, `verifyCredential` |
| `learning-grading-agent` | 20 | `deleteRecord`, `findCourses`, `getCourse`, `getCourseGradebook`, `getCourseworkSubmission`, `getLearningStatement`, `getRecord`, `gradeCourseworkSubmission`, `gradeSurveyResponse`, `grantSurveyAccommodation`, `listCourseworkSubmissions`, `listGradingQueue`, `listLearningStatements`, `listRecords`, `listSurveyAccommodations`, `listSurveyGradingQueue`, `returnCourseworkSubmission`, `saveRecord`, `startCourseworkSignOff`, `suggestSubmissionScore` |
| `learning-programs-agent` | 16 | `deleteRecord`, `exemptFromRequiredLearning`, `findCourses`, `getContentItemById`, `getRecord`, `getTeamRequiredLearning`, `listContentItems`, `listLearningPathPeople`, `listRecords`, `listRequiredLearningPeople`, `previewRequiredLearning`, `removeRequiredLearningExemption`, `runRequiredLearning`, `saveLearningPath`, `saveRecord`, `startLearningPathForUser` |
| `learning-seats-agent` | 4 | `giveLearningSeat`, `inviteToLearningSeat`, `listMyLearningSeats`, `takeBackLearningSeat` |
| `learning-tutor-agent` | 14 | `acceptMyClassPlace`, `cancelMyClassRegistration`, `enrollMeInCourse`, `explainMyQuizResult`, `getMyCourseworkFeedback`, `getMyLearningProgress`, `getMyNextLesson`, `getMyRequiredLearning`, `listMyClassSessions`, `markMyCourseItemDone`, `registerMeForClassSession`, `searchCourseCatalog`, `startMyLearningPath`, `submitMyCoursework` |
| `mailing-lists-agent` | 19 | `addMailingListMember`, `createMailchimpMergeField`, `deleteRecord`, `eraseMailingListAddress`, `getMailingListMember`, `getMailingListSyncStatus`, `getSiteSettings`, `getTimeline`, `listCoupons`, `listMailchimpAudiences`, `listMailingListMembers`, `listMailingLists`, `registerMailchimpWebhook`, `resendMailingListConfirmation`, `retryMailingListSync`, `saveRecord`, `testMailchimpConnection`, `unsubscribeMailingListMembers`, `updateSiteSettings` |
| `marketing-agent` | 19 | `cancelMarketingCampaign`, `deleteCoupon`, `deleteRecord`, `generateCouponCodes`, `getCampaignAudience`, `getCoupon`, `getMarketingSegment`, `getRecord`, `issueCouponCode`, `listCoupons`, `listCustomers`, `listProducts`, `listRecords`, `previewMarketingCampaign`, `saveCoupon`, `saveMarketingCampaign`, `saveRecord`, `sendMarketingCampaign`, `sendMarketingCampaignTest` |
| `marketplace-agent` | 13 | `deleteProductReview`, `getRecord`, `getVendor`, `listClassifieds`, `listProductReviews`, `listProducts`, `listRecords`, `moderateClassified`, `moderateProductReview`, `saveRecord`, `searchClassifieds`, `setClassifiedListing`, `setProductVendor` |
| `media-agent` | 10 | `deleteMedia`, `getMediaFile`, `getMediaStorageOptions`, `importMediaFromUrl`, `listMediaFiles`, `listMediaProfiles`, `listShortcodes`, `moveMediaFiles`, `purgeMediaCache`, `saveMediaProfile` |
| `messaging-setup-agent` | 13 | `deleteRecord`, `getEmailAddressHealth`, `getRecord`, `listEmailSuppressions`, `listRecords`, `removeEmailSuppressions`, `resumeEmailBulkSending`, `saveEmailAddressSettings`, `saveMessagingEntryPointSettings`, `saveRecord`, `setTextingAgents`, `suppressEmailAddresses`, `testEmailAddressConnection` |
| `my-account-agent` | 19 | `decideMyBusinessOrderApproval`, `deleteMyAddress`, `getMyBusinessAccount`, `getMyCustomerProfile`, `getMyVendorAccount`, `inviteMyAccountMember`, `listMyAccountMembers`, `listMyClassifieds`, `listMyEmailPreferences`, `listMyPaymentMethods`, `listMySites`, `renewMyClassified`, `revokeMyAccountInvitation`, `saveMyAddress`, `saveMyClassified`, `saveMyCustomerProfile`, `updateMyEmailPreferences`, `updateMyPaymentMethod`, `upgradeMyClassified` |
| `my-billing-agent` | 7 | `getMyInvoice`, `getMyPaymentReceipt`, `getMyStatement`, `listMyInvoices`, `listMySurveyResponses`, `payMyInvoices`, `payMyTransaction` |
| `my-learning-records-agent` | 7 | `getMyEducationCredits`, `getMyTranscript`, `listMyCertifications`, `listMyCompetencies`, `listMyCredentials`, `setMyCredentialNameVisibility`, `submitMyExternalLearning` |
| `my-orders-agent` | 15 | `cancelMySubscription`, `declineMyQuote`, `getMyOrder`, `getMyOrderShipments`, `listMyDonations`, `listMyDownloads`, `listMyMemberships`, `listMyOrders`, `listMySubscriptions`, `listMyWishlist`, `requestMyOrderReturn`, `requestQuote`, `submitProductReview`, `updateMyWishlist`, `withdrawMyOrderReturn` |
| `my-pay-agent` | 7 | `closeMyBankAccount`, `listMyBankAccounts`, `listMyPayStatements`, `listMyTaxForms`, `payrollMyPayStatement`, `reviewMyPayStatement`, `updateMyTaxElection` |
| `my-requests-agent` | 5 | `getMyTicketRequest`, `listMyTicketRequests`, `openMyTicketRequest`, `rateMyTicketRequest`, `replyToMyTicketRequest` |
| `my-visits-agent` | 3 | `listMyVisits`, `recordMyVisitWork`, `setMyVisitStatus` |
| `my-work-agent` | 20 | `cancelMyTimeOffRequest`, `claimOpenShift`, `clockMyTime`, `getMyTimeStatus`, `getMyTimesheet`, `listMyIntradayOffers`, `listMyOpenShifts`, `listMyTimeOffRequests`, `listMyWorkNotifications`, `offerMyShift`, `renewMyScheduleFeedAddress`, `requestPunchCorrection`, `respondToShiftTrade`, `saveMyAvailability`, `saveMyWorkNotificationSettings`, `submitMyTimesheet`, `takeIntradayOffer`, `workforceMySchedule`, `workforceRequestTimeOff`, `workforceTimeOffBalance` |
| `omnichannel-setup-agent` | 11 | `deleteOmnichannelAddress`, `deleteOmnichannelRecord`, `deleteRecord`, `getRecord`, `listRecords`, `listSubjectFlows`, `saveOmnichannelAddress`, `saveOmnichannelCadence`, `saveRecord`, `saveSubjectAction`, `saveSubjectFlowSettings` |
| `openid-agent` | 9 | `deleteOpenIdApplication`, `deleteOpenIdScope`, `getOpenIdApplication`, `getOpenIdServerSettings`, `listOpenIdApplications`, `listOpenIdScopes`, `saveOpenIdApplication`, `saveOpenIdScope`, `saveOpenIdServerSettings` |
| `orders-agent` | 19 | `cancelOrder`, `diagnoseOrder`, `getFundraisingCampaignProgress`, `getOrder`, `getOrderFulfillment`, `getOrderReturn`, `getSalesSummary`, `listOrderDownloads`, `listOrderReturns`, `listOrders`, `listProducts`, `receiveOrderReturn`, `resendOrderConfirmation`, `saveDraftOrder`, `saveFundraisingCampaignSettings`, `sendCheckoutRecoveryEmail`, `sendOrderInvoice`, `setOrderDownloadAccess`, `updateOrderReturnStatus` |
| `parent-tenants-agent` | 7 | `changeParentTenantState`, `detachChildTenant`, `getTenantHierarchyOverview`, `moveChildTenant`, `removeParentTenant`, `saveParentTenant`, `unmakeParentTenant` |
| `payments-agent` | 20 | `adjustCustomerLoyaltyPoints`, `adjustCustomerStoreCredit`, `adjustGiftCardBalance`, `disconnectStripe`, `emailGiftCard`, `getGiftCard`, `getOrder`, `getStripeConnectionStatus`, `issueGiftCard`, `listGiftCards`, `listOrders`, `listPaymentIssues`, `listPayments`, `listRefunds`, `previewRefund`, `refundOrder`, `refundPayment`, `resolvePaymentIssue`, `resolveRefund`, `updateGiftCard` |
| `payroll-agent` | 18 | `addPayRunInput`, `calculatePayRun`, `cancelPayRun`, `createPayRun`, `deletePayRunInput`, `getPayProfile`, `getPayRun`, `getPayStatement`, `listPayProfiles`, `listPayRuns`, `listRecords`, `payrollPayRunChanges`, `previewPay`, `processPayRun`, `reissuePayStatementPayment`, `staffFind`, `submitPayRun`, `voidPayStatement` |
| `payroll-filings-agent` | 11 | `amendPayrollFiling`, `closePayrollYear`, `deletePayrollFiling`, `deletePayrollTaxDeposit`, `getPayrollFiling`, `getPayrollYearEnd`, `listPayrollFilings`, `listPayrollLiabilities`, `markPayrollFilingFiled`, `preparePayrollFiling`, `recordPayrollTaxDeposit` |
| `payroll-setup-agent` | 14 | `deletePayProfile`, `deleteRecord`, `getPayProfile`, `getRecord`, `listPayProfiles`, `listRecords`, `previewPay`, `releaseGarnishment`, `retryGarnishmentPayment`, `savePayProfile`, `saveRecord`, `saveRecordWithApproval`, `setEmployerTaxRate`, `staffFind` |
| `phone-numbers-agent` | 13 | `deleteLocalDncList`, `getLocalDncListImportErrors`, `getTelnyxConnectionStatus`, `importLocalDncList`, `listLocalDncLists`, `listNotInServiceNumbers`, `listPhoneNumberVerifications`, `listTelnyxNumbers`, `retryPhoneNumberVerifications`, `searchTelnyxAvailableNumbers`, `setLocalDncListImportState`, `setNumberNotInService`, `setTelnyxNumberCallerName` |
| `point-of-sale-agent` | 15 | `closeRegisterShift`, `declareShiftTips`, `deleteRecord`, `emailPosReceipt`, `getRecord`, `listCardReaders`, `listOrders`, `listRecords`, `listRegisterShifts`, `listStockLocations`, `openRegisterShift`, `recordRegisterCashMovement`, `refundPosSale`, `saveRecord`, `saveRegister` |
| `report-builder-agent` | 20 | `cloneReportDesign`, `deleteReportDesign`, `deleteReportGroup`, `deleteReportView`, `discardReportDesignDraft`, `getReport`, `getReportDataSetSchema`, `listReportDataSets`, `listReportGroups`, `listReportViews`, `listReports`, `queryReportData`, `refreshReportView`, `restoreReportDesignVersion`, `runReport`, `saveReportDesign`, `saveReportGroup`, `saveReportView`, `setReportShareLink`, `shareReportDesign` |
| `reports-agent` | 11 | `deleteReportSubscription`, `exportReport`, `getReport`, `getReportDataSetSchema`, `listReportDataSets`, `listReportSubscriptions`, `listReports`, `queryReportData`, `runReport`, `saveReportSubscription`, `sendReportSubscription` |
| `roles-agent` | 9 | `changeContentItemOwner`, `deleteRole`, `getContentItemAccessRoles`, `getRole`, `listPermissions`, `listRoles`, `saveRole`, `searchForContentItems`, `setContentItemAccessRoles` |
| `sales-channels-agent` | 14 | `deleteRecord`, `getAgentFeedStatus`, `getProductFeedStatus`, `getRecord`, `getSiteSettings`, `listAgentCheckouts`, `listProducts`, `listRecords`, `pushAgentFeeds`, `regenerateProductFeedKey`, `saveAgentFeedTarget`, `saveRecord`, `setProductFeedDetails`, `updateSiteSettings` |
| `search-agent` | 14 | `deleteIndexProfile`, `deleteQuery`, `getIndexProfile`, `listIndexProfiles`, `listQueries`, `rebuildIndexProfile`, `resetIndexProfile`, `runAdHocQuery`, `runQuery`, `saveIndexProfile`, `saveQuery`, `searchIndex`, `synchronizeIndexProfile`, `updateIndexProfileSettings` |
| `security-agent` | 15 | `deleteApprovalPolicy`, `deleteRateLimitPolicy`, `deleteSecret`, `getRecord`, `getSiteSettings`, `listRateLimitPolicies`, `listRecords`, `listSecrets`, `listSiteSettingsGroups`, `migrateCredentialsToSecrets`, `moveSecretsToStore`, `saveApprovalPolicy`, `saveRateLimitPolicy`, `setRateLimitPolicyEnabled`, `updateSiteSettings` |
| `seo-agent` | 17 | `configureContentTypeSchemaOrg`, `configureSiteStructuredData`, `deleteSitemap`, `deleteUrlRewriteRule`, `getContentItemStructuredData`, `getRobotsTxt`, `getSchemaOrgOptions`, `getSiteSettings`, `listSiteSettingsGroups`, `listSitemaps`, `listUrlRewriteRules`, `purgeSitemapCache`, `saveSitemap`, `saveSitemapIndex`, `saveUrlRewriteRule`, `searchForContentItems`, `updateSiteSettings` |
| `service-desk-setup-agent` | 17 | `checkBusinessHours`, `deleteBusinessHoursSchedule`, `deleteRecord`, `deleteServiceLevelPolicy`, `deleteTicketBoard`, `getRecord`, `getTaxonomyTerms`, `getTicketBoard`, `listRecords`, `listTicketOptions`, `saveBusinessHoursSchedule`, `saveRecord`, `saveServiceLevelPolicy`, `saveTaxonomyTerm`, `saveTicketBoard`, `saveTicketEmailTemplates`, `setAgreementTicketTerms` |
| `shop-agent` | 13 | `addBookingToCart`, `addToStoreCart`, `emailStoreOrderLinks`, `findStoreOrder`, `getStoreCart`, `getStoreDiscountLink`, `getStoreProduct`, `searchClassifieds`, `searchStoreProducts`, `setStoreMarket`, `startStoreCheckout`, `subscribeToStockAlert`, `updateStoreCartLine` |
| `site-configuration-agent` | 19 | `disableSiteFeature`, `enableSiteFeature`, `getCustomSettings`, `getSiteFeature`, `getSiteSettings`, `getTranslationStatistics`, `listBackgroundTasks`, `listDynamicTranslations`, `listSiteFeature`, `listSiteSettingsGroups`, `listTimeZoneMaps`, `listTimeZones`, `runBackgroundTask`, `saveCustomSettings`, `saveDynamicTranslations`, `searchSiteFeature`, `sendTestEmail`, `sendTestSms`, `updateSiteSettings` |
| `site-design-agent` | 12 | `getTemplate`, `inspectContentItemShapes`, `listPlacements`, `listShapeAlternates`, `listShortcodes`, `listTemplates`, `listThemes`, `savePlacement`, `saveShortcodeTemplate`, `saveTemplate`, `searchForContentItems`, `setTheme` |
| `site-structure-agent` | 11 | `deleteMenuItem`, `deleteTaxonomyTerm`, `getLinkForContentItem`, `getMenuTree`, `getTaxonomyTerms`, `listAdminMenus`, `saveAdminMenu`, `saveMenuItem`, `saveTaxonomyTerm`, `searchForContentItems`, `setHomepage` |
| `skills-agent` | 13 | `deleteCertificate`, `deleteCertificationType`, `deleteSkill`, `findSkillHolders`, `getSubjectSkills`, `listCertificates`, `listSkills`, `saveCertificate`, `saveCertificationType`, `saveSkill`, `saveSkillAssignment`, `setCertificateStatus`, `verifyCertificateCode` |
| `staff-agent` | 16 | `deleteRecord`, `deleteStaffCapability`, `deleteStaffMember`, `getRecord`, `getStaffMember`, `getStaffOrgChart`, `listRecords`, `listStaffCapabilities`, `listTeamMembers`, `saveRecord`, `saveStaffCapability`, `saveStaffMember`, `setStaffPay`, `staffFind`, `staffReportingLine`, `terminateStaffMember` |
| `store-setup-agent` | 12 | `deleteRecord`, `deleteShippingMethod`, `getRecord`, `getSiteSettings`, `getStoreSetupGuide`, `listRecords`, `runStoreSetupStep`, `saveRecord`, `saveShippingMethod`, `saveStoreEmailTemplate`, `testShippingRates`, `updateSiteSettings` |
| `subscriptions-agent` | 19 | `cancelInstallmentPlan`, `cancelSubscription`, `chargeInstallmentPayment`, `createInstallmentPlan`, `endMembership`, `getInstallmentPlan`, `getSiteSettings`, `getSubscription`, `listInstallmentPlans`, `listMemberships`, `listProducts`, `listSiteProvisioningJobs`, `listSubscriptions`, `resolveSiteProvisioningJob`, `searchForUsers`, `setProductSiteSetup`, `setSubscriptionPaused`, `setSubscriptionPlanEntitlements`, `updateSiteSettings` |
| `survey-distribution-agent` | 13 | `getSurveyCollectorQrCode`, `grantSurveyAccommodation`, `inviteToSurvey`, `listSurveyAccommodations`, `listSurveyCollectors`, `listSurveyInvitations`, `listSurveys`, `revokeSurveyAccommodation`, `saveSurveyCollector`, `saveSurveyInvitationSettings`, `sendSurveyInvitations`, `sendSurveyReminders`, `setSurveyCollectorStatus` |
| `survey-responses-agent` | 20 | `changeBankQuestions`, `changeSurveyResponseScore`, `deleteBankQuestions`, `deleteRecord`, `deleteSurveyResponse`, `getRecord`, `getSurveyResponse`, `gradeSurveyResponse`, `importQuestionBankFile`, `listBankQuestions`, `listRecords`, `listSurveyGradingQueue`, `listSurveyResponses`, `listSurveys`, `regradeSurveyResponse`, `regradeSurveyVersions`, `retrySurveyResponseUpkeep`, `saveBankQuestion`, `saveRecord`, `voidSurveyResponse` |
| `surveys-agent` | 20 | `compareSurveyVersions`, `createSurveyDraft`, `createSurveyTemplateFromSurvey`, `deleteSurvey`, `discardSurveyDraft`, `duplicateSurvey`, `editSurveyDraft`, `getSurvey`, `getSurveyResults`, `getSurveyTranslations`, `listSurveyVersions`, `listSurveys`, `previewSurveyPublish`, `publishSurvey`, `resetSurveyAnonymitySecret`, `restoreSurveyVersion`, `saveSurveyAccess`, `saveSurveyTranslations`, `setSurveyStatus`, `summarizeSurveyAnswers` |
| `tax-filing-agent` | 16 | `amendTaxReturn`, `checkEFilingStatus`, `deleteRecord`, `deleteTaxReturn`, `getRecord`, `getTaxReturn`, `listRecords`, `listTaxReturnPeriods`, `markTaxReturnFiled`, `prepareTaxReturn`, `recordEFilingAnswer`, `recordTaxReturnPayment`, `removeTaxReturnPayment`, `saveRecord`, `setTaxReturnReady`, `submitTaxReturnEFiling` |
| `tenant-agent` | 11 | `createTenant`, `disableTenant`, `enableTenant`, `getTenant`, `listStartupRecipes`, `listTenant`, `listTenantFeatureProfiles`, `reloadTenant`, `removeTenant`, `saveTenantFeatureProfile`, `setupTenant` |
| `tenant-hierarchy-agent` | 14 | `changeChildTenantState`, `discardChildTenant`, `endMyChildTenantSessions`, `grantChildTenantAccess`, `listChildTenantAccessGrants`, `listChildTenantFeatures`, `listChildTenants`, `listMyChildTenants`, `removeChildTenant`, `restoreChildTenant`, `retryChildTenantSetup`, `revokeChildTenantAccess`, `saveChildTenant`, `setChildTenantFeatures` |
| `tickets-agent` | 17 | `addTicketReply`, `cancelTicketApproval`, `createTicket`, `createWorkOrderFromTicket`, `decideTicketApproval`, `deleteTicket`, `findParty`, `getTicket`, `linkTicket`, `listTicketOptions`, `logTicketTime`, `mergeTickets`, `removeTicketProtectedInformation`, `runTicketAction`, `saveTicketFields`, `searchTickets`, `updateTicket` |
| `time-and-attendance-agent` | 19 | `addTimesheetLine`, `decideAttendanceException`, `decidePredictabilityPay`, `decidePunchCorrection`, `decideTimesheet`, `deleteTimeEntry`, `getTimeTotals`, `getTimesheet`, `getWorkerTimeClock`, `listAttendanceExceptions`, `listPredictabilityPay`, `listTimeEntries`, `listTimesheets`, `lockTimesheets`, `prepareTimesheets`, `removeTimesheetLine`, `removeTimesheetPunch`, `saveTimeEntry`, `saveTimesheetPunch` |
| `transactions-agent` | 19 | `addTransactionNote`, `adjustTransaction`, `applyTransactionCredit`, `cancelTransaction`, `cancelTransactionAutoCharge`, `deleteRecord`, `getPaymentReceipt`, `getRecord`, `getTransaction`, `listPayments`, `listRecords`, `listTransactions`, `previewTransactionAction`, `recordTransactionPayment`, `reverseTransactionEntry`, `saveRecord`, `sendTransactionNotice`, `setPartyCollectionSettings`, `setTransactionRemindersPaused` |
| `user-access-agent` | 14 | `deleteUser`, `explainUserAccess`, `getMySignInMethods`, `getUser`, `listRoles`, `listUsers`, `resetUserSignInFactors`, `saveUser`, `saveUserCustomSettings`, `searchForUsers`, `setUserAccountState`, `setUserAvatar`, `setUserDisplayName`, `setUserRoles` |
| `visitor-help-agent` | 11 | `ask`, `bookAppointment`, `changeAppointment`, `dispatchWhereIsMyTechnician`, `findAppointmentSlots`, `findBookingAvailability`, `getKnowledgeArticle`, `listAppointmentTypes`, `searchCourseCatalog`, `searchKnowledgeBase`, `verifyCredential` |
| `webhooks-agent` | 7 | `deleteWebhook`, `listWebhookDeliveries`, `listWebhookEvents`, `listWebhooks`, `rotateWebhookSecret`, `saveWebhook`, `sendWebhookDelivery` |
| `widgets-agent` | 5 | `getContentItemSchema`, `listLayers`, `moveLayerWidget`, `saveLayer`, `saveLayerWidget` |
| `work-orders-agent` | 20 | `answerWorkOrderChecklist`, `attachWorkOrderFile`, `closeWorkOrder`, `completeWorkOrder`, `createFollowUpWorkOrder`, `findParty`, `getAsset`, `getServiceLevelTimers`, `listAssets`, `listServiceLevelRisks`, `listWorkOrders`, `recordAssetMeterReading`, `recordWorkOrderPartUsed`, `setWorkOrderStatus`, `signWorkOrder`, `staffFind`, `updateWorkOrder`, `workOrderCreate`, `workOrderStatus`, `workOrderSummarize` |
| `workflow-agent` | 18 | `cancelWorkflowInstances`, `cloneWorkflowType`, `completeWorkflowUserTask`, `createOrUpdateWorkflow`, `deleteWorkflowInstances`, `deleteWorkflowType`, `editWorkflowDraft`, `getWorkflowActivity`, `getWorkflowInstance`, `getWorkflowType`, `listWorkflowActivities`, `listWorkflowInstances`, `listWorkflowTypeVersions`, `listWorkflowTypes`, `rerunWorkflowInstances`, `runWorkflowType`, `setWorkflowTypeEnabled`, `triggerWorkflowSignal` |
| `workforce-planning-agent` | 20 | `activateForecast`, `addAdherenceException`, `adjustForecast`, `closeIntradayOffer`, `createForecast`, `deleteAdherenceException`, `deleteForecast`, `getAdherenceDay`, `getCapacityPlanProjection`, `getForecast`, `getIntradayStatus`, `getRecord`, `listAdherenceExceptions`, `listForecasts`, `listRecords`, `postIntradayOffer`, `recalculateAdherenceDay`, `reforecastIntraday`, `workforceForecastSummary`, `workforceOutOfAdherence` |
| `workforce-requests-agent` | 17 | `adjustTimeOffBalance`, `assignTimeOffPolicy`, `createShiftTrade`, `decideShiftTrade`, `decideTimeOffRequest`, `getMyAdherence`, `getRecord`, `getShiftSchedule`, `getWorkerTimeOff`, `listMyTeamApprovals`, `listRecords`, `listScheduleChanges`, `listShiftSchedules`, `listShiftTrades`, `listTimeOffRequests`, `requestTimeOffForWorker`, `workforceFindCover` |
| `workforce-scheduling-agent` | 20 | `cancelOpenShift`, `changePublishedShift`, `createShiftSchedule`, `decideOpenShiftClaim`, `deleteDraftShift`, `deleteShiftSchedule`, `fillShiftSchedule`, `getRecord`, `getShiftSchedule`, `listLaborRuleOverrides`, `listOpenShifts`, `listRecords`, `listScheduleChanges`, `listShiftSchedules`, `postOpenShift`, `publishShiftSchedule`, `saveDraftShift`, `workforceExplainViolations`, `workforceFindCover`, `workforceWhoIsWorking` |
| `workforce-setup-agent` | 16 | `createWorkersForAgents`, `deleteRecord`, `deleteTimeTrackerSetting`, `deleteWorkforceSetting`, `getContactCenterTimeStages`, `getRecord`, `getWorkforceSetting`, `getWorkforceSetupStatus`, `listPastPayrollExports`, `listRecords`, `renewTimeClockKioskAddress`, `saveContactCenterTimeStages`, `saveRecord`, `saveTimeTrackerSetting`, `saveWorkerSchedulingPreferences`, `saveWorkforceSetting` |

{/* end agent-roster */}

## Shared framework documentation

The reusable agent model, agent invocation patterns, and delegation concepts are documented in **CrestApps.Core**:

- [Agents](https://core.crestapps.com/docs/core/agents)

## Related Orchard features

- [AI Services](overview)
- [AI Chat](chat)
- [A2A Host](a2a/host)
