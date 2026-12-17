# ASVS 5.0 L2: Accounts and Parties

WP16-T02. Modules: `CrestApps.OrchardCore.Accounts`, `CrestApps.OrchardCore.Parties`. Threat model: [accounts and parties](../threat-model-accounts-and-parties.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-1.2.1` Output encoding | Platform | [platform.md](platform.md#v1-encoding-and-sanitization) |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.SetAccountMembers_ChangesNothing_WhenAUserDoesNotQualify`, `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.SetAccountTeam_RefusesAnIdThatIsNotStaff` |
| `v5.0.0-2.3.1` Steps in order (invitation: issued, accepted once, revoked) | Proven | `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.ADoubleAccept_TellsObserversOnce_AcceptAfterRevokeIsRefused_AndAnUnconfirmedAddressIsRefused`, `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.AcceptAsync_RefusesAnExpiredOrRevokedLink_AndAPersonOfAnotherAccount` |
| `v5.0.0-6.3.3` MFA for account members | Proven: Orchard Core's role setting decides, as for every user; the `Psa` recipe requires it of the Portal Administrator role, and Accounts puts every account admin in that role | `CrestApps.OrchardCore.Psa.IntegrationTests.PortalAdministratorSecurityTests.AnAccountAdmin_IsRequiredToUseTwoFactor_AndAMemberIsNot`, `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.ThePsaTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting`, `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment` |
| `v5.0.0-8.2.1` Function-level access (AI tools) | By design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): access is decided by who may use the AI profile, agent or MCP server; the tools check no permission | `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.ListAccounts_FindsAccountsByName_InEveryAccountType_ForACallerHoldingNoPermission` |
| `v5.0.0-8.2.1` Function-level access (an account's team, which opens "my accounts" scopes, needs `ManageAccountTeams`) | Proven | `CrestApps.OrchardCore.Tests.Accounts.AccountTeamPartDisplayDriverTests` |
| `v5.0.0-2.4.1` Invitations sent limited | Proven: rate-limit group `account-invitations` | `CrestApps.OrchardCore.Psa.IntegrationTests.PortalAdministratorSecurityTests.Inviting_IsRateLimitedPerUser`, `CrestApps.OrchardCore.Psa.IntegrationTests.PortalAdministratorSecurityTests.ThePsaTenant_RegistersTheInvitationRateLimit` |
| `v5.0.0-8.2.2` Data-level access | Proven | `CrestApps.OrchardCore.Tests.Accounts.AccountMembershipTests.FindMembershipAsync_ReturnsNone_ForAGuest_AUserInNoAccount_OrAUserTheAccountDoesNotList`, `CrestApps.OrchardCore.Tests.Accounts.AccountHealthTests.RollUp_HidesChildWithoutPermission`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` |
| `v5.0.0-8.2.3` Field-level access (billing for administrators only) | Proven | `CrestApps.OrchardCore.Tests.Parties.PartyMembershipServiceTests.BillingAccess_OfAnAccount_IsForItsAdminsOnly_WhilePlainMembershipCoversEveryMember`, `CrestApps.OrchardCore.Tests.Parties.PartyMembershipServiceTests.BillingAccess_FromASourceThatDoesNotGrantIt_IsNobodys` |
| `v5.0.0-8.3.1` Checked in the service layer (party search) | Proven | `CrestApps.OrchardCore.Tests.Parties.PartySearchEndpointTests.AUser_SearchesOnlyTheKindsTheyMaySearch`, `CrestApps.OrchardCore.Tests.Parties.PartySearchEndpointTests.AKindWithoutASearchPermission_OrWithoutASource_IsNeverSearched` |
| `v5.0.0-9.2.1`, `v5.0.0-9.2.2` Invitation tokens expire and serve one purpose | Proven | `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.AcceptAsync_RefusesAnExpiredOrRevokedLink_AndAPersonOfAnotherAccount`, `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.AcceptAsync_MakesThePersonWithTheInvitedAddressAMember_AndRefusesEveryoneElse` |
| `v5.0.0-15.3.3` No mass assignment of drafts | Proven | `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.AChange_NeverPublishesAPendingDraft_AndPublishesForAnAnonymousCallerHoldingNoPermission` |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Security events logged | Partly proven: content changes are in the Audit Trail (`Psa` recipe); member changes have no event | `CrestApps.OrchardCore.Tests.Psa.PsaModuleTests.PsaRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |
| `v5.0.0-5.x` File handling | N/A: accounts hold no uploads of their own (attachments are Platform) | — |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-16.3.x` member and role changes on an account | Audit Trail event provider for account membership changes (gap G6) |
| `v5.0.0-14.2.1` invitation token in the Referer header | Integration test: the acceptance page answers with `Referrer-Policy: no-referrer` (ACC-I4) |
| `v5.0.0-2.4.1` invitation acceptance hammered | Rate-limit group on the acceptance endpoint (ACC-D1) |
