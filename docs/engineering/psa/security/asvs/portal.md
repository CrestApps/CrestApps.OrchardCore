# ASVS 5.0 L2: PSA and the PSA portal

WP16-T02. Modules: `CrestApps.OrchardCore.ProfessionalServices` (the recipe, role templates), `CrestApps.OrchardCore.ProfessionalServices.Portal` and the portal pages of other modules. Threat model: [portal](../threat-model-portal.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-6.3.3` MFA for portal administrators | Proven: Orchard Core's role setting, which the `ProfessionalServices` recipe sets for the Portal Administrator role, and Accounts puts every account admin in that role (before the second review nothing assigned it, so this was not enforced) | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalAdministratorSecurityTests.AnAccountAdmin_IsRequiredToUseTwoFactor_AndAMemberIsNot`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalAdministratorSecurityTests.AnAccountAdmin_WhoseRoleWasTakenAwayOnTheUserEditor_GetsItBack`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_RequiresTwoFactorSignIn_OfItsPrivilegedRoles_ThroughOrchardCore`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.TheProfessionalServicesTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment` |
| `v5.0.0-6.5.1`, `v5.0.0-6.5.5`, `v5.0.0-6.6.3` E-mail sign-in codes | Platform | [platform.md](platform.md#v6-authentication) |
| `v5.0.0-8.1.1` Documented rules | Plan section 16.2; role templates in the recipe | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.RoleTemplates_NoUnknownPermissions` |
| `v5.0.0-8.2.1` Function-level access (administrator-only sections and decisions) | Proven | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.Administrator_DecidesOnlyTheirAccountsRequestsWaitingForThem`, `CrestApps.OrchardCore.Tests.Parties.PartyMembershipServiceTests.BillingAccess_OfAnAccount_IsForItsAdminsOnly_WhilePlainMembershipCoversEveryMember` |
| `v5.0.0-8.2.2` Data-level access | Proven | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.PortalUser_OwnTicketsOnly_WhenSharingOff`, `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.PortalAdmin_SeesAccountTickets`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `PortalTicketListProbe`, `PortalSharedAccountTicketsProbe`, `MyInvoicesProbe`, `PortalAgreementsProbe`, `PortalProjectsProbe`) |
| `v5.0.0-8.2.3` Field-level access (no internal figures) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalSectionsTests.PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures` |
| `v5.0.0-8.2.2` Knowledge base articles by reader | Proven | `CrestApps.OrchardCore.Tests.KnowledgeBase.KnowledgeLifecycleTests.InternalArticle_NotInSuggestApiForAnonymous`, `CrestApps.OrchardCore.Tests.KnowledgeBase.AI.SearchKnowledgeBaseToolTests.Search_FindsOnlyTheArticlesForEveryone_WhenNobodyIsSignedIn`, `CrestApps.OrchardCore.Tests.KnowledgeBase.KnowledgeBaseTests.AnAgentAnsweringACustomer_IsOfferedOnlyArticlesTheCustomerCanOpen` |
| `v5.0.0-8.4.1` Tenant isolation | Platform | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TenantIsolationTests.TwoTenants_DoNotSeeEachOthersRecords` |
| `v5.0.0-15.2.3` Only what is needed (cost rates only for finance roles) | Proven | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.RoleTemplates_CostRatesOnlyForFinanceRoles` |
| `v5.0.0-16.3.1`, `v5.0.0-16.4.2` Sign-ins audited and kept | Proven | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |
| `v5.0.0-2.4.1` Anonymous portal posts limited | Proven | `CrestApps.OrchardCore.Tests.Tickets.TicketPortalControllerTests.TheFeaturesWithAnonymousPosts_TurnOnRateLimits_SoTheirLimitsAlwaysApply` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-3.4.x` headers on portal pages | Platform item: header test on a PSA tenant (see [platform.md](platform.md#unproven)) |
| `v5.0.0-6.2.x` the `ProfessionalServices` recipe sets no password policy | Set the policy in the recipe and assert it in `ProfessionalServicesModuleTests` |
