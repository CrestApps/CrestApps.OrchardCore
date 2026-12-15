# ASVS 5.0 L2: RMM connectors and Data Connectors

WP16-T02. Modules: `CrestApps.OrchardCore.Integrations.Rmm` (with its provider packages), `CrestApps.OrchardCore.DataConnectors`, and the shared `CrestApps.OrchardCore.Webhooks` inbox. Threat model: [integrations](../threat-model-integrations.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-1.2.4` Injection through connected SQL data sets | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.RelationalDataConnectorTests.ValidateQuery_RefusesAQueryThatCouldDoMoreThanRead` |
| `v5.0.0-1.3.6` SSRF | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorNetworkTests.ResolveAllowedAsync_RefusesALoopbackHost_ByDefault`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorNetworkTests.IsInternal_TellsTheSiteOwnNetworkFromThePublicOne`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.Resolve_AppendsAPathToTheBaseUrl_AndRefusesAnotherServer` |
| `v5.0.0-2.3.3` Once (alerts, deliveries) | Proven | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.SameAlertTwice_OneTicket`, `CrestApps.OrchardCore.Psa.IntegrationTests.RmmIntegrationTests.Webhook_SameAlertTwice_OneTicket_ThenClearedSolvesIt`, `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.AcceptAsync_WhenDeliveryAlreadyExists_ReturnsDuplicateWithoutWriting` |
| `v5.0.0-2.3.1` Steps in order (a cleared alert does not reopen or close handled work) | Proven | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Cleared_LeavesATicketSomeoneAlreadySolved`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Cleared_WithNoOpenAlert_IsIgnored` |
| `v5.0.0-2.4.1` Anti-automation on the RMM webhook | Proven | `CrestApps.OrchardCore.Tests.Psa.PsaWebhookRateLimitTests.TheRmmWebhookEndpoint_IsInItsRateLimitGroup_HeldPerAddress` |
| `v5.0.0-4.1.5` *(L3, met)* Webhook authenticated per connection | Proven | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Webhook_WithAWrongKey_IsRefused`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Webhook_ForAConnectionTurnedOff_IsNotFound`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.NinjaOneProviderTests.SignatureScheme_IsASharedKeyInItsCustomHeader` |
| `v5.0.0-8.2.1` Function-level access (AI tools) | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.Tool_RefusesACallerWhoIsNotSignedIn`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.Tool_RefusesACallerWithoutItsPermission`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.PreviewConnectedDataSet_NeedsTheReadPermission_AndReadsAsTheCaller` |
| `v5.0.0-8.2.2` Devices go to the account they belong to; a connection serves its own connector | Proven | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmSyncTests.AssetDiscovery_HandsDevicesToAssets_OwnedByTheirAccount`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectionResolverTests.ResolveForAsync_RefusesAConnectionOfAnotherConnector` |
| `v5.0.0-8.4.1` Connected rows per tenant | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.SqlDataSetRowStoreTests.Migration_CreatesTheRowTable_UnderTheTenantTablePrefix` |
| `v5.0.0-12.3.1` Credentials only over HTTPS | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.ApplyAsync_WithATokenEndpointOverHttp_RefusesToSendTheSecret`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.NinjaOneProviderTests.ListDevices_WithoutAnHttpsAddress_Fails` |
| `v5.0.0-13.3.1`, `v5.0.0-14.2.4` Credentials never read back or exported | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.ListDataConnections_NeverReturnsAStoredSecretOrHeaderValue_OnlyWhetherOneIsStored`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorRecipeTests.DeploymentSources_ExportWithoutSecretsOrRows_AndTheRecipeStepsImportTheExportOnAnotherSite`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorRecipeTests.DataConnectionStep_CreatesAConnection_AndProtectsItsSecrets` |
| `v5.0.0-13.2.4` Stored credentials stay with their server | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.SaveDataConnection_RefusesToMoveAStoredCredentialToAnotherServer_ButAllowsAnotherPathOnTheSameServer`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.SaveDataConnection_RefusesAnotherWayOfSigningInWhileACredentialIsStored` |
| `v5.0.0-15.3.2` No redirect to another server | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.SendAsync_RefusesARedirectToAnotherServer_SoCredentialsNeverLeave` |
| `v5.0.0-16.5.1` Errors name no secret | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.ApplyAsync_WithAMissingApiKey_FailsWithAMessageThatNamesNoSecret` |
| `v5.0.0-16.5.2` Behaviour when a source fails or throttles | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.SendAsync_WithARetryAfterDate_WaitsUntilThatDateOnTheSiteClock`, `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.DispatchAsync_WhenRetryBudgetIsExhausted_DeadLettersMessage`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmSyncTests.Sync_OfAConnectionWithAMissingProvider_SaysSo` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-9.2.1` an old RMM delivery is not refused by age | Freshness window where the RMM tool signs a timestamp (gap G8) |
| `v5.0.0-8.2.1` RMM admin pages refuse users without Manage RMM | Controller tests per action |
