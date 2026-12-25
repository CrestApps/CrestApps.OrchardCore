namespace CrestApps.OrchardCore.Tests.Architecture;

public sealed partial class ExceptionHandlingRatchetTests
{
    /// <summary>
    /// The files with broad catches that neither logged, rethrew, returned nor used the exception when the ratchet was
    /// set, with their number. Lower a count or delete an entry as they are fixed; never add one.
    /// </summary>
    private static readonly Dictionary<string, int> _knownSilentCatches = new(StringComparer.Ordinal)
    {
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/HealthChecks/ContactCenterNodeServingHealthCheck.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/AnswerProviderCommandTypeExecutor.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.ContactCenter.Core/Services/DialerPacingScheduler.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Handover.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Voice.Core/Services/RealtimeVoiceConversationRunner.Recovery.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxContactCenterVoiceMediaSession.cs"] = 3,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxRecordingIngestJobStore.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.YesSql.Core/WorkQueues/YesSqlLeasedWorkQueue.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIChatSessionPromptDataMigrations.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Migrations/AIChatSessionV1PromptDataMigrations.cs"] = 2,
        ["src/Modules/CrestApps.OrchardCore.Asterisk/Services/AsteriskPjsipCredentialIssuer.cs"] = 6,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/HealthChecks/ContactCenterBackplaneHealthCheck.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.ContentFields/Drivers/PhoneFieldSettingsDriver.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.EventGrid/Endpoints/AzureEventGridEndpoint.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Telephony/Services/DefaultTelephonyInteractionStore.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Wizard/Services/WizardResumeCookieManager.cs"] = 1,
        ["src/Startup/CrestApps.OrchardCore.Samples.A2AClient/Pages/Agents.cshtml.cs"] = 1,
        ["src/Startup/CrestApps.OrchardCore.Samples.McpClient/Pages/Prompts.cshtml.cs"] = 1,
        ["src/Startup/CrestApps.OrchardCore.Samples.McpClient/Pages/ResourceTemplates.cshtml.cs"] = 1,
        ["src/Startup/CrestApps.OrchardCore.Samples.McpClient/Pages/Resources.cshtml.cs"] = 1,
        ["src/Startup/CrestApps.OrchardCore.Samples.McpClient/Pages/Tools.cshtml.cs"] = 1,

        // Found when a bare "return null;", "return false;" or "return;" stopped counting as handling (round 5 of PR
        // #1319). Each was reviewed: the ones that hid a failure now log it or catch only what they expect; these stay,
        // because the constant they return is the answer the caller is written for.
        //  - PdfFontFace: PdfPig throws any type for a font it can't read; the font is skipped and another, or
        //    Helvetica, writes the document.
        ["src/Core/CrestApps.OrchardCore.Pdf.Core/PdfFontFace.cs"] = 3,
        //  - SurveyFormulaService.GetReferences: a formula that does not compile reads nothing; Validate reports why.
        ["src/Core/CrestApps.OrchardCore.Surveys.Core/Formulas/SurveyFormulaService.cs"] = 1,
        //  - The Telnyx clients' body readers: an error body that can't be read only loses the detail of a failure the
        //    caller already reports.
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxApiClient.Transport.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxProvisioningApiService.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxTelephonyCredentialIssuer.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxVoiceMediaProvisioner.cs"] = 1,
        //  - TelnyxWebhookSignatureValidator: a key or signature that can't be read is an invalid signature, so the
        //    webhook is refused (it fails closed).
        ["src/Core/CrestApps.OrchardCore.Telnyx.Core/Services/TelnyxWebhookSignatureValidator.cs"] = 1,
        //  - RealtimeVoiceOffer: a voice list the provider can't give is no reason to refuse saving the profile.
        ["src/Modules/CrestApps.OrchardCore.AI.Chat/Services/RealtimeVoiceOffer.cs"] = 1,
        // Existing debt from main's #1410-#1555 (AI tools and agents, mailing lists, waivers, Bookings, Memberships and Skills),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Modules/CrestApps.OrchardCore.Orders/AI/IssueGiftCardTool.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Orders/AI/RefundOrderTool.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Transactions/AI/RefundPaymentTool.cs"] = 1,
    };

    /// <summary>
    /// The files that returned an exception's message as a failure or put it into a localized text when the ratchet was
    /// set, with their number. Lower a count or delete an entry as they are fixed; never add one.
    /// </summary>
    private static readonly Dictionary<string, int> _knownExceptionText = new(StringComparer.Ordinal)
    {
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/Connectors/Elasticsearch/ElasticsearchDataConnector.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/Connectors/Http/HttpApiDataConnector.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.DataConnectors.Core/Relational/RelationalDataConnector.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Reports.Core/Designer/ReportQueryPlanner.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.AI/Controllers/AIVoiceLibraryController.cs"] = 3,
        // Found once the scan also read HTTP responses: the entitlement policy's own refusal, written for the agent.
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/Controllers/AgentSoftPhoneController.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.ContactCenter/ModelBinders/IvrFlowJsonModelBinder.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.DataConnectors/Controllers/ConnectedDataSetsController.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.DataConnectors/Controllers/DataConnectionsController.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Marketplace/Controllers/VendorPortalController.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Omnichannel.Sms/Handlers/SmsOmnichannelEventHandler.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Proposals/Services/ProposalTermsRenderer.cs"] = 1, // from main's #1666-#1675 when PR #1319 merged main; lower as it is paid down
        ["src/Modules/CrestApps.OrchardCore.Reports/Designer/Recipes/ReportDesignsRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeCheckoutPaymentProvider.cs"] = 4,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeRecurringPaymentProvider.cs"] = 4,
        ["src/Modules/CrestApps.OrchardCore.Stripe/Services/StripeTerminalPaymentProvider.cs"] = 1,

        // Existing debt from main's #1343 (Learning), baselined when PR #1319 merged main;
        // remove as it is paid down.
        ["src/Modules/CrestApps.OrchardCore.Learning.Assessments/Recipes/LearningGradeScalesRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Certifications/Recipes/LearningCertificationPathsRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Certifications/Recipes/LearningCreditTypesRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Coursework/Recipes/LearningSubmissionsRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Packages/Recipes/LearningPackageRuntimeStatesRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning.Programs/Recipes/LearningRequirementsRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Learning/Recipes/LearningEnrollmentsRecipeStep.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.Users/Audiences/UserAudiencesRecipeStep.cs"] = 1,

        // Existing debt from main's #1371-#1377 (admin forms grouped in cards, Taxation tax forms, Omnichannel routing rules),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/TaxForms/TaxFormFormulas.cs"] = 1,

        // Existing debt from main's #1379-#1390 (Surveys, email channel and AI email automation, Payroll, Learning on Surveys),
        // baselined when PR #1319 merged main; remove as it is paid down. The email transports keep the provider's and the
        // mail server's own words in the failure because EmailFailureClassifier reads them to tell a throttle or a block
        // from a passing failure, so they need a classification code of their own before the text can go.
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Email.Core/Transports/OrchardCoreEmailTransport.cs"] = 1,
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Messaging.Email.Core/Transports/SmtpEmailTransport.cs"] = 3,
        // Existing debt from main's #1410-#1555 (AI tools and agents, mailing lists, waivers, Bookings, Memberships and Skills),
        // baselined when PR #1319 merged main; remove as it is paid down.
        ["src/Core/CrestApps.OrchardCore.MailingLists.Core/Sync/MailingListSyncProcessor.cs"] = 1,
        ["src/Modules/CrestApps.OrchardCore.DataConnectors/AI/TestDataConnectionTool.cs"] = 1,
    };
}
