---
sidebar_label: Approvals
title: Approvals
description: "Decide what others ask you to approve, such as a pay run or a ticket, from Waiting for me or straight from the e-mail; set up who approves each type of request, in what stages and for which amounts; hand your approvals to someone while you are away; try a policy before you use it; and remind approvers while a request waits."
technical_manual:
  - modules/approvals
---

Some work needs someone else's yes before it goes ahead: a pay run before it pays, a time sheet before it is paid, a large expense before it is reimbursed. The request comes to the people allowed to decide it, sometimes in stages (the manager, then finance); they approve or reject it, and the work moves on.

| | |
| --- | --- |
| **Menu** | **Approvals** → **Requests**, **Approvals** → **Policies**, **Approvals** → **Delegations**, **Approvals** → **Policy simulation**, **Settings** → **Approvals** |
| **Permission** | None to decide what you are asked; View approval requests and Manage approval requests to see others' requests; Manage approval policies; Manage approval delegations |
| **Feature** | Approvals |

<AskYourAdmin />

<YouTube video="approvals-deciding-requests" title="Video overview of approvals: asking for an approval, finding what waits for you, reading a request and deciding it, and following your own requests" />

## Decide a request

<YouTube video="approvals-deciding-requests" title="Video of finding what waits for you, reading a request and approving or rejecting it" start={129} end={219} />

1. Open the notice in your notifications, or open **Approvals** → **Requests**, which opens on **Waiting for me**: the requests waiting for your decision; filter them by **Type**, such as pay runs or tickets.
2. Choose **Open** to see the type, what is asked, by whom, the amount, the stages and the decisions so far. **Open what this is about** shows the record itself.
3. Choose **Approve**, or write why in **Note** and choose **Reject**. A rejection always needs a note: the person who asked sees it.

A request can have stages, such as **Manager** then **Finance**: each stage waits until enough of its approvers approve, then the next stage's approvers are asked. One rejection at any stage rejects the request. You decide one stage of a request at most.

<YouTube video="approvals-policies" title="Video of a pay run that needs two stages and the people who decide them" start={267} end={336} />

You can't decide a request you asked for, or one about yourself (your own pay or time), unless the policy allows it.

You don't need any Approvals permission to decide what a policy asks you to decide, such as your team's time sheets. You do need to be allowed to act on the record itself: for a pay run, to approve pay runs for its employer.

### Decide from the e-mail

When a notice that asks you to decide comes by e-mail, it has an **Approve** and a **Reject** link. Choose one: a page shows what is asked and asks you to confirm (write why for a rejection), then **Approve** or **Reject** decides, with the same rules as the request page. Each link works once, only for you, and for 72 hours unless your administrator changed it; after that, or once the request moved to another stage, open the request instead. Some types of request ask you to sign in first.

## Follow and withdraw your requests

<YouTube video="approvals-deciding-requests" title="Video of following and withdrawing your requests" start={219} end={276} />

**My requests** lists the requests you made, with their status. Open one and choose **Withdraw** to take it back while it waits. People who manage approval requests can withdraw any; people who view approval requests see **All requests**.

## Set who may approve

<YouTube video="approvals-policies" title="Video of adding an approval policy with its conditions, stages, approvers and built-in rules" start={82} end={267} />

1. Open **Approvals** → **Policies** and choose **Add approval policy**. Choose what the policy approves, such as **Pay run**: the form then shows only the fields that type needs. To change a policy, choose **Edit**; what it approves can't change.
2. Give it a **Title**. The **Technical name** is filled from the title as you type (`Pay run approval` gives `PayRunApproval`); change it only when a feature asks for its policy by a particular name (Payroll asks for `PayRunApproval`). The policies list shows each policy by its title.
3. If it is only for some requests, fill in the conditions its type offers, such as an **Amount** range and currency, or a **Scope** such as one employer for pay runs. Policies are tried by **Order**, lowest first; the first enabled one that matches a request is used. Clear **Choose this policy for requests that name none** to use it only when a feature names it.
4. Under **Stage 1**, give the stage a title and choose **Who decides** first: anyone with a permission (pick it by its description, or search for it), anyone in a role, named users, the manager of the person the request is about, named staff members, or the members of a team (features can add more, such as a ticket's team). Choose **Add rule** for more people, and set **Approvals needed**. **At least this many of them** asks for that many of the people one rule names, such as two members of the finance team.
5. Choose **Add stage** for a stage decided after the first, and fill it in the same way. **Remove stage** and the trash button take a stage or a rule away. A stage without rules isn't kept, and a policy has at most 10 stages of 10 rules.
6. Set **Due after (hours)** if requests should be decided within a time, and leave the built-in rules off unless you are a very small team where the same person must ask and approve, or decide more than one stage (**Let one person decide more than one stage**).
7. Choose **Save**. A warning tells you when fewer people can decide a stage today than it needs.

Changing a policy doesn't change requests already made.

A policy saved before policies had one type, and that served several types or every type, shows **General** as what it approves: it still serves any type and shows every condition.

## Hand over your approvals while you are away

1. Open **Approvals** → **Delegations** and choose **Add delegation**.
2. Choose the **Approver** who is away and the **Delegate** who decides in their place.
3. Set the **First day** and **Last day** (a year at most), and choose **Approval types** to hand over only some kinds; choose none for every kind.
4. Choose **Save**.

From the first day, the delegate is asked to decide what the approver would be asked, and the request shows the decision was made on the approver's behalf. The approver can't decide a stage their delegate already decided. After the last day, the delegate is no longer asked. Delete a delegation to end it early; decisions already made stay.

## Try a policy before you use it

Open **Approvals** → **Policy simulation**, choose the **Approval type**, and fill in what a request would have: the **Amount** and **Currency**, the **Scope**, the staff member it is about, or who asks. With Products managing currencies, **Currency** is a list of them. Choose **Run simulation** to see which policy would be used and who each stage would ask today, delegates included. Nothing is asked, sent or stored.

## Settings

**Settings** → **Approvals** turns the **Approve** and **Reject** links of e-mailed notices on or off, and sets how many hours they work.

## Remind approvers

<YouTube video="approvals-reminders-and-automation" title="Video of adding the reminder workflow and how it reminds approvers" start={76} end={161} />

Apply the recipe **Automation: remind approvers** from **Tools** → **Recipes**. It adds a workflow, turned off, that reminds the approvers every weekday at 9 while a request waits. Open **Design** → **Workflows** → **Remind approvers of pending requests** to change the time, then turn it on. A workflow's approval events can be limited to one approval type. Workflows can also start when a request is asked, partly approved, when a stage is approved, when it is approved or rejected, and when it is withdrawn. In the designer, the events are in the **Approvals** group, such as **Approval requested**, **Approval partly approved**, **Approval stage approved** and **Approval rejected**, and the tasks are **Request approval**, **Approve request**, **Reject request** and **Get approval request**.

## Choose how you are told

<YouTube video="approvals-reminders-and-automation" title="Video of the notification preferences for approvals" start={254} end={276} />

Your notification preferences list **Approvals to decide** and **Approval decisions**. Choose for each whether it also comes by email or text message.

## Reports, audit trail and moving requests

With Audit Trail on, every policy that is added, changed or removed is recorded with who did it. The Report Builder has an **Approvals** source with the data set **Approval requests**: a row per request, with its policy, status, who asked, who decided, and the hours it took to decide. A deployment plan has the step **Approval requests**, which exports the requests with their decisions as history, and the other site never decides them again.
