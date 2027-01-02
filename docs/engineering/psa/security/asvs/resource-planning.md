# ASVS 5.0 L2: Resource Planning

WP16-T02. Module: `CrestApps.OrchardCore.ResourcePlanning` (allocations, capacity, the planning board, work item sources). Threat model: [projects and resource planning](../threat-model-projects-and-resource-planning.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.3.2` Limits enforced (capacity) | Proven | `CrestApps.OrchardCore.Tests.ResourcePlanning.AllocationServiceTests.HardOverCapacity_RefusedWithoutPermission` |
| `v5.0.0-2.3.3` Once (idempotent booking) | Proven | `CrestApps.OrchardCore.Tests.ResourcePlanning.AllocationServiceTests.SameIdempotencyKey_BooksOnce` |
| `v5.0.0-8.2.1` Function-level access | Proven | `CrestApps.OrchardCore.Tests.ResourcePlanning.AllocationServiceTests.OutOfScope_Refused` |
| `v5.0.0-8.2.2` Data-level access | Proven | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `AllocationListProbe`, `AllocationsDataSetProbe`) |
| `v5.0.0-8.2.3` Field-level access (work outside the viewer's scope shows as busy) | Proven | `CrestApps.OrchardCore.Tests.ResourcePlanning.WorkItemSourceTests.ProjectTasks_ProjectTheViewerCantSee_MaskedAsBusy`, `CrestApps.OrchardCore.Tests.ResourcePlanning.WorkItemSourceTests.Tickets_PlannedTicketsOfThePeople_MaskedOutsideTheScope`, `CrestApps.OrchardCore.Tests.ResourcePlanning.WorkItemSourceTests.Directory_ReadsEverySource_FillsStaffMembers_AndMasksAgain`, `CrestApps.OrchardCore.Tests.ResourcePlanning.ResourcePlanningBoardTests.Board_MasksTitles` |
| `v5.0.0-5.x`, `v5.0.0-4.x` | N/A: no uploads, no public API | — |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Allocations in the Audit Trail | Proven: booked (with an override's reason), changed (with what changed), released and removed (gap G6) | `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.Allocations_RecordBookingChangeReleaseAndRemoval_WithWhatChanged` |

## Unproven

None.
