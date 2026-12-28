# Tickets Changes

Change management on tickets. A ticket type that carries the `ChangePart` is a change type; the feature creates one,
**Change**.

- **Life cycle**: Draft → Assessment → Awaiting approval (normal) / Scheduled (standard) / Implementing (emergency) →
  Approved or Rejected → Scheduled → Implementing → Implemented or Backed out → Review → Closed. Each state keeps the
  ticket's status in a matching status category, so lists, service levels and reports read changes as tickets.
- **Risk**: a questionnaire under **Settings > Service Desk** (Change Risk card); each answer adds points
  (`ConditionRule` weights) and the score sets the risk when the change is submitted.
- **CAB approval**: the **Change** approval type of Approvals. A policy of the type is chosen by the change's type and
  risk (its Change Conditions card); a CAB is a team named in a stage with the **Members of the team** rule. The
  decision moves the change. Once a change is submitted its plans, planned window and risk answers are locked: they
  are what was approved. A normal change never moves past Assessment by hand; one left there without a request goes
  **Back to Draft**.
- **Standard changes** are made from standard change templates (**Service Desk > Changes > Standard Changes**) and
  skip approval only with their template's plan as it is. A template needs a second person: **Make template** copies the
  plan of a change its CAB approved, or someone with **Approve changes** who wrote none of the plan ticks **Standard
  change template** on a draft. A template whose plan changes is no longer one. **Emergency changes** are implemented at once and closed only after their approval is decided.
- **Affected configuration items** are the assets the change is linked to (Tickets Assets, link kind `AffectsAsset`).
- **Change calendar** (with Calendars on): a calendar of the **Changes** type with each planned or running change; the
  change's panel warns about other changes in a crossing window on the same assets.
- Link kinds `CausedBy` (inverse `Caused`) and `Implements` (inverse `ImplementedBy`).
- Workflow events Change Submitted, Approved, Rejected, Implemented, Backed Out and State Changed, and the Move Change
  task; the **Changes** data source for reports.

See [Changes](../../CrestApps.Docs/docs/modules/tickets/changes.md) in the Technical Manual and
[Manage Changes](../../CrestApps.Docs/docs/user-manual/service-desk/changes.md) in the User Manual.
