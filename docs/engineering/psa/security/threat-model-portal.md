# Threat model: portal

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

The client portal (`CrestApps.OrchardCore.ProfessionalServices.Portal`) and the portal pages other modules add to it: tickets (my requests, account requests), invoices and estimates, agreements, projects, approvals waiting for an account administrator, and the public help center of the knowledge base. Sign-in by password, e-mail code or customer SSO.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Portal home and sections | Signed-in portal users | `src/Modules/CrestApps.OrchardCore.ProfessionalServices.Portal/Controllers/ProfessionalServicesPortalController.cs`, `src/Modules/CrestApps.OrchardCore.ProfessionalServices.Portal/Services/ProfessionalServicesPortalServices.cs` (`ProfessionalServicesPortalAccess`, sections) |
| Ticket portal | Portal users and guests | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalController.cs` |
| My Invoices, My Estimates | Portal users who may pay for the party | `src/Modules/CrestApps.OrchardCore.Invoicing/Controllers/MyInvoicesController.cs`, `MyEstimatesController.cs` |
| My Agreements | Portal users of the account | `src/Modules/CrestApps.OrchardCore.Agreements/Controllers/MyAgreementsController.cs` |
| Portal projects | Portal users of the account | `src/Modules/CrestApps.OrchardCore.Projects/Controllers/ProjectPortalController.cs` |
| Portal approvals | Account administrators | `ProfessionalServicesPortalController.cs` |
| Sign-in with an e-mail code | Portal users | `src/Modules/CrestApps.OrchardCore.Users/Controllers/EmailSignInController.cs` |
| Help center and suggest API | Anonymous visitors | Knowledge Base module |

## Trust boundaries

1. Internet to the portal (anonymous visitors, guests with links, signed-in customers).
2. Customer to the business: internal desks, notes, costs and drafts never reach customers.
3. Account member to account administrator: administrators see the account's tickets and approve its requests.
4. Account to account.

## Data stores

All PSA records through their portal services; the user's party memberships (`IPartyMembershipService`); the PSA portal account part (`ProfessionalServicesPortalAccountPart`, the account's MFA and sharing flags).

## Controls

| Control | Implemented in |
| --- | --- |
| Portal access: who a user is to the portal (account, administrator), every list filtered to the user's account | `ProfessionalServicesPortalServices.cs` (`ProfessionalServicesPortalAccess`) |
| Sections show only to whom they apply; administrator sections only to administrators | `ProfessionalServicesPortalServices.cs` (`ProfessionalServicesPortalSection.AdministratorsOnly`) |
| Ticket portal access (own requests, account sharing, internal desks) | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/TicketPortalAccess.cs` |
| Invoice visibility (issued, billed to a party the user may pay for) | `src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/DefaultInvoiceVisibilityService.cs` |
| MFA for portal administrators: Accounts puts every account admin in the Portal Administrator site role (`AccountAdministratorRoles`, the role named by the PSA feature through `AccountMembersOptions`) and takes them out when they stop being one; Orchard Core's `RoleTwoFactorAuthenticationHandler` with the `RoleLoginSettings` of `src/Modules/CrestApps.OrchardCore.ProfessionalServices/Recipes/professional-services.recipe.json` requires two-factor of that role. No CrestApps two-factor handler, no per-account flag | `src/Modules/CrestApps.OrchardCore.Accounts/Services/AccountAdministratorRoles.cs`; `src/Modules/CrestApps.OrchardCore.ProfessionalServices/Startup.cs` |
| Portal administrators manage members (invite, change role, remove) on `/account/members`, never leaving an account without an admin; invitations rate limited | `src/Modules/CrestApps.OrchardCore.Accounts/Controllers/AccountInvitationsController.cs` |
| Knowledge base: articles filtered by the reader's roles; internal articles never anonymous | Knowledge Base module with Content Access Control |
| Rate limits on anonymous portal posts | `src/Modules/CrestApps.OrchardCore.Tickets/Portal/RateLimitsStartup.cs` |
| Rate limit on change order decisions, per signed-in user | `src/Modules/CrestApps.OrchardCore.Projects/Startup.cs` (`PortalRateLimitsStartup`) |
| No change order decision while the provider's approval request is pending | `src/Core/CrestApps.OrchardCore.Projects.Core/Services/ProjectPortalService.cs`, `ChangeOrderService.cs` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| POR-S1 | Spoofing | A stolen password of a portal administrator is used | Orchard Core's User Login setting requires two-factor sign-in of the Portal Administrator role, set by the `ProfessionalServices` recipe; every account admin is in that role | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalAdministratorSecurityTests.AnAccountAdmin_IsRequiredToUseTwoFactor_AndAMemberIsNot`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalAdministratorSecurityTests.AnAccountAdmin_WhoseRoleWasTakenAwayOnTheUserEditor_GetsItBack`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_RequiresTwoFactorSignIn_OfItsPrivilegedRoles_ThroughOrchardCore`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.TheProfessionalServicesTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment` |
| POR-S2 | Spoofing | An e-mail sign-in code is guessed or reused | A code works once, for its account, e-mail and tenant, expires after ten minutes and is used up by five wrong tries | `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.TheRightCodeWorksOnce`, `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.ACodeIsForItsAccountItsAddressAndItsTenantOnly`, `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.FiveWrongTriesUseTheCodeUp`, `CrestApps.OrchardCore.Tests.Customers.EmailSignInCodesTests.ACodeExpiresAfterTenMinutes` |
| POR-S3 | Spoofing | A guest link is forwarded | See TKT-S5 in [tickets](threat-model-tickets-and-email-intake.md) | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.AGuestsLink_IsTradedForACookie_AndALinkForAnEarlierRequesterOpensNothing` |
| POR-T1 | Tampering | A customer sets fields only agents set | The portal applies only customer fields | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.ACustomer_SetsOnlyTheFieldsCustomersFillIn`, `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.TheNewRequestPage_OffersOnlyTheTypesADeskTakesFromThisRequester` |
| POR-R1 | Repudiation | A customer denies approving a change order or accepting an estimate | Portal approvals are approval decisions (who, when, note); the acceptance of an estimate keeps its evidence (`AssentEvidence`: who, when and the document's SHA-256) | `CrestApps.OrchardCore.Tests.Invoicing.EstimateSignatureTests.TheEvidence_HoldsTheOptionsTheCustomerChose`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.DecideAsync_Reject_NeedsANote_AndRejectsAtOnce` |
| POR-T2 | Tampering | A customer approves a change order the provider still reviews | Refused while the approval request is pending; the page shows it is waiting for review, without the buttons | `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.PendingRequest_ThePortalShowsItIsWaitingAndRefuses`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.AChangeOrderWaitingForReview_IsDecidedOnlyByItsApprovers_AndAWithdrawnOneGoesBackToDraft` |
| POR-I1 | Information disclosure | A portal user sees another account's tickets, invoices, agreements or projects | Every portal list is filtered to the user's account; the isolation harness runs each portal list as users of two accounts | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `PortalTicketListProbe`, `PortalSharedAccountTicketsProbe`, `MyInvoicesProbe`, `PortalAgreementsProbe`, `PortalProjectsProbe`), `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalSectionsTests.PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures` |
| POR-I2 | Information disclosure | A member sees colleagues' tickets when the account does not share them | Own tickets only when sharing is off; administrators see the account's | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.PortalUser_OwnTicketsOnly_WhenSharingOff`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.PortalAdmin_SeesAccountTickets` |
| POR-I3 | Information disclosure | The portal shows costs, margins, drafts or internal notes | No internal figures; issued invoices only; public timeline entries only | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalSectionsTests.PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures`, `CrestApps.OrchardCore.Tests.Invoicing.InvoiceVisibilityTests.OneInvoice_IsSeenOnlyWhenIssuedAndBilledToAPartyTheCustomerMayPayFor`, `CrestApps.OrchardCore.Tests.Tickets.TicketTimelineAccessTests.TheRequester_ReadsOnlyThePublicEntriesOfTheirOwnTicket` |
| POR-I4 | Information disclosure | The help center or the suggest API shows internal articles | Internal articles are never offered to anonymous visitors; searches return only what the reader may open | `CrestApps.OrchardCore.Tests.KnowledgeBase.KnowledgeLifecycleTests.InternalArticle_NotInSuggestApiForAnonymous`, `CrestApps.OrchardCore.Tests.KnowledgeBase.AI.SearchKnowledgeBaseToolTests.Search_FindsOnlyTheArticlesForEveryone_WhenNobodyIsSignedIn`, `CrestApps.OrchardCore.Tests.KnowledgeBase.KnowledgeBaseTests.AnAgentAnsweringACustomer_IsOfferedOnlyArticlesTheCustomerCanOpen` |
| POR-D1 | Denial of service | Anonymous portal posts are flooded | Rate-limit groups; the features depend on Rate Limits | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.TheFeaturesWithAnonymousPosts_TurnOnRateLimits_SoTheirLimitsAlwaysApply` |
| POR-E1 | Elevation of privilege | A plain member acts as the account administrator (approvals, billing) | Administrator-only sections and decisions; billing for administrators only | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.Administrator_DecidesOnlyTheirAccountsRequestsWaitingForThem`, `CrestApps.OrchardCore.Tests.Parties.PartyMembershipServiceTests.BillingAccess_OfAnAccount_IsForItsAdminsOnly_WhilePlainMembershipCoversEveryMember` |

## Gaps and follow-ups

- Portal users hold no admin permissions (the `Portal User` and `Portal Administrator` role templates are empty, and Accounts grants the Portal Administrator role only for two-factor; `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.RoleTemplates_NoUnknownPermissions` checks the templates). A role-to-permission access review is now possible with the Access Review data source.
- No open risk specific to the portal beyond the shared ones.
