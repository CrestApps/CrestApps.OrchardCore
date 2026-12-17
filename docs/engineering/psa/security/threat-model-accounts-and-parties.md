# Threat model: accounts and parties

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Accounts (`CrestApps.OrchardCore.Accounts`, features Accounts, Accounts.Team, Accounts.Members), parties (`CrestApps.OrchardCore.Parties.Abstractions`, the party search of `CrestApps.OrchardCore.Resources`), staff and teams as account owners, and the Users session policy that guards every account user.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Account content items in the admin (create, edit, publish, account page tabs) | Staff with content permissions on the Account type | Orchard Core Contents; `src/Modules/CrestApps.OrchardCore.Accounts/Startup.cs` (page sections) |
| Account members part editor | Staff | `src/Modules/CrestApps.OrchardCore.Accounts/Drivers/AccountMembersPartDisplayDriver.cs` |
| Invitation link `account/invitations/{token}` | Anonymous visitor, then the invited user | `src/Modules/CrestApps.OrchardCore.Accounts/Controllers/AccountInvitationsController.cs`, `src/Core/CrestApps.OrchardCore.Accounts.Core/Services/DefaultAccountInvitationService.cs` |
| Account search endpoints | Signed-in staff | `src/Modules/CrestApps.OrchardCore.Accounts/Endpoints/AccountSearchEndpoints.cs` |
| Party search endpoint | Signed-in users, per party kind | `src/Modules/CrestApps.OrchardCore.Resources/Endpoints/PartySearchEndpoints.cs` |
| Account AI tools (list, get, set members, set team, locations) | Whoever may use the AI profile or agent that includes them (the tools check no permission) | `src/Modules/CrestApps.OrchardCore.Accounts/AI/*Tool.cs`, `AccountsAIToolBase.cs` |
| Account roll-up (health, children) | Staff | `src/Modules/CrestApps.OrchardCore.Accounts/Services/AccountRollUpService.cs` |
| Recipes and deployment steps | Tenant administrator | Accounts recipe and deployment steps |

## Trust boundaries

1. Internet to tenant (anonymous invitation link).
2. Portal user to account data (a member acts for one account only).
3. Staff to accounts (permission per content type; roll-ups filtered by permission).
4. AI model to account tools (the model proposes, the tool acts without checking the caller's permissions).

## Data stores

Account content items with `AccountMemberIndex` (member user ids, published and latest), the invitations collection (`AccountsConstants.InvitationsCollectionName`, signed tokens), Users (Orchard Core), the role grants of `IRoleGrantService`.

## Controls

| Control | Implemented in |
| --- | --- |
| A user belongs to one published account; the account is found by the member index | `src/Core/CrestApps.OrchardCore.Accounts.Core/Services/AccountMemberService.cs` |
| Party membership and billing access: members act for their account, only account administrators pay for it | `src/Abstractions/CrestApps.OrchardCore.Parties.Abstractions/Services/PartyMembershipService.cs` |
| Invitations: signed single-use token, expiry, revocation, the invited address must be the confirmed address of the user | `DefaultAccountInvitationService.cs`; `AccountInvitationsController.cs` sets `Referrer-Policy: no-referrer` and accepts by POST with antiforgery |
| Party search: each kind needs its own search permission | `PartySearchEndpoints.cs` |
| Roll-up hides children the viewer may not see | `AccountRollUpService.cs` |
| Account admins' site role: every admin of a published account is in the role `AccountMembersOptions.AdministratorRoleName` names (Portal Administrator in the PSA), granted per account and taken back when no account makes them an admin, so Orchard Core's two-factor role setting reaches them | `src/Modules/CrestApps.OrchardCore.Accounts/Services/AccountAdministratorRoles.cs`, `Handlers/AccountMembersPartHandler.cs`, `Handlers/UserAccountMembershipEventHandler.cs` |
| Account team (the "my accounts" scope) changed on the editor only with `ManageAccountTeams` (security critical), not by anyone who may edit the account. The `setAccountTeam` AI tool checks no permission ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): add it only to a profile or agent the people who may choose account teams use | `src/Modules/CrestApps.OrchardCore.Accounts/Drivers/AccountTeamPartDisplayDriver.cs` |
| Members page: admins change roles and remove members through the membership service; the account always keeps an admin; invitations rate limited (`account-invitations`, 30 an hour per user) | `src/Modules/CrestApps.OrchardCore.Accounts/Controllers/AccountInvitationsController.cs` |
| AI tools check no permission ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): who may use them is decided by the AI profile or agent; they run the editors' rules and never publish a pending draft | `AccountsAIToolBase.cs` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| ACC-S1 | Spoofing | Someone with a forwarded invitation link joins the account | The invitation is accepted only by a signed-in user whose confirmed e-mail is the invited address | `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.AcceptAsync_MakesThePersonWithTheInvitedAddressAMember_AndRefusesEveryoneElse`, `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.ADoubleAccept_TellsObserversOnce_AcceptAfterRevokeIsRefused_AndAnUnconfirmedAddressIsRefused` |
| ACC-S2 | Spoofing | An old, revoked or reused invitation link still works | Expiry, revocation and single use | `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.AcceptAsync_RefusesAnExpiredOrRevokedLink_AndAPersonOfAnotherAccount` |
| ACC-S3 | Spoofing | A stolen session of an account member is used for long | Idle and absolute session limits; MFA through Orchard Core's role setting, which reaches account admins through the Portal Administrator role | `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.Idle31Minutes_RequiresSignIn`, `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment`, `CrestApps.OrchardCore.Psa.IntegrationTests.PortalAdministratorSecurityTests.AnAccountAdmin_IsRequiredToUseTwoFactor_AndAMemberIsNot` |
| ACC-T1 | Tampering | An AI tool call changes an account's members or team with values the editor would refuse | The tools run the editor's rules and change nothing when a value does not qualify | `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.SetAccountMembers_ChangesNothing_WhenAUserDoesNotQualify`, `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.SetAccountTeam_RefusesAnIdThatIsNotStaff` |
| ACC-T2 | Tampering | An AI tool publishes a draft someone else is working on | A tool never publishes a pending draft | `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.AChange_NeverPublishesAPendingDraft_AndPublishesForAnAnonymousCallerHoldingNoPermission` |
| ACC-R1 | Repudiation | A member denies having accepted an invitation | Acceptance is told to observers once; Orchard Core Users Audit Trail records sign-ins and user changes (on in the `Psa` recipe) | `CrestApps.OrchardCore.Tests.Accounts.AccountInvitationServiceTests.ADoubleAccept_TellsObserversOnce_AcceptAfterRevokeIsRefused_AndAnUnconfirmedAddressIsRefused`, `CrestApps.OrchardCore.Tests.Psa.PsaModuleTests.PsaRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |
| ACC-R2 | Repudiation | Changes to an account's members are not attributable | Account changes are content versions with author and date. No Audit Trail event names the member change itself | **Open risk** (G6) |
| ACC-I1 | Information disclosure | A portal user reads another account's records | One account per user from the published member index; the isolation harness runs every account-scoped list as two accounts' users | `CrestApps.OrchardCore.Tests.Accounts.AccountMembershipTests.FindMembershipAsync_ReturnsNone_ForAGuest_AUserInNoAccount_OrAUserTheAccountDoesNotList`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` |
| ACC-I2 | Information disclosure | The party search lists people or accounts the caller may not search | A kind is searched only with its search permission | `CrestApps.OrchardCore.Tests.Parties.PartySearchEndpointTests.AUser_SearchesOnlyTheKindsTheyMaySearch`, `CrestApps.OrchardCore.Tests.Parties.PartySearchEndpointTests.AKindWithoutASearchPermission_OrWithoutASource_IsNeverSearched` |
| ACC-I3 | Information disclosure | An account roll-up shows a child account the viewer may not see | The roll-up drops children without permission | `CrestApps.OrchardCore.Tests.Accounts.AccountHealthTests.RollUp_HidesChildWithoutPermission` |
| ACC-I4 | Information disclosure | The invitation token leaks through the Referer header | `Referrer-Policy: no-referrer` on the invitation page | **Open risk**: no test asserts the header |
| ACC-D1 | Denial of service | Invitation acceptance is hammered | Signed token checked before any write; Orchard Core global rate-limit policy | **Open risk**: no endpoint-specific limit |
| ACC-E1 | Elevation of privilege | A plain member pays or manages billing for the account | Billing access is for account administrators only | `CrestApps.OrchardCore.Tests.Parties.PartyMembershipServiceTests.BillingAccess_OfAnAccount_IsForItsAdminsOnly_WhilePlainMembershipCoversEveryMember`, `CrestApps.OrchardCore.Tests.Parties.PartyMembershipServiceTests.BillingAccess_FromASourceThatDoesNotGrantIt_IsNobodys` |
| ACC-E2 | Elevation of privilege | An AI tool runs for a caller without the permission | Accepted by design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)): the account tools, `setAccountTeam` included, check no permission; who may change accounts through AI is decided by who may use the AI profile or agent that includes them | `CrestApps.OrchardCore.Tests.Modules.Accounts.AI.AccountToolTests.ListAccounts_FindsAccountsByName_InEveryAccountType_ForACallerHoldingNoPermission` |
| ACC-E3 | Elevation of privilege | A staff user without MFA uses a permission that needs it | Orchard Core's role setting, set by the `Psa` recipe, sends members of the roles that see finance, security or every account's data without two-factor sign-in to enrolment | `CrestApps.OrchardCore.Psa.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment` |

## Gaps and follow-ups

- **ACC-R2 (G6):** an Audit Trail event for member and team changes of an account.
- **ACC-I4:** a controller test that the invitation page sends `Referrer-Policy: no-referrer`.
- **ACC-D1:** a rate-limit group on the invitation endpoints, like the ticket portal's.
- Account access reviews now come from the Access Review data source (memberships of accounts, with the member's role): `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Memberships_ComeFromEverySource_OnlyForTheUsersAsked`.
