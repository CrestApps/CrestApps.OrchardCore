---
sidebar_label: Service catalog
title: Service Catalog
description: "The service catalog on ticket types and categories: per-category approval, a fulfilment template whose child tickets open once approved, an audience by account enforced on submit, and a displayed price."
user_manual: user-manual/service-desk/service-catalog
---

The service catalog is the portal's ticket types and categories (decision D-14): a customer picks a ticket type, then a category. A category (`TicketCategoryPart` on a term of the type's category taxonomy) adds four catalog values, each taken from the nearest category above it when it leaves it empty (`ITicketCategoryService` returns them on `TicketCategory`):

| Value | Use |
| --- | --- |
| `ApprovalSteps`, `ApprovalWaitingStatusId` | Approval before work, with [Ticket Approvals](approvals.md) on: up to three steps, each with approvers and **The requester's manager**. A category with steps is used instead of the ticket type's steps (`TicketApprovalStarter`) |
| `FulfilmentTemplateId` | A [ticket template](templates.md) whose child tickets open under the request once it may go ahead: when the request is approved, or at once when it needs no approval. With Ticket Templates on |
| `AccountIds` | The accounts the category is offered to; empty offers it to every account. Sub-categories inherit it |
| `DisplayedPrice` | Text shown with the category in the portal and the web form, such as "$120 per laptop"; nothing is charged |

They are edited on the category's taxonomy term, in the **Service catalog** section under the routing.

## Audience

The portal lists only the categories offered to the requester's account (`TicketCategory.IsOfferedTo`). The server enforces it again when a request is submitted: `ITicketService.CreateAsync` refuses a ticket from the portal or the web form (`Channel` `Portal` or `WebForm`) whose category has an audience the request's account isn't in, with "This category isn't offered to your account." Agents, the API and workflows may file a ticket under any category.

## Approval and fulfilment

With Ticket Approvals on, a new ticket whose category has approval steps waits for them as a ticket type's approval does ([Approvals](approvals.md)). `ITicketObserver.ApprovalDecidedAsync` is told when the last step approves or a step refuses.

With Ticket Templates on, `TicketFulfilmentObserver` opens the fulfilment template's child tickets (`ITicketTemplateService.CreateChildrenAsync`), each linked to the request as its parent, on the request's desk and for its requester and account:

- when the request is approved;
- when the request is created and doesn't wait for approval (checked once the request's work is committed, so an approval started by another observer is seen).

A refused request opens none. The request is marked once fulfilled (`TicketFulfilment` on the ticket, set under the ticket's lock), so its children open once. An internal note on the request names the children.
