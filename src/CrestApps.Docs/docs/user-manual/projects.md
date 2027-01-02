---
sidebar_label: Projects
title: Plan and deliver projects
description: "Plan fixed-scope work for a customer: projects from templates, tasks and milestones with dependencies, a schedule and Gantt chart, budgets with actuals, baselines, change orders and milestone billing."
technical_manual:
  - modules/projects
---

A project plans fixed-scope work, such as onboarding a customer or a migration, in phases and tasks. The schedule works out when each task can happen, the budget shows what the work costs, and milestones can bill the customer.

| You need | |
| --- | --- |
| **Feature** | Projects; Project Templates for templates; Project Billing to bill milestones |
| **Permission** | **View the projects one manages or is on the team of** or **View all projects** to see projects; **Manage projects** to add and change them; **View project budgets, costs and actuals** to see their money; **Approve change orders**; **Manage project types and templates** |
| **Menu** | **Projects** |

<AskYourAdmin />

## Add a project

1. Go to **Projects** → **All projects**.
2. Select **Add project**, or **Add from template** and a template to start from its phases, tasks, work roles and budget.
3. Enter a **Name**, the **Account** the project is for (leave it empty for an internal project), how it is billed, and, when its time is charged to an agreement, select **Choose an agreement** and search for it by number or name. You can choose only an account and an agreement you may view, and the agreement must be one of the project's account. When Products manages currencies, pick the project's **Currency** from the list.
4. On the **Schedule and team** card, choose the day it **Starts**, the **Working hours** it follows, the **Project manager** and the **Team**.
5. Select **Add phase** for each phase that groups the tasks, and on the **Budget** card **Add budget line** for the hours and amounts by phase and category. The trash button on a row removes it.
6. Select **Save**. The project gets a number, such as PRJ-00001, and starts in **Planning**.

## Tasks, milestones and the schedule

On the project's **Tasks** tab, select **Add task** or **Add milestone**. A task has a duration in working hours, the effort it is estimated to take, an assignee or the work role it needs, and the tasks it depends on, one **Add dependency** each:

- **Starts after it finishes**, **Starts after it starts**, **Finishes after it finishes** or **Finishes after it starts**;
- a **lag** in working hours, or a negative lag to let it overlap.

A milestone takes no time; it marks a point, such as sign-off. Each time a task changes, the schedule is worked out again on the project's working hours. Tasks on the **critical path**, which move the end of the project if they slip, are marked **Critical**. A task can be **pinned** to a start; when its predecessors would have it start later, it keeps its pin and is marked **Pin conflict**. A pin before the project's start, and dependencies that go round in a circle, are refused with a message that names the task. A task with time logged on it can't be deleted; cancel it instead. A project still in planning, or cancelled, can be deleted with its tasks when no time is logged on them.

The **Schedule** tab shows the tasks as a Gantt chart, with critical tasks in red and milestones as diamonds.

To work on a task, move it through **Not started**, **In progress**, **Blocked** and **Completed** from its row's menu (**Mark in progress**, **Mark blocked**, **Mark completed**), or on a board of project tasks (see [Boards](./boards.md)). Select **Log time** to record the time you spent on it; it is charged to the project's agreement and approved with your time. **Log time** is there for the task's assignee, the project's team and its manager while the project is open, when they may track their own time.

## Budget, baselines and change orders

The **Budget** tab compares the budget with the actual cost of the approved time and shows a forecast. When the actuals reach the **Budget alert** share, the **Budget Threshold Reached** workflow event starts once, so a workflow can tell the project manager.

On the **Baselines** tab, select **Capture Baseline** to keep the schedule, effort and budget as they are, and later see which tasks finish later than planned. A project keeps up to 10 baselines.

On the **Change orders** tab, select **Add change order** to describe a change of scope with the hours and amount it adds. Select **Submit for approval** from its menu. When an approval policy covers it, only its approvers decide it, in Approvals: until then its row says so, and nobody can approve or reject it on the project or in the client portal. Withdrawing the request makes it a draft again, so you can change it and submit it again. Closing or cancelling the project makes it a draft too, which can't be submitted any more. Otherwise someone who may approve change orders, or the customer's portal administrator, decides it. You can't approve or reject a change order you wrote, submitted or last changed the hours or amount of. When nobody else may approve it under the policy, it can't be submitted: it stays a draft and a message names the policy, so an administrator can add another approver or, when you are the only approver, someone else can submit it. Once approved, its line is added to the budget. A change order's line shows read-only on the project's **Budget** card; change it with another change order.

## Status, milestone billing and closing

Use **Change status** to move the project from **Planning** to **Active**, **On hold**, **Completed** or **Cancelled**. When a milestone marked **Bill when achieved** is achieved on a fixed-price project, the agreement's milestone that names it becomes billable, and [Agreement Billing](administration/agreement-billing.md) puts it on an invoice of the agreement. If a milestone was completed by mistake, move it back to another status: it isn't achieved any more and isn't invoiced. Once it is on an invoice, correct the invoice instead.

A completed project shows **Close the project**. If tasks are still open, time is not approved, or an achieved milestone is not billed yet, you can close it only with a reason, which is kept with the project. An achieved milestone that wasn't billed is billed again when you try to close; try again a moment later.

## Templates and types

Under **Projects** → **Project templates**, a template holds phases, tasks with the work role each needs (people are chosen on each project), dependencies and a budget, each added with its card's **Add phase**, **Add task** or **Add budget line** button. A task can depend on several others: save the template once its tasks are added, then on the **Dependencies** table select **Add dependency** for each link (the task, the task it depends on, the type and the lag). Under **Projects** → **Project types**, a type names the template its projects start from. When a quote is accepted, its labor section can become a project, from the template with the same name as the section.
