# ASVS 5.0 L2: Projects

WP16-T02. Module: `CrestApps.OrchardCore.Projects` (projects, phases, tasks, boards, templates, scheduling, milestones, the portal page). Threat model: [projects and resource planning](../threat-model-projects-and-resource-planning.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.1` Input checked against business rules | Proven | `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Dependency_ThatMakesACycle_Refused`, `CrestApps.OrchardCore.Tests.Projects.ProjectTemplatesTests.Template_WithACycle_Refused`, `CrestApps.OrchardCore.Tests.Projects.ProjectSchedulerGoldenTests.Cycle_Refused` |
| `v5.0.0-2.3.1` Steps in order | Proven | `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.ChangeStatus_RefusedOffTheLifecycle_AllowedOnIt`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.TaskInClosedProject_Refused`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Phase_CompletedWithAnOpenTask_Refused` |
| `v5.0.0-2.3.1` Steps in order (a change order waits for its approval request) | Proven | `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.PendingRequest_NobodyDecidesOutsideIt`, `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.CanceledRequest_ReturnsItsSubmissionToDraft`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.AChangeOrderWaitingForReview_IsDecidedOnlyByItsApprovers_AndAWithdrawnOneGoesBackToDraft` |
| `v5.0.0-2.3.2` Limits (closing needs approved time and closed tasks) | Proven | `CrestApps.OrchardCore.Tests.Projects.ProjectBillingTests.Close_WithUnapprovedTime_Blocked`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Close_WithOpenTasks_BlockedUnlessAReasonOverrides` |
| `v5.0.0-2.3.3` Once (milestones) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectsWorkflowTests.Milestone_IsInvoicedOnce`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Milestone_AchievedOnce_ObserversToldOnce` |
| `v5.0.0-8.2.1` Function-level access (board moves) | Proven | `CrestApps.OrchardCore.Tests.Projects.ProjectBoardsAndChargingTests.TaskBoard_SomeoneElsesTask_MoveRefused` |
| `v5.0.0-8.2.1` Function-level access (logging time on a task) | Proven | `CrestApps.OrchardCore.Tests.Projects.ProjectTaskTimeAccessTests.OnlyThePeopleOfTheProject_LogTime`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.LoggingTime_IsForThePeopleOfTheProject_InAStageTheyMayChoose` |
| `v5.0.0-8.2.2` Data-level access | Proven | `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Scope_ViewOwn_SeesOnlyProjectsTheyManageOrAreOnTheTeamOf`, `CrestApps.OrchardCore.Tests.Projects.ProjectBoardsAndChargingTests.TaskBoard_Cards_OnlyTheViewersProjects`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `ProjectListProbe`, `ProjectsDataSetProbe`, `PortalProjectsProbe`, `ProjectAgreementReferenceProbe`), `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.AnotherAccountsAgreement_IsRefusedByTheEditorAndTheApi` |
| `v5.0.0-8.2.3` Field-level access (costs and margins never on the portal) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalSectionsTests.PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures` |
| `v5.0.0-15.2.2` Resource-demanding work (scheduling large projects) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectsWorkflowTests.Recalculate_2000Tasks_OnTheDatabase` |
| `v5.0.0-5.x` File handling | Platform (attachments) | [platform.md](platform.md#v5-file-handling-attachments) |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Project changes in the Audit Trail | Proven: added, changed (with the budget), removed, status changes, baselines and change orders (gap G6); capacity overrides are allocation events (see [resource-planning.md](resource-planning.md)) | `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.Projects_RecordAddChangeRemoveAndStatus_WithTheBudget` |

## Unproven

None.
