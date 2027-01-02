# ASVS 5.0 L2: session policy and the Access Review

WP16-T02. Module: `CrestApps.OrchardCore.Users` (the Session Policy feature and, from WP16-T06, the Access Review feature). How to read: [README](README.md). Evidence: [evidence-exports.md](../evidence-exports.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-7.1.1` Documented timeouts | Proven | Plan section 16.3; `src/Modules/CrestApps.OrchardCore.Users/Services/SessionPolicy.cs` |
| `v5.0.0-7.3.1` Inactivity timeout | Proven, with a page that polls left open too | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.Idle31Minutes_RequiresSignIn`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.AnOpenBoard_AsksForItsCards_WithoutKeepingAnIdleSessionAlive`, `CrestApps.OrchardCore.Tests.Architecture.PolledEndpointArchitectureTests.EveryPolledEndpoint_IsMarkedNotUserActivity` |
| `v5.0.0-7.3.2` Absolute lifetime | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.IssuedThirteenHoursAgo_RequiresSignIn` |
| `v5.0.0-6.3.3` MFA for privileged roles | Proven: Orchard Core's `RoleLoginSettings`, set by the `ProfessionalServices` recipe; the session policy has no two-factor rule of its own | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.TheProfessionalServicesTenant_RequiresTwoFactorOfItsPrivilegedRoles_WithOrchardCoresRoleSetting`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.SessionPolicyTests.RequiredRoleMemberWithout2fa_RedirectedToEnrolment` |
| `v5.0.0-8.2.1` Access Review needs View Access Review | Proven | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.NoIsolationWorldUser_ReadsTheAccessReview_ItNeedsViewAccessReview` |
| `v5.0.0-8.2.2` Memberships of each user only, from every source | Proven | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Memberships_ComeFromEverySource_OnlyForTheUsersAsked`, `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.ProjectMemberships_OfEachIsolationWorldUser_AreOfTheirOwnSideOnly` |
| `v5.0.0-14.2.4`, `v5.0.0-15.3.1` No secret in the review (no hash, stamp, token or authenticator key) | Proven | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Reviewer_ReadsEveryUser_WithRolesGrantsAndLastSignIn_AndNoSecret` |
| `v5.0.0-16.1.1` Inventory of who has access | Proven | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.RolePermissions_ListEachGrantedPermission_AndTheAdministratorGrantsEverything`, `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Reviewer_ReadsUsersPastOnePage` |
| `v5.0.0-16.3.1` Last sign-in from the Audit Trail | Proven | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Reviewer_ReadsEveryUser_WithRolesGrantsAndLastSignIn_AndNoSecret`, `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.WithoutTheAuditTrail_TheLastSignInIsEmpty`, `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.TheFeature_RegistersTheDataSource_AndTheAuditTrailSignIns` |
| `v5.0.0-16.3.x` Role, permission, feature and settings changes in the Audit Trail | Proven: with the Access Review and the Audit Trail on, a role added, changed (with the permissions it grants) or removed, a feature turned on or off, and a valid save of a site settings group are recorded as the user (gap G7). Settings a recipe or code writes without the settings editor are not recorded | `CrestApps.OrchardCore.Tests.Users.SecurityConfigurationAuditTrailTests` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-7.4.3`, `v5.0.0-7.5.2` users list and end their own sessions on a PSA tenant | Orchard Core has no session list; sign-out everywhere exists only with tenant hierarchy. Follow-up: a "sign out other sessions" action that rotates the security stamp |
