# Threat model: integrations (RMM, data connectors, webhooks)

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls). The accounting webhook is in [billing](threat-model-billing-and-accounting.md); the e-mail webhooks are in [tickets](threat-model-tickets-and-email-intake.md).

## Scope

RMM connectors (`CrestApps.OrchardCore.Integrations.Rmm` with its provider packages: device sync, alerts to tickets, asset discovery), Data Connectors (`CrestApps.OrchardCore.DataConnectors`: connections to HTTP APIs, SQL databases and search services, connected data sets, AI tools) and the shared webhook building block (`CrestApps.OrchardCore.Webhooks`: signatures, the provider webhook inbox, outbound deliveries).

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| RMM webhook `rmm/webhooks/{connectionId}` (anonymous POST) | The RMM tool | `src/Modules/CrestApps.OrchardCore.Integrations.Rmm/Endpoints/RmmWebhookEndpoint.cs`, `src/Core/CrestApps.OrchardCore.Integrations.Rmm.Core/Services/RmmWebhookReceiver.cs` |
| RMM connections, mappings, sync | Integration administrators | `src/Modules/CrestApps.OrchardCore.Integrations.Rmm/Controllers/` |
| RMM device sync (background, outbound) | System | RMM sync service |
| Data connections and connected data sets | Data administrators | `src/Modules/CrestApps.OrchardCore.DataConnectors/Controllers/` |
| Data set refresh (background, outbound) | System | `src/Modules/CrestApps.OrchardCore.DataConnectors/BackgroundTasks/` |
| Data connector AI tools | Staff with the tool's declared permission: `ManageDataConnections` for connections, `ManageConnectedDataSets` for data sets, `RefreshConnectedDataSets` to refresh, and `PreviewConnectedDataSetPolicy` (manage data sets and read that one) to preview (see [`tool-access-rules.md`](../../ai/tool-access-rules.md)) | `src/Modules/CrestApps.OrchardCore.DataConnectors/AI/` |
| Recipes and deployment steps of connections | Tenant administrators | `src/Modules/CrestApps.OrchardCore.DataConnectors/Recipes/`, `Deployments/` |
| Outbound webhooks of PSA events (ticket, approval) | Subscribers | Webhooks module |

## Trust boundaries

1. Internet to tenant: anonymous webhooks of RMM tools.
2. Tenant to the outside: outbound calls with stored credentials (RMM APIs, data connector sources).
3. Tenant to the internal network: a connector must not reach loopback, the host's own network or other tenants.
4. Data administrator to credentials: credentials are written once and never read back.

## Data stores

RMM connections (with the webhook key and API credentials in Secrets), device mappings, alerts and the provider webhook inbox; data connections (credentials protected), connected data set definitions and their row tables under the tenant prefix; webhook deliveries.

## Controls

| Control | Implemented in |
| --- | --- |
| RMM webhook: per-connection shared key, constant-time compare, 256 KB cap, durable inbox with dedupe by delivery id, per-IP rate limit (WP16-T01) | `RmmWebhookEndpoint.cs`, `RmmWebhookReceiver.cs`, `src/Modules/CrestApps.OrchardCore.Integrations.Rmm/RateLimitsStartup.cs` |
| Alert handling: the same alert opens one ticket; cleared alerts resolve only when enabled | RMM alert service |
| Outbound HTTP of data connectors: no redirect to another server, secrets only over HTTPS, base-URL pinning | `src/Core/CrestApps.OrchardCore.DataConnectors.Core/Http/DataConnectorHttpClient.cs` |
| Network guard: loopback and the site's own network refused by default | `src/Core/CrestApps.OrchardCore.DataConnectors.Core/Http/DataConnectorNetwork.cs` |
| Relational queries: only a query that reads | `src/Core/CrestApps.OrchardCore.DataConnectors.Core/Relational/RelationalDataConnector.cs` |
| Secrets in connections protected; exports without secrets or rows | Data connector recipe steps and deployment sources |
| Tenant egress guard for child tenants | `src/Core/CrestApps.OrchardCore.TenantHierarchy.Core/Guards/EgressGuard.cs` |
| Webhook inbox and signatures | `src/Core/CrestApps.OrchardCore.Webhooks.Core/Services/ProviderWebhookInbox.cs`, `Signatures/HmacWebhookSignatureValidator.cs` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| INT-S1 | Spoofing | A forged RMM webhook opens or closes tickets | The connection's shared key is checked; a turned-off connection is not found | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Webhook_WithAWrongKey_IsRefused`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Webhook_ForAConnectionTurnedOff_IsNotFound`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.NinjaOneProviderTests.SignatureScheme_IsASharedKeyInItsCustomHeader` |
| INT-S2 | Spoofing | A webhook body is changed in transit | HMAC over the body | `CrestApps.OrchardCore.Tests.Modules.Webhooks.WebhookSignatureValidatorTests.HmacSha256Hex_AcceptsTheSendersSignature_AndRefusesATamperedBody` |
| INT-T1 | Tampering | A redelivered alert opens a second ticket | Dedupe by delivery id and by alert series | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.SameAlertTwice_OneTicket`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.RmmIntegrationTests.Webhook_SameAlertTwice_OneTicket_ThenClearedSolvesIt`, `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.AcceptAsync_WhenDeliveryAlreadyExists_ReturnsDuplicateWithoutWriting` |
| INT-T2 | Tampering | A "cleared" alert closes a ticket an agent already handled | A cleared alert leaves a ticket someone already solved, and is ignored with no open alert | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Cleared_LeavesATicketSomeoneAlreadySolved`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.Cleared_WithNoOpenAlert_IsIgnored` |
| INT-T3 | Tampering | A connected SQL data set runs a statement that writes | Only a query that reads is accepted | `CrestApps.OrchardCore.Tests.DataConnectors.RelationalDataConnectorTests.ValidateQuery_RefusesAQueryThatCouldDoMoreThanRead` |
| INT-T4 | Tampering | Devices of one customer are attached to another account | Discovered devices go to the account their organisation is mapped to | `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmSyncTests.AssetDiscovery_HandsDevicesToAssets_OwnedByTheirAccount`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.RmmAlertTests.AlertNamingOnlyTheDevice_TakesItsOrganizationFromTheSync` |
| INT-R1 | Repudiation | A webhook is acknowledged but its effect is lost | The inbox commits before acknowledging, retries and dead-letters | `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.AcceptAsync_WhenDeliveryIsNew_CommitsPendingMessageBeforeReturning`, `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.DispatchAsync_WhenRetryBudgetIsExhausted_DeadLettersMessage` |
| INT-I1 | Information disclosure | A connector sends stored credentials to another server by a redirect or over plain HTTP | Redirects to another server and token endpoints over HTTP are refused; a URL that leaves the base server is refused | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.SendAsync_RefusesARedirectToAnotherServer_SoCredentialsNeverLeave`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.ApplyAsync_WithATokenEndpointOverHttp_RefusesToSendTheSecret`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.Resolve_AppendsAPathToTheBaseUrl_AndRefusesAnotherServer`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.NinjaOneProviderTests.ListDevices_WithoutAnHttpsAddress_Fails` |
| INT-I2 | Information disclosure | Server-side request forgery to the host or the internal network | Loopback and the site's own network are refused by default; child tenants cannot reach loopback or siblings | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorNetworkTests.ResolveAllowedAsync_RefusesALoopbackHost_ByDefault`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorNetworkTests.IsInternal_TellsTheSiteOwnNetworkFromThePublicOne`, `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.EgressGuardTests.RequestToALoopbackAddress_FromAChild_IsRefused`, `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.EgressGuardTests.RequestToASiblingsHost_FromAChild_IsRefused` |
| INT-I3 | Information disclosure | A credential is read back through an AI tool, an error message or an export | Tools never return a stored secret, only whether one is stored; errors name no secret; exports carry no secrets or rows | `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.ListDataConnections_NeverReturnsAStoredSecretOrHeaderValue_OnlyWhetherOneIsStored`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.ApplyAsync_WithAMissingApiKey_FailsWithAMessageThatNamesNoSecret`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorRecipeTests.DeploymentSources_ExportWithoutSecretsOrRows_AndTheRecipeStepsImportTheExportOnAnotherSite`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorRecipeTests.DataConnectionStep_CreatesAConnection_AndProtectsItsSecrets` |
| INT-I4 | Information disclosure | An AI tool moves a stored credential to a server the attacker controls | Moving a stored credential to another server, or another way of signing in while one is stored, is refused; credential arguments are refused | `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.SaveDataConnection_RefusesToMoveAStoredCredentialToAnotherServer_ButAllowsAnotherPathOnTheSameServer`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.SaveDataConnection_RefusesEveryCredentialArgument`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.SaveDataConnection_RefusesAnotherWayOfSigningInWhileACredentialIsStored` |
| INT-I5 | Information disclosure | Connected data set rows of one tenant are read by another | Row tables live under the tenant's table prefix | `CrestApps.OrchardCore.Tests.DataConnectors.SqlDataSetRowStoreTests.Migration_CreatesTheRowTable_UnderTheTenantTablePrefix` |
| INT-D1 | Denial of service | The anonymous RMM webhook is flooded | Per-IP rate-limit group of 1,200 calls a minute; RMM depends on Rate Limits; 256 KB cap | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesWebhookRateLimitTests.TheRmmWebhookEndpoint_IsInItsRateLimitGroup_HeldPerAddress`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesWebhookRateLimitTests.TheFeaturesWithAWebhookEndpoint_TurnOnRateLimits` |
| INT-D2 | Denial of service | An old RMM delivery is replayed | Dedupe by delivery id inside the inbox's horizon; the inbox refuses a delivery whose signed alert time is outside its freshness window | **Mitigated** (G8): `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.RmmIntegrationTests.Webhook_SignedButOlderThanTheFreshnessWindow_IsRefused_AndOpensNoTicket` |
| INT-D3 | Denial of service | A slow or throttling source holds the refresh | Retry-After honoured on the site clock; a refused token is asked for once | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.SendAsync_WithARetryAfterDate_WaitsUntilThatDateOnTheSiteClock`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.SendAsync_WhenATokenIsRefused_AsksForANewOneOnce` |
| INT-E1 | Elevation of privilege | A data connector AI tool runs for a caller without the permission, or reads as someone else | Each tool declares its permission ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)), checked before it runs; a preview needs `ManageConnectedDataSets` and the data set's own read access, and reads as the caller | `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.EveryTool_SaysWhoMayCallIt`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorsToolAccessTests.PreviewingADataSet_NeedsToManageDataSets_AndToReadThatOne`, `CrestApps.OrchardCore.Tests.DataConnectors.AI.DataConnectorAIToolTests.PreviewConnectedDataSet_ChecksNoReadPermission_AndReadsAsTheCaller` |
| INT-E2 | Elevation of privilege | A connection of one connector is used by another | Resolving a connection of another connector is refused | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectionResolverTests.ResolveForAsync_RefusesAConnectionOfAnotherConnector` |

## Gaps and follow-ups

- **INT-D1 (G1): fixed in WP16-T01.** The RMM webhook took anonymous calls with no limit.
