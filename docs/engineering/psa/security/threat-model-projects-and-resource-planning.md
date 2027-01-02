# Threat model: projects and resource planning

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

Projects (`CrestApps.OrchardCore.Projects`: projects, phases, tasks, templates, change orders, budgets, milestone billing, task boards, the portal's projects, the project plan AI suggestion) and Resource Planning (`CrestApps.OrchardCore.ResourcePlanning`: capacity, allocations, work item sources over projects and tickets).

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Projects, tasks, change orders, templates, types (admin) | Project managers, team members, PMO | `src/Modules/CrestApps.OrchardCore.Projects/Controllers/ProjectsController.cs`, `ProjectTasksController.cs`, `ChangeOrdersController.cs`, `ProjectTemplatesController.cs`, `ProjectTypesController.cs`, `ProjectTaskTimeController.cs` |
| Portal projects | Portal users of the project's account | `src/Modules/CrestApps.OrchardCore.Projects/Controllers/ProjectPortalController.cs`, `src/Core/CrestApps.OrchardCore.Projects.Core/Services/ProjectPortalService.cs` |
| Task boards | Team members | Boards with the project board source |
| Project data sets | Report readers | `src/Modules/CrestApps.OrchardCore.Projects/Reports/ProjectsReportDataSource.cs` |
| Project plan AI suggestion | Project managers with estimate rights | `src/Modules/CrestApps.OrchardCore.Projects/AI/Suggestions/` |
| Resource planning board, allocations, capacity profiles | Resource managers, managers | `src/Modules/CrestApps.OrchardCore.ResourcePlanning/Controllers/ResourcePlanningController.cs`, `AllocationsController.cs`, `CapacityProfilesController.cs` |
| Allocation data set | Report readers | Resource Planning data source |
| Workflows (quote converted, milestone reached) | System | Projects workflow activities |

## Trust boundaries

1. Account to account: a project belongs to one account.
2. Staff scope: View Own Projects covers projects one manages or is on the team of; View All Projects covers every project.
3. Cost data: cost rates and margins need their own permission.
4. Resource planning scope: a manager plans the people they manage (staff hierarchy); others' work shows as busy.

## Data stores

Projects catalog (`ProjectsConstants.CollectionName`) with `ProjectIndex`, `ProjectMemberIndex`, `ProjectTaskIndex`, change orders; allocations and capacity profiles (`ResourcePlanningConstants.CollectionName`, `AllocationIndex`).

## Controls

| Control | Implemented in |
| --- | --- |
| Project scope (own by manager or team, all with the permission), applied in SQL | `src/Core/CrestApps.OrchardCore.Projects.Core/Services/DefaultProjectAccessService.cs` |
| Portal projects of the user's account only, without internal figures | `ProjectPortalService.cs` |
| Resource planning scope by staff hierarchy; masked work items outside it | `src/Core/CrestApps.OrchardCore.ResourcePlanning.Core/Services/DefaultResourcePlanningAccessService.cs` |
| Lifecycle rules (status moves, closed projects, cycles, open tasks) | Projects core services |
| A project's account and agreement are ones the person may view, and of one account | `src/Modules/CrestApps.OrchardCore.Projects/Services/ProjectReferenceCheck.cs`, `Agreements/ProjectAgreementHandler.cs` |
| Time on a task only by the people of the project, in a self-service stage | `src/Modules/CrestApps.OrchardCore.Projects/Services/ProjectTimeAccess.cs`, `Controllers/ProjectTaskTimeController.cs` |
| A pending approval request holds a change order's decision everywhere | `src/Core/CrestApps.OrchardCore.Projects.Core/Services/ChangeOrderService.cs`, `ChangeOrders/ChangeOrderApprovals.cs` |
| Allocation idempotency key; hard over-capacity needs a permission | Resource Planning allocation service |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| PRJ-S1 | Spoofing | A portal user opens a project of another account by id | The portal reads the user's account only; the isolation harness probes the portal | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probe `PortalProjectsProbe`), `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalSectionsTests.PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures` |
| PRJ-T1 | Tampering | A project or task moves off its lifecycle (task in a closed project, phase done with open tasks) | Lifecycle rules refuse it | `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.ChangeStatus_RefusedOffTheLifecycle_AllowedOnIt`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.TaskInClosedProject_Refused`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Phase_CompletedWithAnOpenTask_Refused` |
| PRJ-T2 | Tampering | A dependency cycle is saved and breaks scheduling | Cycles are refused in projects and templates | `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Dependency_ThatMakesACycle_Refused`, `CrestApps.OrchardCore.Tests.Projects.ProjectTemplatesTests.Template_WithACycle_Refused`, `CrestApps.OrchardCore.Tests.Projects.ProjectSchedulerGoldenTests.Cycle_Refused` |
| PRJ-T3 | Tampering | A team member moves someone else's task on the board | Refused | `CrestApps.OrchardCore.Tests.Projects.ProjectBoardsAndChargingTests.TaskBoard_SomeoneElsesTask_MoveRefused` |
| PRJ-T4 | Tampering | A milestone is billed twice | Milestones post once | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectsWorkflowTests.Milestone_IsInvoicedOnce`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Milestone_AchievedOnce_ObserversToldOnce` |
| PRJ-T5 | Tampering | A project is closed with unapproved time or open tasks | Closing is blocked unless a reason overrides open tasks | `CrestApps.OrchardCore.Tests.Projects.ProjectBillingTests.Close_WithUnapprovedTime_Blocked`, `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Close_WithOpenTasks_BlockedUnlessAReasonOverrides` |
| PRJ-T6 | Tampering | An allocation is booked twice by a retry | Same idempotency key books once | `CrestApps.OrchardCore.Tests.ResourcePlanning.AllocationServiceTests.SameIdempotencyKey_BooksOnce` |
| PRJ-T7 | Tampering | A project is charged to another account's agreement by its id | The project's handler refuses an agreement of another account, in the editor, the API and the services; time on a project saved with one earlier is not charged to it | `CrestApps.OrchardCore.Tests.Projects.ProjectReferenceTests.Project_IsChargedToAnAgreementOfItsAccount`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.AnotherAccountsAgreement_IsRefusedByTheEditorAndTheApi`, `CrestApps.OrchardCore.Tests.Projects.ProjectBoardsAndChargingTests.ProjectTaskTime_ChargedToProjectAgreement` |
| PRJ-T8 | Tampering | Someone who only views a project logs time on it, or posts a stage kept for managers | The page asks for `TrackOwnTime` and a person of the project, and checks the stage again on the post | `CrestApps.OrchardCore.Tests.Projects.ProjectTaskTimeAccessTests.APostedForm_IsCheckedAgain`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.LoggingTime_IsForThePeopleOfTheProject_InAStageTheyMayChoose` |
| PRJ-T9 | Tampering | A change order is approved after its approval request was withdrawn | The withdrawal returns the change order to draft in the same commit | `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.CanceledRequest_ReturnsItsSubmissionToDraft`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.AChangeOrderWaitingForReview_IsDecidedOnlyByItsApprovers_AndAWithdrawnOneGoesBackToDraft` |
| PRJ-R1 | Repudiation | Who changed a budget, closed a project or overrode capacity is unknown | Projects keep audited fields; closing with open tasks needs a reason. Project and allocation changes are Audit Trail events: the budget with each change, status changes, change orders, and allocations booked (with an override's reason), changed and released | **Mitigated** (G6): `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.Projects_RecordAddChangeRemoveAndStatus_WithTheBudget`, `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.Allocations_RecordBookingChangeReleaseAndRemoval_WithWhatChanged` |
| PRJ-I1 | Information disclosure | A staff user with View Own Projects lists other projects | Scope in SQL to managed and team projects; the isolation harness probes the list and data sets | `CrestApps.OrchardCore.Tests.Projects.ProjectsTests.Scope_ViewOwn_SeesOnlyProjectsTheyManageOrAreOnTheTeamOf`, `CrestApps.OrchardCore.Tests.Projects.ProjectBoardsAndChargingTests.TaskBoard_Cards_OnlyTheViewersProjects` |
| PRJ-I2 | Information disclosure | Portal users see costs or margins | The portal shows no internal figures | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.PortalSectionsTests.PortalSections_ShowTheUsersAccountOnly_AndNoInternalFigures` |
| PRJ-I3 | Information disclosure | The resource plan shows work of people outside the viewer's scope | Work items outside the scope are masked as busy | `CrestApps.OrchardCore.Tests.ResourcePlanning.WorkItemSourceTests.ProjectTasks_ProjectTheViewerCantSee_MaskedAsBusy`, `CrestApps.OrchardCore.Tests.ResourcePlanning.WorkItemSourceTests.Tickets_PlannedTicketsOfThePeople_MaskedOutsideTheScope` |
| PRJ-I4 | Information disclosure | The project plan suggestion reads estimates the user may not see | Without estimate rights nothing is read | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ProjectPlanEvaluationTests.WithoutEstimateRights_NothingIsRead` |
| PRJ-I5 | Information disclosure | A project is pointed at an agreement or account the person can't view, to read its name | A changed reference must be one the person may view; the refusal is the same for a missing one | `CrestApps.OrchardCore.Tests.Projects.ProjectReferenceTests.Refusal_IsTheSameForAHiddenAndAMissingRecord`, `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probe `ProjectAgreementReferenceProbe`) |
| PRJ-D1 | Denial of service | Recalculating a large project schedule stalls the site | The scheduler is linear in tasks; 2,000 tasks recalculate on the database within the budget | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectsWorkflowTests.Recalculate_2000Tasks_OnTheDatabase` |
| PRJ-D2 | Denial of service | A change order is submitted under a policy that leaves nobody to decide it, and waits for good | Refused; it stays a draft and the message names the policy | `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.ChangeOrderNobodyMayDecide_StaysADraft`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.AChangeOrderOnlyItsAuthorCouldApprove_StaysADraft` |
| PRJ-E1 | Elevation of privilege | A manager allocates people outside their scope or over capacity | Out of scope is refused; hard over-capacity needs a permission | `CrestApps.OrchardCore.Tests.ResourcePlanning.AllocationServiceTests.OutOfScope_Refused`, `CrestApps.OrchardCore.Tests.ResourcePlanning.AllocationServiceTests.HardOverCapacity_RefusedWithoutPermission` |
| PRJ-E2 | Elevation of privilege | Someone decides a change order past its approvers, or one whose figures are their own | A pending request refuses the page, the portal and a workflow; the service refuses whoever wrote it, last changed its figures or submitted it, for the page, the portal and Approvals | `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.PendingRequest_NobodyDecidesOutsideIt`, `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.PendingRequest_AWorkflowIsRefused`, `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.ApproveAndReject_RefuseThePersonWhoseFiguresTheseAre`, `CrestApps.OrchardCore.Tests.Projects.ChangeOrderDecisionTests.ThePersonWhoseFiguresTheseAre_IsRefusedByTheApprovalRequestToo`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.TheAuthor_CantDecideTheirOwnChangeOrder_AndSomeoneElseCan`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ProjectReferencesAndDecisionsTests.WhoeverChangedOrSubmittedAChangeOrder_CantApproveItOnThePage` |

## Gaps and follow-ups

- Project memberships now appear in the access review (`CrestApps.OrchardCore.Tests.Users.AccessReviewDataSourceTests.ProjectMemberships_OfEachIsolationWorldUser_AreOfTheirOwnSideOnly`).
