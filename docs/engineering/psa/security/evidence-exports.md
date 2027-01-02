# PSA evidence exports

WP16-T06 (guide section 20, plan sections 16 and 23). Where a reviewer (an auditor, a customer's security team, an internal access review) gets each piece of evidence from a PSA tenant, and how to export it. Everything reuses an existing building block; the only addition is the **Access Review** data source.

## Summary

| Evidence | Source | How a reviewer gets it | Who may |
| --- | --- | --- | --- |
| Who has access: users, roles, sign-in factors, last sign-in | **Access Review** data source, data set *Users to review* (WP16-T06) | Report Builder report or data pipeline on the data set, exported to CSV, Excel or PDF | `ViewAccessReview` (PSA Administrator) |
| What each role may do | Access Review, data set *Role permissions* | Same | `ViewAccessReview` |
| Scoped access: teams, accounts and projects a user belongs to, with the role in each | Access Review, data set *Memberships* | Same | `ViewAccessReview` |
| Sign-ins, failed sign-ins, user changes, content changes, ticket desk moves, approval and rate events | Orchard Core **Audit Trail** (turned on by the `ProfessionalServices` recipe, kept 400 days) | **Audit Trail** admin page, filtered by category, event, user and date | `ViewAuditTrail` |
| Configuration history: features, settings, roles, content definitions, workflows | Orchard Core **Deployments** (export a deployment plan) and the recipes of the `ProfessionalServices` setup | Run a deployment plan with the settings, roles, features and content definitions steps and the PSA modules' own steps, and keep the exported package for each review date | `Export` / `ManageDeploymentPlan` |
| Role and permission definitions as files | Deployments, *Roles* step | Same | `Export` |
| Users and their roles (Orchard Core view) | The Reports module's *Users* data source (`ReportsConstants.UsersDataSource`) | Report Builder | Reports permissions |
| Approval decisions (who decided what and when, with notes) | **Approvals** data source and the approvals export | Approvals list export, or a report on the approvals data set (scoped to what the reader may see) | Approvals permissions |
| Ticket history (status changes, assignments, notes) | Ticket timeline and the ticket data sets (*Entries*, *Changes*) | Ticket page, or a report on the ticket data sets (scoped to the reader's desks) | Ticket permissions |
| Accounting sync log (what was sent, when, failures) | **Accounting Sync** log page and the *Accounting sync* data source (*SyncLog*, *SyncLogAmounts*) | Admin page or report | Accounting Sync permissions |
| RMM alerts and sync | **RMM** data source | Report | RMM permissions |
| Backup and restore logs | The database platform (Azure SQL automatic backups, or SQL Server backup history in `msdb`) and the drill record in the [DR runbook](disaster-recovery-runbook.md) | Azure portal or `az sql db show --query earliestRestoreDate`; for SQL Server, `msdb.dbo.backupset`; the drill record table | Hosting operators |
| Penetration test results | The test report and the findings table in the [penetration test runbook](penetration-test-runbook.md) | Shared under NDA | Security owner |

## Access Review data source

Feature **Access Review** (`CrestApps.OrchardCore.Users.AccessReview`), category Users. It depends on Orchard Core Users, Roles and Data Pipelines Core. Turn it on with the Features page or a recipe; the `ProfessionalServices` recipe turns it on and grants `ViewAccessReview` to the PSA Administrator role template.

It publishes one data source, **Access review**, through the Reports data-source building block, so the Report Builder, dashboards and data pipelines read it like any other data source. Every data set checks `ViewAccessReview` before it lists itself or returns rows (`CanReadAsync`); a reader without it does not see the data source at all.

| Data set | One row per | Fields |
| --- | --- | --- |
| *Users to review* (`AccessReviewUsers`) | User | User id, user name, e-mail, e-mail confirmed, enabled, two-factor on, passkeys, external sign-ins, locked out until, failed sign-ins, last sign-in (from the Audit Trail), roles, role count, role grants with their source |
| *Role permissions* (`AccessReviewRolePermissions`) | Role and permission | Role, role description, grants every permission (the administrator role), permission, description, category, security critical, known permission (false for a claim no feature defines any more) |
| *Memberships* (`AccessReviewMemberships`) | User and scope | User id, user name, source, scope kind, scope id, scope name, role in the scope |

What it never holds: password hashes, security stamps, authenticator keys, recovery codes or any other token. Dates are stored in UTC and shown in the reader's time zone by the Report Builder.

**Last sign-in** comes from the Audit Trail's *Logged in* events of the Users Audit Trail feature. Without the Audit Trail, the field is empty instead of a guess.

**Memberships** come from `IAccessReviewSource` implementations registered by the modules that own each scope:

| Source | Scope kind | Roles | Module |
| --- | --- | --- | --- |
| Teams | Team | The member's team role | `CrestApps.OrchardCore.Teams` (`TeamAccessReviewSource`) |
| Accounts | Account | The member's account roles (for example portal administrator) | `CrestApps.OrchardCore.Accounts`, Account Members feature (`AccountAccessReviewSource`) |
| Projects | Project | Manager, Team member | `CrestApps.OrchardCore.Projects` (`ProjectAccessReviewSource`) |

A module that adds another kind of scope registers its own `IAccessReviewSource` (`CrestApps.OrchardCore.Users.Abstractions`); the data set asks every source for one page of users at a time.

### A quarterly access review with it

1. In the Report Builder, create a report on *Access review > Users to review* with the columns you review (user, enabled, two-factor, last sign-in, roles). Add a filter on *Last sign-in* older than 90 days to find dormant accounts.
2. Create a second report on *Role permissions*, filtered to *Security critical* = yes, to review who can change money, rates and security settings.
3. Create a third on *Memberships* to review account and project access.
4. Export each to PDF or Excel and keep them with the review notes. Or schedule them: a report subscription e-mails the export on the first day of each quarter (only while the subscriber still holds `ViewAccessReview` and the export permission).

### Proof

| What | Test |
| --- | --- |
| Needs the permission; no isolation-world user reads it | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.NoIsolationWorldUser_ReadsTheAccessReview_ItNeedsViewAccessReview` |
| Every user with roles, grants and last sign-in, and no secret | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Reviewer_ReadsEveryUser_WithRolesGrantsAndLastSignIn_AndNoSecret` |
| No Audit Trail, no guess | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.WithoutTheAuditTrail_TheLastSignInIsEmpty` |
| More users than one page | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Reviewer_ReadsUsersPastOnePage` |
| Role permissions, administrator grants everything | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.RolePermissions_ListEachGrantedPermission_AndTheAdministratorGrantsEverything` |
| Memberships from every source, only for the users asked | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Memberships_ComeFromEverySource_OnlyForTheUsersAsked` |
| Project memberships of each side of the isolation world | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.ProjectMemberships_OfEachIsolationWorldUser_AreOfTheirOwnSideOnly` |
| The feature registers the data source and the Audit Trail sign-ins | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.TheFeature_RegistersTheDataSource_AndTheAuditTrailSignIns` |
| The `ProfessionalServices` recipe turns on the Audit Trail (400 days) and the Access Review, and grants it to the PSA Administrator | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesModuleTests.ProfessionalServicesRecipe_TurnsOnTheAuditTrailAndTheAccessReview` |

## Audit Trail

The `ProfessionalServices` recipe turns on `OrchardCore.AuditTrail` and `OrchardCore.Users.AuditTrail` and sets the trimming retention to 400 days (`AuditTrailTrimmingSettings.RetentionDays`), so a yearly review always has thirteen months of events. Before WP16-T06 the recipe left the Audit Trail off (threat-model gap G3).

What it records on a PSA tenant: sign-ins, failed sign-ins, sign-outs, user registration, changes and deletion (Users Audit Trail); content item changes (Contents Audit Trail, for content-backed PSA records); ticket desk moves; approval decisions and rate card events (their modules' Audit Trail providers). What it does not yet record is in the threat-model gaps G6 (several modules' lifecycle and money events) and G7 (role, permission, feature and settings changes): for those, use the Deployments export as configuration history and the module's own history (timeline, sync log, approval decisions).

## Configuration history

Orchard Core keeps no history of settings changes. The evidence is a dated export:

1. Create a deployment plan *Configuration evidence* with Orchard Core's steps for site settings, roles, features, content definitions, workflow types and queries, and the PSA modules' own steps (desks, agreement types, rate cards, approval rules, accounting sync settings). Check that each step leaves secrets out or exports them protected.
2. Run it at each review date and after each change window; keep the package with the change record.
3. Compare two packages with any diff tool to show what changed between them.

The data connector and accounting deployment steps export without secrets (`CrestApps.OrchardCore.Tests.DataConnectors.DataConnectorRecipeTests.DeploymentSources_ExportWithoutSecretsOrRows_AndTheRecipeStepsImportTheExportOnAnotherSite`).

## Backup logs

Backups are the database platform's, not the application's:

- **Azure SQL**: automatic backups; the earliest restore point and the backup retention are on the database's *Backups* blade and from `az sql db show --query earliestRestoreDate`. Export the *Restore* activity log entries for restores.
- **SQL Server**: `msdb.dbo.backupset` and `msdb.dbo.restorehistory` list every backup and restore with its time and size.
- **Drills**: the drill record table in the [DR runbook](disaster-recovery-runbook.md) is the evidence that a restore was tested and how long it took.
