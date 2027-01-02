# Threat model: analytics

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Reporting over PSA records: the data sets each PSA module publishes through the Reports data-source building block (tickets, service levels, projects and allocations, approvals, time approvals, expenses, agreements, invoicing, inventory, AI suggestions, the Access Review), the built-in reports, the Report Builder (designed reports, views, share links, subscriptions, exports, dashboards, widgets), and the reports AI tools. PSA Analytics (`ProfessionalServices.Analytics`) reads the same data sets as the viewer; its nightly snapshots and insight cards are computed as the site.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Data sets of PSA modules | Report readers, through the Report Builder or built-in reports | Each module's `DataSourcesStartup` or `Reports/` folder, for example `src/Modules/CrestApps.OrchardCore.Tickets/Reports/`, `src/Modules/CrestApps.OrchardCore.Projects/Reports/` |
| Built-in reports and their exports | Holders of each report's view and export permissions | Reports module |
| Report Builder: design, run, share, export | Designers; readers a report is shared with; anonymous visitors with a share link | Reports module (`Designer/`), `src/Modules/CrestApps.OrchardCore.Reports/Designer/Handlers/ReportDesignAuthorizationHandler.cs` |
| Report subscriptions (scheduled e-mails) | The subscriber, run in the background | Reports module |
| Reports AI tools | Signed-in staff | Reports module (`AI/`) |
| Access Review data sets | Holders of View Access Review | `src/Modules/CrestApps.OrchardCore.Users/AccessReview/` |

## Trust boundaries

1. Reader to records: a data set returns only what the reader may see in the module's own pages.
2. Report owner to report reader: a shared designed report runs with its owner's access; sharing is a decision of the owner.
3. Tenant to the internet: share links and e-mailed subscriptions leave the site.
4. Background runs: a scheduled run has no request; it runs as the person who saved it.

## Data stores

Report designs, views, groups, share links and subscriptions; the module data sets (read through each module's stores, no copies except kept reads and snapshots such as the ticket backlog).

## Controls

| Control | Implemented in |
| --- | --- |
| Data sets filter by the reader's scope, or hide themselves without the permission (`CanReadAsync`) | Each data set; `RecordDataSource` skips data sets the reader may not read |
| Designed reports: owner's access, sharing to users, roles or anonymous visitors, changes only by the owner with the designer permission | `ReportDesignAuthorizationHandler.cs` |
| Export permission separate from view; subscriptions check it at each run | Reports module |
| Share links: e-mailed, never returned to an AI tool; revocable | Reports module share-link service |
| CSV formula guard on exports | Reports CSV writer |
| Row caps on designed queries | `src/Core/CrestApps.OrchardCore.Reports.Core/Designer/ReportQueryLimits.cs` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| ANA-S1 | Spoofing | An anonymous visitor runs a report not shared publicly | Anonymous visitors run only a report shared with the anonymous role, and never change one; sharing publicly needs its own permission | `CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module.ReportDesignAuthorizationHandlerTests.AnonymousVisitor_CanRunOnlyAReportSharedWithTheAnonymousRole`, `CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module.ReportDesignAuthorizationHandlerTests.AnonymousShare_NeverGrantsChanges`; the AI tools check no permission (#1590), so `shareReportDesign` shares with anonymous visitors for whoever may use the profile: `CrestApps.OrchardCore.Tests.Modules.Reports.AI.ReportsAIToolTests.ShareReportDesign_SharesWithAnonymousVisitors_WithoutThePermissionToShareReportsPublicly` |
| ANA-T1 | Tampering | A reader a report is shared with changes it | Only the owner, with the designer permission, changes it | `CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module.ReportDesignAuthorizationHandlerTests.SharedUser_CanRunButNotChangeTheReport`, `CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module.ReportDesignAuthorizationHandlerTests.Owner_CanChangeTheirReport_OnlyWithTheDesignerPermission`, `CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module.ReportDesignAuthorizationHandlerTests.UnrelatedPermission_IsNeverGranted` |
| ANA-T2 | Tampering | An exported CSV runs a formula in the reader's spreadsheet | Cells that start like a formula are guarded | `CrestApps.OrchardCore.Tests.Regression.CsvFormulaInjectionTests.ReportCsvExport_GuardsACellThatStartsLikeAFormula` |
| ANA-T3 | Tampering | A forged link value in a report leads to a dangerous address | Unsafe link addresses are refused | `CrestApps.OrchardCore.Tests.Modules.Reports.ReportLinkValueTests.TryGetLink_RefusesAForgedUnsafeAddress` |
| ANA-R1 | Repudiation | Nobody knows who shared a report publicly or who exported data | Share links record who made them; exports are not audited | **Open risk** (G6, G7): no Audit Trail event for report sharing, share links or exports |
| ANA-I1 | Information disclosure | A reader sees tickets of desks or teams outside their scope through a data set | Ticket data sets follow the reader's ticket scope; a reader who loses access gets nothing on the next run; redacted text stays empty | `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.ATeamReader_SeesTheirTeamsTickets_AndEveryoneReaderSeesAll_AndAStrangerNothing`, `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.EntriesChangesLinksAndBacklog_FollowTheSameScope`, `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.AReaderWhoLosesAccess_GetsNothingOnTheNextRun`, `CrestApps.OrchardCore.Tests.Tickets.TicketReportDataSourceTests.ARedactedEntrysText_IsEmptyInTheEntriesDataSet`, `CrestApps.OrchardCore.Tests.Tickets.TicketCategoryReportingTests.TheCategoriesDataSet_ListsEachCategoryOnce_OnlyToAReaderWithATicketScope` |
| ANA-I2 | Information disclosure | Project, allocation or attainment data sets show another side's records | The isolation harness runs the data sets as users of two sides | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `ProjectsDataSetProbe`, `AllocationsDataSetProbe`, `TicketAttainmentDataSetProbe`) |
| ANA-I3 | Information disclosure | Invoicing, inventory or agreement data sets reach a reader without the permission | Hidden without the permission; the agreement and invoice data sets hold only the accounts the reader looks after unless they hold the every-account permission, and never group in the database | `CrestApps.OrchardCore.Tests.Invoicing.InvoicingReportDataSourceTests.WithoutViewInvoices_NothingIsExposed`, `CrestApps.OrchardCore.Tests.Inventory.InventoryReportDataSourceTests.WithoutViewInventory_NothingIsExposed`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.AccountScopedDataSet_DoesNotCountAnotherAccountsRecordsInTheDatabase` (G5 mitigated) |
| ANA-I4 | Information disclosure | Expense and time-approval data sets show other people's claims and timesheets | They read through the modules' access services (own, team, all); the isolation harness probes them as each side's users | **Mitigated** (G12): `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (the time entries, compliance and expense reports data set probes) |
| ANA-I5 | Information disclosure | A scheduled e-mail sends data the subscriber may no longer see | A subscription runs as who saved it, sends nothing once they may no longer view the report, and no file without the export permission | `CrestApps.OrchardCore.Tests.Modules.Reports.ReportExportPermissionTests.ASubscription_SendsNothing_OnceWhoSavedItMayNoLongerViewTheReport`, `CrestApps.OrchardCore.Tests.Modules.Reports.ReportExportPermissionTests.ASubscription_DoesNotSendTheExport_WhileWhoSavedItLacksTheExportPermission`, `CrestApps.OrchardCore.Tests.Tickets.TicketReportsTests.AReportRunWithoutARequest_AsAScheduledEmailRunsIt_ShowsTheSubscribersTickets` |
| ANA-I6 | Information disclosure | A share link's address is shown to an AI model and leaks | The tool e-mails the link and never returns its address | `CrestApps.OrchardCore.Tests.Modules.Reports.AI.ReportsAIToolTests.SetReportShareLink_Create_EmailsTheLink_AndNeverReturnsItsAddress` |
| ANA-I7 | Information disclosure | The Access Review reaches someone who is not a reviewer, or carries secrets | It needs View Access Review and holds no password hash, token or security stamp | `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.NoIsolationWorldUser_ReadsTheAccessReview_ItNeedsViewAccessReview`, `CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.Reviewer_ReadsEveryUser_WithRolesGrantsAndLastSignIn_AndNoSecret` |
| ANA-I8 | Information disclosure | A reader who sees part of the records reads the whole site's totals from the nightly KPI snapshots | The trend charts and both snapshot data sets need `ViewSiteWideProfessionalServicesTrends`, which no other permission implies | `CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics.ProfessionalServicesKpiSnapshotTests.SnapshotDataSets_NeedTheirPermissionAndTheWholeSites` |
| ANA-T4 | Tampering | A reader dismisses, handles or explains an insight card for everybody, or one whose worst reason they can't see | It needs `ManageProfessionalServicesInsights` and every reason of the card | `CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics.ProfessionalServicesInsightAccessTests.CanManageAsync_APersonWhoOnlyViews_SeesTheCardButMayNotChangeIt`, `CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics.ProfessionalServicesInsightAccessTests.CanManageAsync_AManagerWhoSeesPartOfTheCard_MayNotChangeIt` |
| ANA-D1 | Denial of service | A designed report reads the whole database | Row caps on designed queries; kept reads serve narrower queries | Implemented in `ReportQueryLimits.cs`; `CrestApps.OrchardCore.Tests.Modules.Reports.Designer.ReportSharedReadsTests.ANarrowerQuery_IsServedFromTheKeptRead_ByDefault`. The cap itself has no PSA load test: **open risk** until the load lane (WP16-T04) measures it |
| ANA-E1 | Elevation of privilege | Exporting without the export permission | The export is refused; the page hides its buttons; a subscription with a file cannot be saved | `CrestApps.OrchardCore.Tests.Modules.Reports.ReportExportPermissionTests.TheExport_IsRefused_WithoutTheExportPermission`, `CrestApps.OrchardCore.Tests.Modules.Reports.ReportSubscriptionEditorTests.ApplyAsync_AFileFormatWithoutTheExportPermission_IsRefused` |
| ANA-E2 | Elevation of privilege | A shared report lets a reader see what only the owner may see | By design a shared report runs with its owner's access; the owner decides to share | `CrestApps.OrchardCore.Tests.Modules.Reports.AI.ReportsAIToolTests.RunReport_RunsADesignedReportSharedWithTheCaller_WithItsOwnersAccess`; accepted risk, explained in the Report Builder manual |

## Gaps and follow-ups

- **G5:** closed in PSA lane hardening-2: the agreement and invoice data sets read through the account scope of their access services. Credit notes stay behind View Invoices (every account).
- **ANA-I4 (G12):** closed; the isolation probes for the expense and time-approval data sets run with the harness.
- **G11:** `ProfessionalServices.Analytics` is on this branch; what it keeps as the site is covered by ANA-I8 and ANA-T4.
- **ANA-R1 (G6, G7):** audit public sharing and exports.
