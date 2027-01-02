# Approvals

The `CrestApps.OrchardCore.Approvals` feature records approvals for any module: a module registers an approval type
(a pay run, a ticket, a time sheet) and asks for approval of one of its records, a policy chosen by type and amount says
who decides, in what stages and how many must approve each, and every decision is kept with who made it, when and why.

## What it gives other modules

All in `CrestApps.OrchardCore.Approvals.Abstractions`:

- `services.AddApprovalType<THandler>(name, ...)`: an approval type with a display name and a handler derived from
  `ApprovalTypeHandlerBase`, whose hooks fill and check a request (`RequestingAsync`), check a decision
  (`DecidingAsync`), and follow it (`StageApprovedAsync`, `ApprovedAsync`, `RejectedAsync`, `CanceledAsync`) in the
  decision's unit of work. A type keeps its own data on the request with `Put`. It opts into the standard policy
  conditions with `Conditions` (an amount range, a scope listed by `GetScopesAsync`) and checks its own with
  `MatchesAsync`.
- `services.AddApproverRuleProvider<T>()`: a way to name approvers (`IApproverRuleProvider`), beside the built-in
  Permission, Role and Users, Manager and Staff with Staff on, and Team with Teams on. Its value editor in the policy editor is the
  `ApproverRuleValue_Edit__{Kind}` shape alternate.
- `IApprovalService`: `RequestAsync` (with no policy named, `IApprovalPolicyResolver` picks the first enabled policy
  whose types and conditions match), `GetEligibilityAsync`, `DecideAsync`, `CancelAsync` and `GetApproverUserIdsAsync`.
- `IApprovalPolicySimulator`: which policy a submission would use and who each stage would ask today, without asking
  anyone or storing anything (the **Policy Simulation** page).
- `IApprovalDelegationService`: the delegations that hold today, for a delegate or an approver.
- `IApprovalObserver`, registered with `services.AddApprovalObserver<T>()`: told about every change after it is saved.
- Display drivers of `ApprovalRequest` (`DetailAdmin`, `SummaryAdmin`) and `ApprovalPolicy`, to add a type's fields to
  the request page, the rows and the policy editor.
- The source access seam: a request carries its type and access scope, so the module that owns the type decides who
  sees its requests through the View approval requests permission.

## Policies and stages

A policy approves one approval type, chosen in the **Add approval policy** dialog (a policy saved with several types,
or none, is a general policy serving any type), and has an order, optional amount, currency and scope conditions, and up to ten
stages decided one after the other, each with approver rules and the approvals it needs. A policy without stages is one
stage. Two rules are built in, on by default and checked at every stage: the person who asked can't approve, and
nobody decides a request about themselves. One rejection at any stage rejects the request.

A rule can set a minimum of its own (`ApproverRule.MinimumApprovals`): with **Members of the team** and a minimum of
two, two members of the team must approve the stage, whatever the stage's own count.

## Delegations

**Approvals → Delegations** (Manage approval delegations) hands an approver's approvals to a delegate from a first to
a last day (a year at most), for every type or some. The delegate is asked and may decide in the approver's place; the
decision records `OnBehalfOfUserId` and counts as the approver's own, so the approver doesn't decide the stage again.
The two built-in rules apply to both people.

## Who sees what

- **Waiting for me**: the requests whose current stage names the reader, with no Approvals permission needed.
- **My requests**: the reader's own requests, which they may withdraw.
- **All requests**: with View approval requests, what the source access allows.

## Notices and reminders

- The approver's inbox is also Orchard's notification center: the `Approval` and `ApprovalDecided` notification
  types. Each stage's approvers are told; notices are removed when the stage or the request closes.
- Workflows: Approval Requested, Approval Approved and Approval Rejected events (filtered by approval type); Request
  Approval (with type, amount and currency), Approve Request, Reject Request and Get Approval Request tasks.
- With **Settings → Approvals → Send Approve and Reject links** on (the default), the notice that asks an approver to
  decide carries an Approve and a Reject link, signed for that approver with the tenant's data protection keys, used
  once and working for **Links work for (hours)** (72 by default). The link opens `approvals/decision/{token}`, which
  asks to confirm (mail scanners open links), then decides with every rule of the policy. The approver signs in first
  and comes back to the decision: every type this solution registers sets `ApprovalType.RequireSignedInDecision`
  (pay runs, purchase orders, expense reports, estimates, change orders, time approvals, changes, knowledge
  articles), and a request whose type nothing registers, such as one a workflow asks for with a type of its own,
  always needs it. Only a type your module registers without the flag decides from the link alone; leave it out only
  when a forwarded e-mail may decide. A decision made from a link is marked `ApprovalDecision.ByDecisionLink`, and
  the request page shows "from an e-mailed link".
- Delegations: Approval Delegation Created and Approval Delegation Removed events and a Delegate Approvals task.
- The **Automation: remind approvers** recipe adds a workflow with a Timer Event that reminds the approvers every
  morning while a request waits.

## Data

- Recipe steps `ApprovalPolicies`, `ApprovalRequests` (history only) and `ApprovalDelegations`, deployment steps for
  all three, and the `ApprovalsSettings` site settings.
- The **Approvals** data source with the **Approval requests** data set (with the type and stage) and the **Approval
  delegations** data set, for reports and data pipelines.
