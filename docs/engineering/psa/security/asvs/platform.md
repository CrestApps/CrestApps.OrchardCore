# ASVS 5.0 L2: platform controls shared by every PSA module

WP16-T02. How to read this checklist: [README](README.md). The PSA modules' checklists mark these rows **Platform**.

The host is Orchard Core (multi-tenant shells, ASP.NET Core Identity, Data Protection, Audit Trail, Rate Limits) plus the shared CrestApps building blocks. A PSA tenant is set up by the `ProfessionalServices` recipe (`src/Modules/CrestApps.OrchardCore.ProfessionalServices/Recipes/professional-services.recipe.json`).

## V1 Encoding and sanitization

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-1.2.1` Output encoding for HTML | Proven (Razor encodes by default; shared renderers encode) | `CrestApps.OrchardCore.Tests.BusinessDocuments.BusinessDocumentHtmlRendererTests.RenderAsync_EncodesEveryValueTakenFromTheDocument`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.EmailOutboundFormattingTests.ToHtml_EncodesWhatTheWriterTypedSoNothingIsTakenAsMarkup`, `CrestApps.OrchardCore.Tests.Modules.Reports.ReportLinkValueTests.TheReportPage_RendersALinkAsAnEncodedAnchor` |
| `v5.0.0-1.2.4` Parameterized queries | Proven by construction: YesSql and Dapper parameters everywhere; connected SQL data sets only read | `CrestApps.OrchardCore.Tests.DataConnectors.RelationalDataConnectorTests.ValidateQuery_RefusesAQueryThatCouldDoMoreThanRead` |
| `v5.0.0-1.3.6` SSRF protection for server-side requests to user-supplied URLs | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorNetworkTests.ResolveAllowedAsync_RefusesALoopbackHost_ByDefault`, `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.EgressGuardTests.RequestToALoopbackAddress_FromAChild_IsRefused`, `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.EgressGuardTests.RequestToASiblingsHost_FromAChild_IsRefused` |
| `v5.0.0-1.3.11` Mail header injection | Proven | `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.MessagingSubjectsTests.Clean_FoldsLineBreaksSoASubjectCannotInjectAHeader` |
| `v5.0.0-1.2.10` *(L3, met)* CSV formula injection | Proven | `CrestApps.OrchardCore.Tests.Regression.CsvFormulaInjectionTests.ReportCsvExport_GuardsACellThatStartsLikeAFormula` |
| `v5.0.0-1.5.2` Safe deserialization | Proven by construction: System.Text.Json without polymorphic type names from input | Unproven by test, see below |

## V3 Web frontend security

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-3.5.1` CSRF protection | Proven | `CrestApps.OrchardCore.Tests.Architecture.AdminPostAntiforgeryArchitectureTests.NoPostCapableControllerActionOptsOutOfAntiforgery`, `CrestApps.OrchardCore.Tests.Architecture.AdminPostAntiforgeryArchitectureTests.TheKnownCatalogPostActionsAreDiscovered` |
| `v5.0.0-3.7.2` Redirects only to allowed destinations | Proven for delegated access; Orchard Core's `ReturnUrl` handling uses `Url.IsLocalUrl` | `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.DelegatedAccessHttpTests.Open_WithAnExternalReturnUrl_DropsIt` |
| `v5.0.0-3.3.2`, `v5.0.0-3.3.4` Cookie SameSite, HttpOnly; `v5.0.0-3.3.1` Secure | Proven on a PSA tenant: the sign-in and antiforgery cookies are HTTP-only and same-site, and Secure whenever the request is HTTPS (Secure on every request is hosting: serve the site over HTTPS only) | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SecurityHeadersTests.TheProfessionalServicesTenant_SetsHttpOnlySameSiteCookies_SecureOverHttps` |
| `v5.0.0-3.4.3` CSP, `v5.0.0-3.4.4` nosniff, `v5.0.0-3.4.5` Referrer-Policy, `v5.0.0-3.4.6` frame-ancestors | Proven on a PSA tenant: the `ProfessionalServices` recipe turns on Orchard Core's Security feature with `frame-ancestors 'self'`, `base-uri 'self'` and `object-src 'none'`, `nosniff` and `no-referrer`; pages with a form also send `X-Frame-Options: SAMEORIGIN`. The policy has no `script-src` yet (the admin and portal use inline scripts) | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SecurityHeadersTests.TheProfessionalServicesTenant_SendsTheSecurityHeaders_OnTheSignInPageAndThePortal`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_TurnsOnTheSecurityHeaders` |
| `v5.0.0-3.4.1` HSTS | Hosting: Orchard Core's HTTPS feature (Require HTTPS, Enable Strict Transport Security) or the reverse proxy; checked by the go-live checklist | — |

## V6 Authentication

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-6.3.3` MFA for privileged users | Proven: Orchard Core's role setting, set by the `ProfessionalServices` recipe | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.TheProfessionalServicesTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_RequiresTwoFactorSignIn_OfItsPrivilegedRoles_ThroughOrchardCore` |
| `v5.0.0-6.3.4` Consistent strength on every pathway | Partly proven: the two-factor handler runs on every sign-in; delegated sign-in into child tenants refuses a password-only session | `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.SecurityFlowTests.OpenChild_WhenThePolicyRequiresTwoFactor_AndTheUserSignedInWithAPassword_IsRefused` |
| `v5.0.0-6.5.1` One-time codes used once, `v5.0.0-6.5.5` code lifetime, `v5.0.0-6.6.3` code attempts limited | Proven for e-mail sign-in codes | `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.TheRightCodeWorksOnce`, `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.ACodeExpiresAfterTenMinutes`, `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.FiveWrongTriesUseTheCodeUp` |
| `v5.0.0-6.6.2` A code is bound to its request | Proven | `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.ACodeIsForItsAccountItsAddressAndItsTenantOnly` |
| `v5.0.0-6.3.1` Credential stuffing and brute force | Proven: the `ProfessionalServices` recipe allows 5 wrong passwords in a row and locks the account for 15 minutes on the next one (Session Policy, Passwords and Lockout; Orchard Core's user store counts one behind Identity, so the lock comes on the sixth); sign-in rate limits; secret attempts limited | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.TheProfessionalServicesTenant_RefusesAShortPassword_AndLocksAnAccountAfterRepeatedFailedSignIns`, `CrestApps.OrchardCore.Tests.Core.Security.SecretAttemptLimiterTests.BeginAttemptAsync_TriesSentTogether_LetNoMoreThanTheLimitThrough_AndLockNobodyOut` |
| `v5.0.0-6.2.1` Password length | Proven: the `ProfessionalServices` recipe asks for 10 characters and 4 different ones (Session Policy, Passwords and Lockout; never below Identity's defaults), with Identity's default composition rules | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_SetsPasswordAndLockoutRules_ThatIdentityApplies`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ThePasswordPolicy_NeverLowersIdentitysDefaults`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.TheProfessionalServicesTenant_RefusesAShortPassword_AndLocksAnAccountAfterRepeatedFailedSignIns` |
| `v5.0.0-6.2.2` to `v5.0.0-6.2.12` Other password rules | Orchard Core Identity (change, paste, breached-password checks) | Unproven, see below |
| `v5.0.0-6.4.3` Password reset does not bypass MFA | Orchard Core | Unproven, see below |

## V7 Session management

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-7.1.1` Documented timeouts | Proven: 30 minutes idle, 12 hours at most (plan 16.3, `src/Modules/CrestApps.OrchardCore.Users/Services/SessionPolicy.cs`) | — |
| `v5.0.0-7.3.1` Inactivity timeout | Proven, with a page that polls left open too | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.Idle31Minutes_RequiresSignIn`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.AnOpenBoard_AsksForItsCards_WithoutKeepingAnIdleSessionAlive`, `CrestApps.OrchardCore.Tests.Architecture.PolledEndpointArchitectureTests.EveryPolledEndpoint_IsMarkedNotUserActivity` |
| `v5.0.0-7.3.2` Absolute lifetime | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.IssuedThirteenHoursAgo_RequiresSignIn` |
| `v5.0.0-7.4.5` Administrators end a user's sessions; `v5.0.0-7.5.2` user ends sessions | Proven where tenant hierarchy is used | `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.SecurityFlowTests.SignOutEverywhere_EndsEveryOpenSessionOfTheUser` |
| `v5.0.0-7.2.1` Sessions checked by the server; cookies not valid across tenants | Proven | `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.ParentIsolationTests.ACookieOfOneParent_CopiedToTheOtherParent_DoesNotSignIn`, `CrestApps.OrchardCore.TenantHierarchy.IntegrationTests.ParentIsolationTests.AChildSessionCookie_CopiedToTheOtherParentsChild_DoesNotSignIn` |
| `v5.0.0-7.4.1` Sign-out ends the session; `v5.0.0-7.4.2` disabling a user ends sessions | Orchard Core (security stamp) | Unproven, see below |

## V8 Authorization (shared)

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-8.4.1` Cross-tenant isolation | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TenantIsolationTests.TwoTenants_DoNotSeeEachOthersRecords` |
| `v5.0.0-8.2.2` Data-level access, shared harness | Proven per record family | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.EachSide_SeesItsOwnRecords` |
| `v5.0.0-8.1.1` Documented rules | Plan section 16.2 and each threat model | — |

## V9 Self-contained tokens (signed links)

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-9.1.1` Signature checked | Proven | `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.AnExpiredAlteredOrMissingToken_HoldsNothing` |
| `v5.0.0-9.1.3` Keys from a trusted source | Proven: tenant Data Protection keys | `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.ATokenFromAnotherSitesKeys_HoldsNothing` |
| `v5.0.0-9.2.1` Validity period | Proven | `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.AnExpiredAlteredOrMissingToken_HoldsNothing` |
| `v5.0.0-9.2.2` Token purpose | Proven | `CrestApps.OrchardCore.Tests.Core.Services.SignedLinksTests.AToken_HoldsItsValue_ForItsPurposeOnly` |

## V11 Cryptography

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-11.2.1` Validated implementations | Proven by construction: ASP.NET Core Data Protection (AES-256-CBC + HMACSHA256) and .NET HMAC; no custom cryptography | — |
| `v5.0.0-11.3.3` Authenticated encryption of stored secrets | Proven | `CrestApps.OrchardCore.Tests.Core.Security.SensitiveValueProtectorTests.Unprotect_WithAnotherPurpose_Throws`, `CrestApps.OrchardCore.Tests.Core.Security.SensitiveValueProtectorTests.TryUnprotect_AValueProtectedWithOtherKeys_ReturnsFalse` |
| `v5.0.0-11.4.2` Password storage | Orchard Core Identity (PBKDF2) | Unproven by a PSA test, see below |
| `v5.0.0-11.5.1` CSPRNG for tokens | Proven by construction: `RandomNumberGenerator` | — |
| Constant-time comparison of signatures | Proven | `CrestApps.OrchardCore.Tests.Modules.Webhooks.WebhookSignatureValidatorTests.HmacSha256Hex_AcceptsTheSendersSignature_AndRefusesATamperedBody` |
| `v5.0.0-11.1.1`, `v5.0.0-11.1.2` Key management policy and crypto inventory | Unproven, see below | — |

## V12 Secure communication

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-12.2.1` TLS for external HTTP | Hosting configuration (App Service, HTTPS feature) | Unproven, see below |
| `v5.0.0-12.3.1`, `v5.0.0-12.3.2` Outbound connections encrypted and validated | Proven for secrets: credentials are never sent over HTTP | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.ApplyAsync_WithATokenEndpointOverHttp_RefusesToSendTheSecret`, `CrestApps.OrchardCore.Tests.Integrations.Rmm.NinjaOneProviderTests.ListDevices_WithoutAnHttpsAddress_Fails`, `CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email.MicrosoftGraphInboundSourceTests.TheSubscription_IsMadeWithASecretClientState_OnlyOnHttps` |

## V13 Configuration

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-13.2.4` Allowlist of outbound destinations | Proven for data connectors and child tenants | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.Resolve_AppendsAPathToTheBaseUrl_AndRefusesAnotherServer` |
| `v5.0.0-13.3.1` Secrets in a secrets store | Proven for records and settings (Data Protection); host secrets in Key Vault (hosting) | `CrestApps.OrchardCore.Tests.Core.Security.SecretSettingTests.ApplySecret_ProtectsANewValue`, `CrestApps.OrchardCore.Tests.Core.Security.SecretSettingTests.ApplySecret_KeepsTheStoredValue_WhenNothingIsPosted` |
| `v5.0.0-13.4.2` Debug off in production; `v5.0.0-13.4.5` no exposed diagnostics | Partly proven | `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ContactCenterHealthEndpointsTests.Dependencies_NeverDisclosesExceptionDetail`; production settings are unproven, see below |

## V14 Data protection

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-14.2.1` No sensitive data in URLs | Proven for guest links (traded for a cookie) | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.AGuestsLink_IsTradedForACookie_AndALinkForAnEarlierRequesterOpensNothing` |
| `v5.0.0-14.2.4` Controls on sensitive data | Proven: protected values show only a mask | `CrestApps.OrchardCore.Tests.Core.Security.SensitiveValueProtectorTests.ToString_OfAProtectedValue_ShowsOnlyTheMask`, `CrestApps.OrchardCore.Tests.Core.Security.SensitiveValueProtectorTests.MaskValue_ShowsOnlyTheLastCharacters` |
| `v5.0.0-14.1.1`, `v5.0.0-14.1.2` Data classification | Plan section 16.4 (personal data) | Unproven as a document per field, see below |

## V5 File handling (attachments)

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-5.2.2` Type checked by content | Proven | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AFileWhoseBytesMatchNoFormat_IsRefused_EvenWithAPictureName`, `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AFormatTheSiteDoesNotAllow_IsRefused` |
| `v5.0.0-5.2.1` Size and count limits | Partly proven | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.TooManyFiles_AreRefused`; the per-file size limit has no test, see below |
| `v5.0.0-5.3.1` Uploaded files are never served as code | Proven: stored encrypted outside the web root, served only through the download endpoint | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.ADownload_NeedsTheOwnersPermission_OrAGenuineSignedLink` |
| `v5.0.0-5.3.2` No path from the user's file name | Proven by construction: stored by id | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AnAcceptedFile_IsStoredWithTheTypeItsBytesShow_AndReadBack` |
| `v5.0.0-5.4.3` Malware scanning | Proven (hook) | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AScannerCanRefuseAFile` |
| Unknown and forbidden ids answer alike | Proven | `CrestApps.OrchardCore.Tests.Attachments.AttachmentTests.AGuest_GetsTheSameAnswerForAnUnknownIdAsForAFileTheyMayNotRead` |

## V2 and V4: anti-automation and webhooks

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.4.1` Anti-automation on anonymous endpoints | Proven for the ticket portal, the web form, and the RMM and accounting webhooks | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.TheFeaturesWithAnonymousPosts_TurnOnRateLimits_SoTheirLimitsAlwaysApply`, `CrestApps.OrchardCore.Tests.PublicForms.TicketFormRateLimitTests.AVisitor_IsHeldToFiveRequestsInTenMinutes_ByTheFormsRateLimitsGroup`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesWebhookRateLimitTests` |
| `v5.0.0-9.2.1` Old provider deliveries refused | Proven: a delivery that carries its event time is refused outside the inbox's freshness window (`ProviderWebhookInboxOptions.MaxDeliveryAgeHours`, 72 by default and never past the tombstones; `MaxClockSkewMinutes`, 5) | `CrestApps.OrchardCore.Tests.Modules.Webhooks.ProviderWebhookInboxFreshnessTests` |
| `v5.0.0-2.3.3` All-or-nothing processing of webhook deliveries | Proven | `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ProviderWebhookInboxTests.AcceptAsync_WhenDeliveryIsNew_CommitsPendingMessageBeforeReturning`, `CrestApps.OrchardCore.Tests.Architecture.ProviderWriteIdempotencyArchitectureTests.EveryWebhookInboxHandler_HasATestThatDeliversTheSameEventTwice` |

## V15 Secure coding and architecture

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-15.1.2` Inventory of components (SBOM) | Central package management (`Directory.Packages.props`); NuGet audit in CI | Unproven as an SBOM artifact, see below |
| `v5.0.0-15.2.1` Components patched within time frames | Dependabot and NuGet audit in CI | Unproven as a documented time frame, see below |
| `v5.0.0-15.3.2` No redirects followed to other servers | Proven | `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.SendAsync_RefusesARedirectToAnotherServer_SoCredentialsNeverLeave` |
| `v5.0.0-15.3.3` Mass assignment | Proven pattern: view models and drivers apply named fields only | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.ACustomer_SetsOnlyTheFieldsCustomersFillIn` |

## V16 Security logging and error handling

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-16.1.1` Logging inventory | [evidence-exports.md](../evidence-exports.md) lists the logs and where each is kept | — |
| `v5.0.0-16.2.1` Who, what, when, where | Proven for the Audit Trail events that have tests | `CrestApps.OrchardCore.Tests.Tickets.TicketWebhookTests.TheAuditTrail_RecordsADeskMoveWithIdsAndTheWorkflowActor_AndNotOtherChanges` |
| `v5.0.0-16.3.1` Authentication events logged | Proven: the `ProfessionalServices` recipe turns on the Users Audit Trail | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |
| `v5.0.0-16.4.1` Log injection | Proven | `CrestApps.OrchardCore.Tests.Modules.ContactCenter.ContactCenterOperationalLogPrivacyTests.SanitizeLogValue_WhenValueContainsControlCharacters_StripsControlCharactersForLogForgingProtection` |
| `v5.0.0-16.4.2` Logs protected | Audit Trail is read with its own permission; 400-day retention in the `ProfessionalServices` recipe | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |
| `v5.0.0-16.5.1` Generic error messages | Partly proven | `CrestApps.OrchardCore.Tests.Agent.SiteOperations.SiteOperationsToolsTests.ListBackgroundTasks_WithAName_ReturnsTheRecentRunsWithoutTheStackTrace`, `CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorHttpTests.ApplyAsync_WithAMissingApiKey_FailsWithAMessageThatNamesNoSecret` |
| `v5.0.0-16.3.2` Failed authorization logged; `v5.0.0-16.3.3` bypass attempts logged | Unproven, see below | — |
| `v5.0.0-16.4.3` Logs sent to a separate system | Hosting (Application Insights / OpenTelemetry export) | Unproven, see below |

## Unproven

| Requirement | Why | Plan |
| --- | --- | --- |
| `v5.0.0-6.2.2` to `v5.0.0-6.2.12`, `v5.0.0-6.4.3`, `v5.0.0-11.4.2` | Password change, breached-password checks, reset and hashing are Orchard Core's and ASP.NET Core Identity's | Rely on their own tests; a breached-password check would be an `IPasswordValidator` follow-up |
| `v5.0.0-7.4.1`, `v5.0.0-7.4.2` | Orchard Core signs out and checks the security stamp; no PSA test | Integration test: disable a signed-in user, the next request needs sign-in |
| `v5.0.0-1.5.2` | No test asserts that no type names are read from input | Architecture test that forbids `TypeNameHandling` and `JsonDerivedType` on types bound from requests |
| `v5.0.0-5.2.1` per-file size | The attachment policy has a size limit, untested | Add `AFileOverTheSizeLimit_IsRefused` to `AttachmentTests` |
| `v5.0.0-11.1.1`, `v5.0.0-11.1.2` | No key-management policy or crypto inventory document | Write one with the DR runbook's key backup section |
| `v5.0.0-12.2.1`, `v5.0.0-13.4.2`, `v5.0.0-16.4.3` | Hosting configuration | Checked by the penetration test (T03) and the go-live checklist (WP16-T10) |
| `v5.0.0-14.1.1`, `v5.0.0-14.1.2` | No per-field data classification | Classify the PSA records' fields with the personal-data work of plan 16.4 |
| `v5.0.0-15.1.2`, `v5.0.0-15.2.1` | No SBOM artifact or written patch time frame | Publish a CycloneDX SBOM in the release pipeline; write the time frames into the support policy |
| `v5.0.0-16.3.2`, `v5.0.0-16.3.3` | Refused authorization and input validation are not logged as security events | An authorization handler event that logs refusals of PSA permissions at Warning, with a test |
