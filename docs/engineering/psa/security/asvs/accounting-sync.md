# ASVS 5.0 L2: Accounting Sync

WP16-T02. Module: `CrestApps.OrchardCore.AccountingSync` (connections over OAuth, the sync queue, mappings, the webhook `accounting-sync/webhooks/{provider}`). Threat model: [billing and accounting](../threat-model-billing-and-accounting.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.3` Related data consistent (one record, one accounting id) | Proven | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.AMappingOfARecordMappedAlready_IsRefused` |
| `v5.0.0-2.3.3` Once, under concurrency | Proven | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.IssuedInvoice_AskedForConcurrently_IsQueuedAndSentOnce`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.Payment_CheckedConcurrently_IsRecordedOnce`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.AccountingSyncTests.IssuedInvoice_AndItsPayment_AreSyncedExactlyOnce_UnderConcurrency` |
| `v5.0.0-2.4.1` Anti-automation on the webhook | Proven | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesWebhookRateLimitTests.TheAccountingWebhookEndpoint_IsInItsRateLimitGroup_HeldPerAddress`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesWebhookRateLimitTests.TheFeaturesWithAWebhookEndpoint_TurnOnRateLimits` |
| `v5.0.0-4.1.5` *(L3, met)* Webhook messages signed | Proven | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.Webhooks_SignedWithTheWebhookKey_AreAccepted_AndOthersRefused` |
| `v5.0.0-8.4.1` Only the site's own company or organisation | Proven | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.QuickBooksOnline_ReadsTheWebhookOfTheSitesCompanyOnly`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.Xero_ReadsTheInvoiceEventsOfTheSitesOrganisationOnly` |
| `v5.0.0-10.x` OAuth client: refresh token rotation and revocation | Proven | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.QuickBooksOnline_CreatesAnInvoice_WithItsRequestId_AndKeepsTheRotatedRefreshToken`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.QuickBooksOnline_ARevokedRefreshToken_FailsUntilTheConnectionIsRenewed`, `CrestApps.OrchardCore.Tests.DataConnectors.OAuthRefreshTokenServiceTests.TwoServersRefreshingAtOnce_NeverUseARefreshTokenTwice` |
| `v5.0.0-16.5.2` Secure behaviour when the provider fails | Proven | `CrestApps.OrchardCore.Tests.AccountingSync.AccountingSyncTests.ProviderDown_AfterTheLastAttempt_GivesUp_AndCanBeRetried`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests.Xero_AValidationError_IsReadForTheSyncLog_AndNotRetried` |
| `v5.0.0-13.3.1` Tokens stored as secrets | Platform | [platform.md](platform.md#v13-configuration) |
| `v5.0.0-9.2.1`, `v5.0.0-2.4.1` An old signed webhook is refused by age | Proven: the provider webhook inbox refuses a delivery whose newest change (QuickBooks Online `lastUpdated`, Xero `eventDateUtc`) is older than its freshness window (72 hours by default, never past the seven-day tombstones) or more than five minutes ahead; the endpoint answers 400 (gap G8) | `CrestApps.OrchardCore.Tests.Modules.Webhooks.ProviderWebhookInboxFreshnessTests`, `CrestApps.OrchardCore.Tests.AccountingSync.AccountingProviderTests` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-8.2.1` sync log, mapping and retry actions refuse users without the permission | Controller tests per action |
