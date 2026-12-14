# ASVS 5.0 L2: Time Tracker, time approvals and Approvals

WP16-T02. Modules: `CrestApps.OrchardCore.TimeTracker` (with its approvals feature), `CrestApps.OrchardCore.Approvals`. Threat model: [time and approvals](../threat-model-time-and-approvals.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Over24h_BlocksSubmit`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.RunningTime_BlocksSubmit` |
| `v5.0.0-2.3.1` Steps in order (submitted time is locked; rejected time reopens) | Proven | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Submit_Locks`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Reject_Unlocks_AndCanBeSubmittedAgain`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeEntryDefaultsTests.ALock_RefusesAddingChangingAndRemovingTimeInItsSpan`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.DecideAsync_OnImportedHistory_IsRefused` |
| `v5.0.0-2.3.3` All or nothing, once (posting approved time) | Proven | `CrestApps.OrchardCore.Psa.IntegrationTests.TimeApprovalTests.Reapprove_NoDuplicates`, `CrestApps.OrchardCore.Psa.IntegrationTests.TimeApprovalTests.ParallelApprovalsAndPostings_EachItemOnce` |
| `v5.0.0-2.3.4` Concurrent decisions | Proven | `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestStoreTests.TwoApproversDecidingAtOnce_FromTheirOwnSessions_NeverOverwriteEachOther`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalReviewFixesTests.TwoApproversAtOnce_BothCount` |
| `v5.0.0-2.3.5` *(L3, met)* High-value actions need another person | Proven: a requester never decides their own request | `CrestApps.OrchardCore.Tests.Approvals.AI.DecideApprovalRequestToolTests.TheRequester_IsRefusedWithTheRulesReason`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.Eligibility_SomeoneNoRuleNames_OrNobodySignedIn_MayNotDecide` |
| `v5.0.0-8.2.1` Function-level access | Proven | `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerAIToolTests.Tool_RefusesACallerWhoIsNotSignedIn`, `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerAIToolTests.Tool_RefusesACallerWithoutThePermission`, `CrestApps.OrchardCore.Tests.Approvals.AI.DecideApprovalRequestToolTests.RefusesACallerWhoIsNotSignedIn_OrWithoutTheAdminPermission`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Cancel_BySomeoneOtherThanTheRequester_WithoutManage_IsForbidden_ButTheRequesterMay` |
| `v5.0.0-8.2.2` Data-level access | Proven | `CrestApps.OrchardCore.Tests.TimeTracker.TimeApprovalTests.Scope_OwnAndReports_InTheDatabase`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestAccessTests.CanSeeAsync_ForAnyoneElse_NeedsThePermissionAndAccessToTheSubject`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestStoreTests.ListPageAsync_ReadsOnlyTheRequestsThePersonMaySee`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.ANamedApproverWhoMayNotActOnTheRecord_IsRefused_AndNotListed` |
| `v5.0.0-8.2.2` Exports and data sets follow the same scope | Proven | `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Export_WritesOnlyTheRequestsAboutSubjectsThePersonMaySee`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalRequestStoreTests.DataSet_ReadsOnlyTheRequestsThePersonMaySee_WithTheirAmounts` |
| `v5.0.0-8.3.1` Unknown and forbidden answer alike | Proven | `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.Decide_ARequestThePersonMayNeitherSeeNorDecide_IsNotFound`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalsAuthorizationTests.ApproveTask_ForARequestTheWorkflowsPersonMayNotSee_IsNotFound` |
| `v5.0.0-9.1.1`, `v5.0.0-9.2.1`, `v5.0.0-9.2.2` Decision links: signed, expiring, one use, for their approver | Proven | `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.DecisionLink_OfSomeoneElse_OrAlteredOrRejectedWithoutNote_Refused`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.DecisionLink_UsedTwice_SecondRefused`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalDelegationAndLinkTests.DecisionLink_Expired_Refused` |
| `v5.0.0-16.2.1` Who changed time and why | Proven | `CrestApps.OrchardCore.Tests.TimeTracker.TimeTrackerTests.AManagerEdit_NeedsAReason_KeepsWhatItWas_TellsObservers_AndOverlapsAreRefused`, `CrestApps.OrchardCore.Tests.Approvals.ApprovalServiceTests.DecideAsync_Reject_NeedsANote_AndRejectsAtOnce` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-2.4.1` the anonymous decision link has no rate limit | Rate-limit group on `approvals/decision/{token}` (gap G9) |
| `v5.0.0-16.3.x` the Approvals Audit Trail events have no test | One test per event (gap G10) |
| `v5.0.0-8.2.2` time-approval data set | Isolation probe `TimeApprovalsDataSetProbe` (gap G12) |
