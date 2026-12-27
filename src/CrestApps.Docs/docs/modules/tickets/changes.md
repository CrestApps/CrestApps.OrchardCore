---
sidebar_label: Changes
title: Changes
description: "The Tickets Changes feature: the Change part and ticket type, the change life cycle, the risk questionnaire, CAB approval policies by type and risk, standard and emergency changes, the change calendar and overlap warnings."
user_manual:
  - user-manual/service-desk/changes
---

| | |
| --- | --- |
| **Feature Name** | Tickets Changes |
| **Feature ID** | `CrestApps.OrchardCore.Tickets.Changes` |
| **Module** | `CrestApps.OrchardCore.Tickets.Changes` |
| **Depends on** | Tickets Assets, Approvals |

A ticket type that carries the `ChangePart` (`Tickets.Abstractions`) is a change type. The feature defines the part and a **Change** ticket type (title, ticket part, change part). Its affected configuration items are the assets it is linked to with `AffectsAsset` ([Tickets and assets](./assets.md)).

## The Change part

`Type` (`Standard`, `Normal`, `Emergency`), `State`, `Risk` (`Low`, `Medium`, `High`, `Critical`) and `RiskScore`, `RiskAnswers` (by question key), `Impact`, `Reason`, `ImplementationPlan`, `BackoutPlan`, `TestPlan`, `PlannedStartUtc`, `PlannedEndUtc`, `ActualStartUtc`, `ActualEndUtc`, `SubmittedUtc`, `CabPolicyId`, `ApprovalRequestId`, `ApprovalOutcome` (`None`, `Pending`, `Approved`, `Rejected`), `ReviewOutcome`, `ReviewNotes`, `IsTemplate`, `TemplateApproval`, `PlanWriterIds`, `TemplateId` and `CalendarEventId`. The editor card edits the type, the plans, the planned window (in the site's time zone, stored in UTC) and the questionnaire's answers while the change is a draft; once it is submitted they are what was approved and are shown read-only (the driver ignores posted values), and a standard change made from a template keeps the template's plans and answers even as a draft. A template's type, plans and answers are edited only with Manage changes ([Standard change templates](#standard-change-templates)).

`ChangeIndex` (a map index of the latest version of each change: desk, number, type, state, risk, planned window, template) backs the change list, the templates, the overlap check and the data source. The ticket index is unchanged.

## Life cycle

`ChangeStateMachine` follows plan M07: Draft → Assessment (submit) → Awaiting approval (normal), Scheduled (standard) or Implementing (emergency); Awaiting approval → Approved or Rejected; Approved → Scheduled (needs the planned window); Scheduled → Implementing; Implementing → Implemented or Backed out; both → Review → Closed; Rejected → Closed. People move a change from its panel (`ticket/{id}/change/move`, Manage changes and edit access to the ticket); the approval moves it out of Awaiting approval. `ChangeStateMachine.CanMoveByHand` decides which moves the panel offers, and `ChangeService` checks it again inside the ticket's lock: from Assessment only a standard change can be scheduled and only an emergency change with its approval request can start, so a normal change never skips its CAB; a change left in Assessment without a request (its submission stopped part way) can go **Back to draft** and be submitted again. A normal or standard change needs its planned start and end to be submitted. Each move sets the ticket's status to the first status of the state's category: Draft New; Awaiting approval and Scheduled On hold; Rejected Solved; Closed Closed; the others Open.

`ChangeService` moves changes. It checks no permission; the caller does.

## Risk

**Settings** → **Service desk**, card **Change risk** (Manage ticket settings): questions (key, text, answers) and points (a question, an answer, the points it adds), each list added to and removed from with **Add question**, **Add points** and the trash button (the shared `crestapps-repeater`), and the scores from which a change is of medium, high or critical risk. Each weight is a `ConditionRule` over the answers by question key; the card edits rules of one answer, and keeps rules of several answers set otherwise. `ChangeRiskCalculator` scores the answers when the change is submitted. Without questions, a default questionnaire applies.

## Approval

The **Change** approval type (`SubjectKind` `Change`). A policy of the type has a **Change conditions** card: the change types and risks it serves (none serves all), stored as `ChangePolicyConditions`; the handler's `MatchesAsync` reads the change's type and risk. A CAB is a team named in a stage with the **Members of the team** rule. The people who decide must be able to view the change's ticket. When every stage approves the change is Approved; when a stage rejects it, Rejected.

- **Standard**: made from a template (`IsTemplate`, type Standard) with **Use template** on **Service desk** → **Changes** → **Standard changes** (`tickets/changes/templates`), which opens a draft of the template's type, desk, plans and answers with `TemplateId`. Submitting it schedules it; no approval is asked, so it is refused when its plans or answers differ from its template's (make it a normal change to change the plan). A standard change without a template, or whose template is gone, is refused.
- **Emergency**: submitting it asks for approval and moves it to Implementing at once; it closes only once the approval is decided.
- A change no policy serves goes back to draft and says why.

### Standard change templates

What is made from a template skips approval, so a plan becomes one only after a second person saw it. The **plan** is the reason, impact, implementation, back-out and test plans and the risk answers; the planned window is not part of it. There are two ways:

- **From an approved change.** **Make template** on the change's panel (`ticket/{id}/change/template`, Manage changes) runs `ChangeService.CreateTemplateAsync`, which copies the plan to a new template; the change goes on as it is. The approval request itself is read: it must be approved, about this change, and about the plan the change has now. The policy's own rules say who may approve, so a policy that lets the requester approve lets one person through here too.
- **From a draft.** The **Standard change template** switch, for someone with Approve changes who wrote none of the plan. For anyone else it is disabled with a hint. Changing the plan in the same save counts as writing it.

`TemplateApproval` keeps the version of the approved plan (`ChangePlan.VersionOf`) with who or which request approved it, and `ChangePlan.IsApprovedTemplate` is what **Use template** and submitting a standard change check. When a template's plan changes, `IsTemplate` turns off and the plan needs approval again; standard changes already made from it can no longer be submitted. Changing only line endings, the window or the ticket's other fields keeps it.

The rule holds however a change is saved. A part handler runs `ChangePlanTracker` on every create and update through the content manager (the page, the contents API, an import, a recipe, a workflow): it records who wrote the plan in `PlanWriterIds`, and keeps a template only with an approval given in this request or one the site already held for the same plan. So an imported template arrives as a draft standard change, unless this site holds the same approved template, and someone approves it here. A plan saved without a signed-in person has an unknown writer (an empty id), and one person can't approve it; submit it as a normal change instead.

## Change calendar

With Calendars on, a calendar of the **Changes** type (managed by code, source `Changes`) holds an event of the free type **Change** for each change that is planned or under way, kept in step after every move and every save. **Service desk** → **Change calendar** opens it, titled **Change calendar** with a breadcrumb back to **Changes** (the calendar type is registered with `WithParentPage`). `ChangeOverlapService` finds the other active changes whose planned window crosses the change's and that affect one of its assets; the change's panel lists them as a warning. Changes are never refused for overlapping.

## Links, workflows and data

- Link kinds `CausedBy` (inverse `Caused`) and `Implements` (inverse `ImplementedBy`).
- Events **Change Submitted**, **Change Approved**, **Change Rejected**, **Change Implemented**, **Change Backed Out** and **Change State Changed** (input `TicketId`, `Number`, `DeskId`, `ChangeType`, `Risk`, `From`, `State`, `ApprovalOutcome`), and the task **Move Change** (ticket id, state; outcomes `Done`, `Refused`).
- The **Changes** data source (Data Pipelines) with one row per change, for the desks whose every ticket the person may view (View changes).
- Changes are tickets: the content steps of recipes and deployment plans carry them with their part.

## Permissions

| Permission | Allows |
| --- | --- |
| `ManageChanges` (Manage changes) | Submit, schedule, start, complete, back out, review and close changes; edit templates and make them of approved changes. |
| `ApproveChanges` (Approve changes) | For policies that name approvers by this permission; make a template of a standard change someone else wrote. |
| `ViewChanges` (View changes) | The change list and the change calendar; each change also needs its ticket's view permission. |
