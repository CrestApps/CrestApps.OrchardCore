---
sidebar_label: Approvals
title: Add an approval type
description: "Add an approval type with its handler, approver rules and page fields, and ask for approval from code or a workflow."
user_manual:
  - user-manual/finance/approvals
---

The **Approvals** module records approvals for any module. A module registers an **approval type** (a pay run, a ticket, a time sheet) and asks for approval of one of its records; a **policy** chosen by type and amount says who decides, in what **stages**, and how many must approve each; every decision is kept with who made it, when and why. Payroll's pay run approval is built this way, and a ticket, time sheet, expense or purchase order approval is added the same way, without changing Approvals.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Approvals` | Approvals | none (uses Staff, Notifications and Workflows when they are on) |

Projects: `CrestApps.OrchardCore.Approvals.Abstractions` (models and contracts: reference it from your module's `.Core` or `.Abstractions`), `CrestApps.OrchardCore.Approvals.Core` (store, rules, providers, resolver, inbox), `CrestApps.OrchardCore.Approvals` (the module). Approvals records decisions; reminders and escalations stay in Workflows.

<YouTube video="approvals-deciding-requests" title="Video overview of approvals: asking for an approval, finding what waits for you, reading a request and deciding it, and following your own requests" />

## How a request moves

1. A module calls `IApprovalService.RequestAsync` with an `ApprovalSubmission`: the type (`SubjectKind`), the record's id, an optional amount, currency and access scope, and optionally a policy.
2. The policy is the one named, or the first enabled policy (by `Order`) whose `Types` include the type and whose amount, currency and scope conditions match (`IApprovalPolicyResolver`). No match is an error that says so.
3. The request copies the policy's stages, then the type's handler runs `RequestingAsync`: it fills the title and the subject's page, adds approvers, stores its own data on the request, or refuses.
4. The current stage's approvers are told (the **Approvals to decide** notification). A person a rule of the stage names may decide; the type's handler runs `DecidingAsync` first and may refuse.
5. When a stage has its approvals, the next one starts (`StageApprovedAsync`, and its approvers are told). One rejection at any stage rejects the request (`RejectedAsync`); the last stage's approvals approve it (`ApprovedAsync`). A withdrawn or replaced request calls `CanceledAsync`. The closing hooks run in the decision's unit of work.

Two rules are built in, on by default and checked at every stage: the requester can't approve (`AllowRequesterToApprove`), and a person in the request's `SubjectUserIds` can't decide it (`AllowSubjectToDecide`). A person decides one stage of a request at most, unless the policy has `AllowSamePersonAcrossStages`. Being named by a rule isn't enough: the approver must also pass the type's source access at the Manage level (`ISourceAccess` for the type and the request's `AccessScope`, when the type has one) and the handler's `CanAccessAsync`, so a role rule never lets a clerk of one employer decide another's pay runs.

Decisions are made under a lock per request, on the request as stored (`IApprovalRequestManager.FindCommittedAsync`, not the copy loaded earlier), and the store checks concurrency: two approvers deciding at once never overwrite each other, and the second is told to reload.

## Register a type

In your module's startup, or in its `.Core` service registration:

```csharp
services.AddApprovalType<TicketApprovalTypeHandler>("Ticket", type =>
{
    type.DisplayName = LocalizationSource.Create<TicketApprovalTypeHandler>("Ticket");
    type.Description = LocalizationSource.Create<TicketApprovalTypeHandler>("A ticket that needs a manager's yes before the work starts.");

    // The standard conditions its policies offer: an amount range and currency, and a scope.
    type.Conditions = ApprovalConditions.Amount | ApprovalConditions.Scope;
});
```

The name is stored on requests and policies and never changes. The display name shows on the requests list (with a **Type** filter), on the request page, on the card of the **Add approval policy** dialog (with the description), on workflow events, and in the **Type** column of the **Approval requests** data set. A type whose feature is off keeps its requests and policies; its requests get a handler that does nothing.

## Write the handler

Derive from `ApprovalTypeHandlerBase` and override the hooks the type needs:

| Hook | When | Typical use |
| --- | --- | --- |
| `RequestingAsync(ApprovalRequestingContext)` | Before the request is stored | Fill `Request.Title`, `SubjectUrl`, `SubjectUserIds`, `SubjectStaffMemberId`; `AddApprover(rule)` to every stage; `Request.Put(...)` the type's data; `Refuse(reason)`. |
| `GetSubjectVersionAsync(submission)` | Something is asked without a `SubjectVersion`, such as by the workflow **Request approval** task | Return the record's version when `DecidingAsync` compares versions; a request without one could never be decided. `null` (the default) when the type keeps none. |
| `DecidingAsync(ApprovalDecidingContext)` | Before a decision is recorded, once the person is an approver | `Refuse(reason)` when the record changed since it was asked (compare `Request.SubjectVersion`). |
| `CanAccessAsync(request, user)` | When deciding who may decide, after the type's source access | Refuse a named approver the record isn't theirs to act on. |
| `StageApprovedAsync(request)` | A stage that isn't the last is approved | Move the record to the next step. |
| `ApprovedAsync`, `RejectedAsync`, `CanceledAsync` | The request closes | Move the record on, in the same unit of work. |
| `GetSubjectUrlAsync`, `GetSubjectDisplayAsync` | The request page | Link to and describe the record (defaults: `SubjectUrl`, `Title`). |

```csharp
public sealed class TicketApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly ITicketManager _tickets;

    public TicketApprovalTypeHandler(ITicketManager tickets)
    {
        _tickets = tickets;
    }

    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        if (await _tickets.FindByIdAsync(context.Request.SubjectId, cancellationToken) is not { } ticket || ticket.IsClosed)
        {
            context.Refuse("The ticket is closed.");

            return;
        }

        context.Request.Title ??= $"Ticket {ticket.Number}: {ticket.Subject}";
        context.Request.SubjectUrl ??= $"~/Admin/tickets/{ticket.ItemId}";
        context.Request.SubjectUserIds.Add(ticket.RequesterUserId);
        context.Request.Put(new TicketApprovalData { TeamId = ticket.AssigneeTeamId });
    }

    public override async Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => await _tickets.MarkApprovedAsync(request.SubjectId, cancellationToken);

    public override async Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => await _tickets.MarkRejectedAsync(request.SubjectId, request.Decisions[^1].Note, cancellationToken);
}
```

A request is a catalog item: a type keeps its own data on it with `Put` and reads it with `TryGet`, in handlers, providers and display drivers.

## Name approvers: approver rule providers

A stage's `Approvers` are `ApproverRule`s: a provider's name (`Kind`) and a value. Approvals ships:

| Provider (`Kind`) | Value | Who it names | Registered |
| --- | --- | --- | --- |
| `Permission` | A permission's name | Anyone the authorization service grants it | Always |
| `Role` | A role's name | Anyone in the role | Always |
| `Users` | User ids, comma separated (the user picker) | Those users | Always |
| `Manager` | none | The managers up the chain of `SubjectStaffMemberId` | With Staff on |
| `Staff` | Staff member ids, comma separated | Their users | With Staff on |
| `Team` | A team's id (the team picker) | The team's members with a user on the day asked, with its sub-teams | With Teams on |

Any rule can set `MinimumApprovals` (one to ten): the stage stays open until that many of the people the rule names approved (or delegates for them), whatever its `RequiredApprovals`. The policy editor shows it as **At least this many of them** under each rule.

Add your own with `IApproverRuleProvider` and `services.AddApproverRuleProvider<T>()`. Deciding asks `IsNamedAsync`; notices, **Waiting for me** and the approver count ask `GetUserIdsAsync`. Set `DependsOnRequest` when who it names depends on each request.

```csharp
public sealed class AssigneeTeamApproverRuleProvider : IApproverRuleProvider
{
    private readonly ITeamDirectory _teams;

    public AssigneeTeamApproverRuleProvider(ITeamDirectory teams)
    {
        _teams = teams;
    }

    public string Name => "AssigneeTeam";

    public LocalizationSource DisplayName { get; } = LocalizationSource.Create<AssigneeTeamApproverRuleProvider>("The ticket's assignee team");

    public bool NeedsValue => false;

    public bool DependsOnRequest => true;

    public async Task<bool> IsNamedAsync(ApproverRule rule, ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => (await GetUserIdsAsync(rule, request, cancellationToken)).Contains(user.FindFirstValue(ClaimTypes.NameIdentifier));

    public async Task<IReadOnlyList<string>> GetUserIdsAsync(ApproverRule rule, ApprovalRequest request, CancellationToken cancellationToken = default)
        => request.TryGet<TicketApprovalData>(out var data) ? await _teams.GetMemberUserIdsAsync(data.TeamId, cancellationToken) : [];
}
```

The policy editor lists every provider in each rule row and shows the value editor of the one chosen: the `ApproverRuleValue_Edit` shape (a text box) with the alternate `ApproverRuleValue_Edit__{Kind}`. Add `Views/ApproverRuleValue.Edit-AssigneeTeam.cshtml` for your own; its model's `Editor` (`ApproverRuleValueEditorViewModel`, in Approvals.Abstractions) gives the `FieldName` to post under and the current `Value`. A rule whose provider's feature is off is kept and names nobody.

Rules stored before providers were open held a number (0 Permission, 1 Role, 2 Manager, 3 Staff); `ApproverRuleKindJsonConverter` reads it as the name, so old policies and requests load and decide unchanged.

## Policies

<YouTube video="approvals-policies" title="Video overview of approval policies: the list, adding a policy, stages and approvers, built-in rules and two stages at work" />

An `ApprovalPolicy` (`INamedCatalogManager<ApprovalPolicy>`) has a `Name` modules and workflows ask for, a `Title`, the one `Type` it approves (chosen in the **Add approval policy** dialog and fixed afterwards), `Enabled` (chosen for requests that name none), `Order`, the conditions `MinimumAmount`, `MaximumAmount`, `Currency` and `AccessScope`, `Stages` (each a `Title`, `Approvers` and `RequiredApprovals`, ten at most), the two built-in rules and `DueAfterHours`. A policy without `Stages` is one stage made of its `Approvers` and `RequiredApprovals`, as policies saved before stages; `GetStages()` returns either. A request copies the stages when it is made, so a later change of the policy never changes a request already asked.

Policies saved when a policy served a list of `Types` load with that list's type as `Type` when it held one; with several or none they stay **general** policies that serve any type (`Serves(type)`), show every standard condition, and keep `Types` as it was.

### Conditions

A type opts into the standard conditions with `ApprovalType.Conditions`: `Amount` shows the amount range and currency, `Scope` shows a **Scope** list filled by the handler's `GetScopesAsync` (Payroll's pay run type lists its employers, matched to `ApprovalSubmission.AccessScope`). A condition the type doesn't use is cleared when the policy is saved, so it can't keep choosing the policy unseen.

A condition of the type's own goes in a `DisplayDriver<ApprovalPolicy>` whose `CanHandleModel` accepts only policies of the type, stored on the policy with `Put`, and the handler's `MatchesAsync` checks it: the resolver tries enabled policies by `Order`, keeps those whose type and standard conditions match, and takes the first `MatchesAsync` accepts.

```csharp
public override Task<bool> MatchesAsync(ApprovalPolicy policy, ApprovalSubmission submission, CancellationToken cancellationToken = default)
    => Task.FromResult(!policy.TryGet<TicketPolicyQueue>(out var queue) || string.IsNullOrEmpty(queue.Queue) || queue.Queue == submission.AccessScope);
```

Time sheet example: a policy `TimesheetApproval` for the `Timesheet` type with two stages, **Manager** (`Manager`, 1 approval) then **Payroll** (`Role` Payroll Clerk, 1 approval); and a policy for expenses over 1,000 USD with `Order` 10 and three stages, before the general expense policy with `Order` 50.

## Ask for approval

From code:

```csharp
var result = await approvalService.RequestAsync(new ApprovalSubmission
{
    SubjectKind = "Timesheet",
    SubjectId = timesheet.ItemId,
    SubjectStaffMemberId = timesheet.StaffMemberId,
    SubjectUserIds = [timesheet.UserId],
    SubjectVersion = timesheet.Version,
    Title = $"Time sheet of {timesheet.PersonName}, week {timesheet.Week}",
    Amount = timesheet.Hours,
}, User);

if (!result.Succeeded)
{
    // result.Errors says why: no policy matches, the handler refused, ...
}
```

Name a policy with `Policy` (id or technical name) to use it whatever its conditions, as Payroll does with `PayRunApproval`; a named policy that doesn't serve the type is refused. Asking again while a request is pending returns it; asking with another `SubjectVersion` withdraws it and asks again. Without a `SubjectVersion`, the type's `GetSubjectVersionAsync` gives it.

From a workflow: **Request approval** takes the approval type, an optional policy, the subject's id, scope, title, page, amount and currency (Liquid), and writes `ApprovalRequestId`. The **Approval requested**, **Approval partly approved**, **Approval stage approved**, **Approval approved**, **Approval rejected** and **Approval canceled** events take an optional **Approval type**, so a workflow starts only for its type.

## Add fields with display drivers

The request page renders the request with display type `DetailAdmin`, and the list rows with `SummaryAdmin` and `SummaryAdminGrid`; the policy editor is an editor of `ApprovalPolicy`. Add a `DisplayDriver<ApprovalRequest>` whose `CanHandleModel` accepts only your type to show the ticket's details on the request page:

```csharp
public sealed class TicketApprovalDisplayDriver : DisplayDriver<ApprovalRequest>
{
    public override bool CanHandleModel(ApprovalRequest request)
        => request.SubjectKind == "Ticket";

    public override IDisplayResult Display(ApprovalRequest request, BuildDisplayContext context)
        => context.DisplayType == "DetailAdmin"
            ? View("TicketApproval_DetailAdmin", request).Location("Content:5")
            : null;
}
```

A `DisplayDriver<ApprovalPolicy>` adds fields to the policy editor the same way, stored on the policy with `Put`; check `policy.Type` in `CanHandleModel` so the fields show only on your type's policies. The editor's own shapes are `ApprovalPolicyFields_Edit` (`Content:1`), `ApprovalPolicyConditions_Edit` (`Content:2`, only for types with conditions) and `ApprovalPolicyStages_Edit` (`Content:10`). Each card of the **Add approval policy** dialog is the `ApprovalPolicyType_Link` shape with the alternate `ApprovalPolicyType_Link__{Name}`, so a type can give its card its own look.

## Who sees and decides requests

| Who | Sees | Decides |
| --- | --- | --- |
| A person a rule of the current stage names | **Waiting for me**, and the request page (still, after deciding it) | Yes, with no Approvals permission |
| The requester | **My requests**, and the request page | No (unless the policy allows); may withdraw it |
| `ViewApprovalRequests` | **All requests** of the subject types their source access allows | Only where a rule names them |
| `ManageApprovalRequests` | as View | May withdraw any request their source access allows at the Manage level |

The module that owns a type registers an `ISourceAccess` for it (see [Banking: who sees which disbursements](./banking.md#who-sees-which-disbursements)); approvers need it at the Manage level, and the list, export, data set and workflow tasks use it for people who see requests through the permission. Anyone else gets "not found" for a request, not even that it exists. **Waiting for me** reads the pending requests the person's access allows from the database, a batch at a time (`ApprovalInbox.BatchSize`), and checks each one's current stage, so its count is exact.

## Delegations

An `ApprovalDelegation` (`ICatalogManager<ApprovalDelegation>`, in the Approvals collection with `ApprovalDelegationIndex`) hands `DelegatorUserId`'s approvals to `DelegateUserId` from `StartsOn` to `EndsOn` (calendar days of the site, a year at most), for the `Types` listed or every type. `IApprovalDelegationService.ListForDelegateAsync` and `ListForDelegatorAsync` return the delegations that hold today (`ILocalClock`).

`ApprovalService` uses them when it is built with the service (the registered one is):

- A person no rule names may decide for an approver who handed their approvals to them, when the rules name the approver and the approver could decide (not the requester, not the subject, not decided yet). The decision records `OnBehalfOfUserId` and `OnBehalfOfUserName`, and counts as the approver's own.
- `GetApproverUserIdsAsync` adds the delegates of the approvers left, so notices reach them.

Admin: **Approvals → Delegations** (`ApprovalDelegationsController`, `<admin-list>` rows from `ApprovalDelegationDisplayDriver`). Workflows: Approval Delegation Created and Removed events (input `DelegationId`, `DelegatorUserId`, `DelegatorName`, `DelegateUserId`, `DelegateName`, `StartsOn`, `EndsOn`, `Types`, `Note`) and the Delegate Approvals task (`Done`, `Failed`; output `ApprovalDelegationId`). Data: the `ApprovalDelegations` recipe and deployment steps and the **Approval delegations** data set.

## Policy simulation

`IApprovalPolicySimulator.SimulateAsync(submission, requester)` chooses the policy as `RequestAsync` does and returns each stage's approvers today (delegates marked `OnBehalfOfUserId`), without running the type's handler, asking anyone or storing anything. A stage whose rules depend on the request (`DependsOnRequest`) is named from what the submission says. **Approvals → Policy simulation** (Manage approval policies) is its page.

## Decision links

`ApprovalDecisionLinks` makes the Approve and Reject links of the `Approval` notice: `SignedTokenService` tokens for the purpose `CrestApps.Approvals.DecisionLink` holding the request, the approver, the decision, the stage and a link id, working for `ApprovalsSettings.DecisionLinkHours` (**Settings → Approvals**, 72 by default; `SendDecisionLinks` turns them off). The route `ApprovalsDecisionLink` (`approvals/decision/{token}`) shows a page that asks to confirm; posting it decides through `IApprovalService.DecideAsync` as the approver the link names (the signed-in person must be them), then adds the link id to `ApprovalRequest.UsedDecisionLinks`, so a link decides once. A link of an earlier stage, an altered or expired link, or a closed request is refused. An approval type with `RequireSignedInDecision` sends the approver to sign in first and back to the decision, and shows nothing of the request before that: every type this solution registers sets it (pay runs, purchase orders, expense reports, estimates, change orders, time approvals, changes and knowledge articles). So does a request whose type nothing registers, such as one a workflow's **Request approval** task asks for with a type of its own. A forwarded e-mail is never enough to decide them. Only a type your module registers without `RequireSignedInDecision` decides from the link alone: with nobody signed in, the approver's account is loaded unless it is disabled or locked out. Leave the flag out only when that is what you want. A link that can't decide says why and leads to the request or to the person's approvals; someone the link was not sent to sees nothing of the request. The page posts with an antiforgery token, and a decision made from a link has `ApprovalDecision.ByDecisionLink` set; the request page shows it as "from an e-mailed link".

## AI tools

With the AI feature on, `listApprovalRequests`, `getApprovalRequest` and `decideApprovalRequest` let an AI profile list the requests waiting for the user, read one, and approve or reject it with the rules above; deciding asks the user for approval first. The tools need **Access admin panel** and reach the requests the user may open on their page. Listing all requests also needs **View approval requests**, and someone whose source access leaves out a type names a type they may see. Deciding records the decision as the signed-in user's own, and the approval policy's rules still decide whether that user may decide the request. Approval policies are the read-only `approvalPolicy` record kind. See [Approval tools](../ai/tools.md#approval-tools).

## Reference

<YouTube video="approvals-reminders-and-automation" title="Video overview of approval reminders and automation: the reminder workflow, events and tasks, permissions, audit trail, reports and deployment" />

`IApprovalService`:

| Method | Does |
| --- | --- |
| `RequestAsync(submission, requester)` | Asks under the named or chosen policy; one request at a time per subject (a lock). |
| `GetEligibilityAsync(request, user)` | Whether the person may decide the current stage, and why not. |
| `DecideAsync(request, user, kind, note)` | Approves or rejects; rejecting needs a note. One decision at a time per request, on a fresh read. |
| `CancelAsync(request, reason)` | Withdraws a pending request. |
| `GetApproverUserIdsAsync(request)` | The users who may still decide the current stage, with their delegates, for notices. |

Other extension points: `IApprovalObserver` (`services.AddApprovalObserver<T>()`) after every change (`Requested`, `PartlyApproved`, `StageApproved`, `Approved`, `Rejected`, `Canceled`); `IApprovalTypeCatalog` to list types and get their handlers.

**Notifications.** With `OrchardCore.Notifications` on, the notification center is the approver's inbox: `Approval` (**Approvals to decide**) for each stage's approvers, removed when the stage or the request closes, and `ApprovalDecided` (**Approval decisions**) for the requester.

**Workflows.** Events: Approval Requested, Approval Partly Approved (one approver approved and more are needed), Approval Stage Approved (the next stage starts; `Stage` and `ApproverUserNames` are the new stage's), Approval Approved, Approval Rejected and Approval Canceled (withdrawn; `Note` is the reason) (correlation id is the request id; input `RequestId`, `SubjectKind`, `SubjectId`, `Title`, `PolicyId`, `PolicyTitle`, `Status`, `Change`, `RequesterName`, `ApproverUserNames`, `Decider`, `Note`, `DueUtc`, `Stage`, `Amount`, `Currency`). Tasks: Request Approval, Approve Request and Reject Request (decide as the person the workflow runs for; outcomes `Done`, `NotAllowed`, `NotFound`), Get Approval Request. The **Automation: remind approvers** recipe adds a disabled reminder workflow (a Timer Event and Notify User Task).

**Data.** The **Approval requests** data set (`ApprovalRequests`) has a row per request with its type, stage, policy, status, amount, approvals, requester, deciders and dates; the **Approval delegations** data set (`ApprovalDelegations`, Manage approval delegations) a row per delegation. Recipe and deployment steps `ApprovalPolicies` (with `Types`, `Enabled`, `Order`, the conditions and `Stages`, whose rules may set `MinimumApprovals`), `ApprovalRequests` (history only) and `ApprovalDelegations`; the `ApprovalsSettings` site settings (`SendDecisionLinks`, `DecisionLinkHours`).

| Permission | Allows |
| --- | --- |
| `ManageApprovalPolicies` | Add, edit and delete approval policies, run the policy simulation, and edit **Settings → Approvals**. |
| `ManageApprovalDelegations` | Hand any approver's approvals to a delegate, and see every delegation. |
| `ViewApprovalRequests` | See all the requests the source access allows. Deciding needs a rule that names you, not this permission. |
| `ManageApprovalRequests` | Withdraw anyone's pending request. Implies View. |
