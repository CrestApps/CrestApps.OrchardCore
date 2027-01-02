# Threat model: time and approvals

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Time Tracker (`CrestApps.OrchardCore.TimeTracker`: punch clock, time entries, stages, AI tools), Time Approvals (`CrestApps.OrchardCore.TimeTracker.Approvals`: submit, approve, lock, post to billing) and the general Approvals engine (`CrestApps.OrchardCore.Approvals`: policies, requests, delegations, decision links, AI tools) with the portal approvals of `CrestApps.OrchardCore.ProfessionalServices.Portal`.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| My Time, time entries, settings | Workers, managers | `src/Modules/CrestApps.OrchardCore.TimeTracker/Controllers/MyTimeController.cs`, `TimeEntriesController.cs`, `TimeSettingsController.cs` |
| Time approvals (submit, recall, approve, reject, post) | Workers and their approvers | `src/Modules/CrestApps.OrchardCore.TimeTracker.Approvals/Controllers/TimeApprovalsController.cs` |
| Time AI tools (clock, list, totals, save, delete) | Staff the tool's declared rule allows: `clockMyTime` and `getMyTimeStatus` `OwnTimePolicy` (a signed-in worker with the permission of the clock that keeps their time), `listTimeEntries` and `getTimeTotals` `ViewTimeEntries`, `saveTimeEntry` and `deleteTimeEntry` `ManageTimeEntries` (see [`tool-access-rules.md`](../../ai/tool-access-rules.md)) | `src/Modules/CrestApps.OrchardCore.TimeTracker/AI/` |
| Approval requests, policies, delegations, simulation | Requesters, approvers, approval administrators | `src/Modules/CrestApps.OrchardCore.Approvals/Controllers/` |
| Decision link `approvals/decision/{token}` (GET shows, POST decides; an anonymous visitor signs in first, unless the approval type a module registers allows the link alone) | The approver from an e-mail | `src/Modules/CrestApps.OrchardCore.Approvals/Controllers/ApprovalDecisionLinkController.cs`, `src/Core/CrestApps.OrchardCore.Approvals.Core/Services/ApprovalDecisionLinks.cs` |
| Approval AI tools (list, get, decide) | Signed-in users the tools' rule, `ApprovalRequestPolicy`, allows: the caller's own requests, a request for who asked for it and who decides it, every request with the permission to view requests and the records they are about; deciding needs someone the approval rules let decide | `src/Modules/CrestApps.OrchardCore.Approvals/AI/` |
| Portal approvals | Account administrators | `src/Modules/CrestApps.OrchardCore.ProfessionalServices.Portal/Controllers/ProfessionalServicesPortalController.cs` |
| Time approval and approval request data sets, exports | Report readers | `src/Modules/CrestApps.OrchardCore.TimeTracker.Approvals/Reports/TimeApprovalReportDataSource.cs`, Approvals data source |
| Workflow tasks that approve | Workflows | Approvals workflow activities |

## Trust boundaries

1. Worker to manager: a worker submits, someone else approves.
2. Approver to subject: an approver must also be allowed to act on the record the request is about.
3. E-mail to the site: decision links travel by e-mail.
4. Approved time to billing: posted once.

## Data stores

Time entries and locks (`TimeTracker`), time approvals (`TimeApprovalIndex`), approval requests, policies and delegations (Approvals catalogs), the Audit Trail (approval events).

## Controls

| Control | Implemented in |
| --- | --- |
| Time approval scope: own time and the time of the people one manages, in SQL | `src/Modules/CrestApps.OrchardCore.TimeTracker.Approvals/Services/TimeApprovalAccessService.cs`, `TimeApprovalScopeFilter` in `src/Core/CrestApps.OrchardCore.TimeTracker.Core/Services/TimeApprovalStore.cs` |
| Locks on submitted and approved spans | Time Tracker core |
| Source access: who may see or decide a request depends on the subject's own access | `src/Core/CrestApps.OrchardCore.Core/SourceAccess/SourceAccessService.cs` |
| Decision links: signed, single use, bound to the approver, a rejection needs a note, disabled or locked-out users refused, POST with antiforgery | `ApprovalDecisionLinks.cs`, `ApprovalDecisionLinkController.cs` |
| Requester cannot approve their own request | Approvals service |
| Audit Trail events for approval decisions | `src/Modules/CrestApps.OrchardCore.Approvals/AuditTrail/ApprovalsAuditTrail.cs` |
| Time Tracker Audit Trail integration | `src/Modules/CrestApps.OrchardCore.TimeTracker/Integrations/` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| TA-S1 | Spoofing | Someone who got a forwarded decision link decides for the approver | The link is bound to its approver; an altered link or a rejection without a note is refused; every registered type (pay runs, purchase orders, expense reports, estimates, change orders, time approvals, changes, knowledge articles) sets `RequireSignedInDecision` and a request of a kind nothing registers needs it too, so the link asks the approver to sign in and shows nothing of the request before that, and the decision records `ByDecisionLink` | `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.DecisionLink_OfSomeoneElse_OrAlteredOrRejectedWithoutNote_Refused`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.RequiresSignIn_KindWithNoRegisteredType_IsTrue`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.ChangesAndKnowledgeArticles_RequireASignedInDecision` |
| TA-S2 | Spoofing | An old decision link is replayed | Links are single use and expire | `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.DecisionLink_UsedTwice_SecondRefused`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.DecisionLink_Expired_Refused` |
| TA-T1 | Tampering | Approved time is changed after submission | Submission locks the span; recall or rejection unlocks it; a lock refuses adding, changing and removing time | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Submit_Locks`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Reject_Unlocks_AndCanBeSubmittedAgain`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeEntryDefaultsTests.ALock_RefusesAddingChangingAndRemovingTimeInItsSpan` |
| TA-T2 | Tampering | Impossible time is submitted (more than 24 hours, a running clock) | Submission is blocked | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Over24h_BlocksSubmit`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.RunningTime_BlocksSubmit` |
| TA-T3 | Tampering | A manager edits a worker's time silently | A manager edit needs a reason, keeps what it was and tells observers | `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerTests.AManagerEdit_NeedsAReason_KeepsWhatItWas_TellsObservers_AndOverlapsAreRefused`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerAIToolTests.SaveTimeEntry_ChangesTheEndWithAReason_AndRefusesWithoutOne` |
| TA-T4 | Tampering | Approved time is posted to billing twice | Posting is once per item, also under concurrency and re-approval | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TimeApprovalTests.Reapprove_NoDuplicates`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TimeApprovalTests.ParallelApprovalsAndPostings_EachItemOnce` |
| TA-T5 | Tampering | Two approvers deciding at once overwrite each other | Decisions from separate sessions both count | `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestStoreTests.TwoApproversDecidingAtOnce_FromTheirOwnSessions_NeverOverwriteEachOther`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalReviewFixesTests.TwoApproversAtOnce_BothCount` |
| TA-T6 | Tampering | Imported history is decided as if it were live | Deciding imported history is refused | `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.DecideAsync_OnImportedHistory_IsRefused` |
| TA-T7 | Tampering | A decision made on an old copy of a period overwrites another decision, such as an approval over a recall | Each command reads the period as it is stored inside its lock and commits before the lock is released; a recall withdraws the request first, so the request's lock orders it with a decision | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalLockedChangesTests.Approve_OnACopyReadBeforeARejection_LeavesTheRejection`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TimeApprovalDecisionTests.DecideInApprovals_AndRecall_AtOnce_LeaveOneResult`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TimeApprovalDecisionTests.ApproveAndRecall_AtOnce_LeaveOneResult` |
| TA-R1 | Repudiation | An approver denies a rejection | A rejection needs a note; decisions are recorded with who and when and written to the Audit Trail | `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.DecideAsync_Reject_NeedsANote_AndRejectsAtOnce`, `CrestApps.OrchardCore.Tests.Approvals.AI.DecideApprovalRequestToolTests.ARejectionWithoutANote_IsRefused_AndNothingIsRecorded` |
| TA-R2 | Repudiation | The Audit Trail misses approval events | `ApprovalsAuditTrail.cs` writes them | **Mitigated** (G10): `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.ApprovalPolicies_RecordAddChangeAndRemove_WithTheirApprovers` |
| TA-I1 | Information disclosure | A user lists other people's time approvals | Scope is own time and the time of the people one manages, applied in SQL | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Scope_OwnAndReports_InTheDatabase` |
| TA-I2 | Information disclosure | An approver sees requests about records they may not see | Seeing a request needs the permission and access to its subject, at the level asked | `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestAccessTests.CanSeeAsync_ForAnyoneElse_NeedsThePermissionAndAccessToTheSubject`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestAccessTests.CanSeeAsync_AsksTheSubjectsAccessAtTheLevelAsked`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestStoreTests.ListPageAsync_ReadsOnlyTheRequestsThePersonMaySee`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestStoreTests.DataSet_ReadsOnlyTheRequestsThePersonMaySee_WithTheirAmounts` |
| TA-I3 | Information disclosure | An export writes requests the person may not see | Exports follow the same subject access | `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Export_WritesOnlyTheRequestsAboutSubjectsThePersonMaySee`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Export_RunWithoutASignedInPerson_WritesOnlyTheRequestsNoSubjectKindRestricts` |
| TA-I4 | Information disclosure | A request that exists is told apart from one that does not | A request the person may neither see nor decide is not found | `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Decide_ARequestThePersonMayNeitherSeeNorDecide_IsNotFound`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.ApproveTask_ForARequestTheWorkflowsPersonMayNotSee_IsNotFound` |
| TA-D1 | Denial of service | The anonymous decision link is hammered | Signed tokens checked before work; the global rate-limit policy | **Open risk** (G9): no endpoint-specific rate limit |
| TA-E1 | Elevation of privilege | A requester approves their own request | The requester may not decide | `CrestApps.OrchardCore.Tests.Approvals.AI.DecideApprovalRequestToolTests.TheRequester_IsRefusedWithTheRulesReason`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.Eligibility_SomeoneNoRuleNames_OrNobodySignedIn_MayNotDecide` |
| TA-E2 | Elevation of privilege | A named approver who may not act on the record decides | Refused and not listed | `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.ANamedApproverWhoMayNotActOnTheRecord_IsRefused_AndNotListed`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.AManagerWithoutApprovalsPermissions_DecidesTheirTeamsRequest_AndGetsNotFoundForOthers` |
| TA-E3 | Elevation of privilege | Someone other than the requester cancels a request | Needs Manage, except the requester | `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Cancel_BySomeoneOtherThanTheRequester_WithoutManage_IsForbidden_ButTheRequesterMay`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestAccessTests.CanWithdrawAsync_ForSomeoneElse_NeedsTheManagePermissionAndManageAccess` |
| TA-E4 | Elevation of privilege | A time AI tool acts for a caller without the permission | Each time and approval tool declares its rule ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)), checked before it runs: `OwnTimePolicy` for the self-service tools, `ViewTimeEntries` or `ManageTimeEntries` for the others, `ApprovalRequestPolicy` for the approval tools, which refuses a visitor. The approval rules still decide who may decide a request (never its requester) | `CrestApps.OrchardCore.Tests.AI.Access.AIToolAccessRuleListTests.EveryTool_SaysWhoMayCallIt`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerToolAccessTests.OwnTimeKeptByTimeTracker_NeedsThePermissionToTrackIt`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerToolAccessTests.APunchOnTheWorkforceClock_NeedsThePermissionsOfTheMyWorkPage`, `CrestApps.OrchardCore.Tests.Approvals.AI.ApprovalsToolAccessTests.ARequest_OpensForWhoAskedForIt_AndWhoDecidesIt`, `CrestApps.OrchardCore.Tests.Approvals.AI.ApprovalsToolAccessTests.AVisitor_IsRefused`, `CrestApps.OrchardCore.Tests.Approvals.AI.DecideApprovalRequestToolTests.TheRequester_IsRefusedWithTheRulesReason` |
| TA-E5 | Elevation of privilege | A portal administrator decides requests of another account | Only their account's requests waiting for them | `CrestApps.OrchardCore.Tests.ProfessionalServices.ProfessionalServicesPortalTests.Administrator_DecidesOnlyTheirAccountsRequestsWaitingForThem` |
| TA-E6 | Elevation of privilege | Someone who may only approve Workforce timesheets decides time that waits for its policy's approvers | A timesheet approval is refused while any submitted period that overlaps it has a pending request; an entry belongs to one approval, so an overlapping approval never takes, bills or opens it again | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalLockedChangesTests.TimesheetApproval_OfAPeriodWithAPendingRequest_LeavesItToItsApprovers`, `CrestApps.OrchardCore.Tests.TimeTracker.TimesheetOverlapTests.TimesheetOfOneWeek_WhileTheTwoWeekPeriodWaits_ApprovesNothing`, `CrestApps.OrchardCore.Tests.TimeTracker.TimesheetOverlapTests.TimesheetOfTwoWeeks_WhileItsSecondWeekWaits_ApprovesNothing`, `CrestApps.OrchardCore.Tests.TimeTracker.TimesheetOverlapTests.TimesheetOfTwoWeeks_AfterItsFirstWeekIsPosted_TakesTheOtherWeekOnly`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.TimeApprovalDecisionTests.TimesheetApproval_LeavesAPendingRequestToItsApprovers` |
| TA-E7 | Elevation of privilege | A person takes their approved time back by recalling a period they saw as submitted | A recall is refused when the period was approved since the caller read it | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalLockedChangesTests.Recall_OfAPeriodSeenAsSubmitted_NeverTakesBackAnApprovalMadeSince` |

## Gaps and follow-ups

- **TA-D1 (G9):** a rate-limit group on `approvals/decision/{token}` with a feature dependency on Rate Limits, like the ticket portal. Approvals is in another lane's area, so it is a follow-up.
- **TA-R2:** a test of the Time Tracker integration's Audit Trail events.
