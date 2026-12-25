---
sidebar_label: Templates
title: Ticket Templates
description: "Ticket Templates: a ticket type with its category, routing, field values, checklist, child tickets, starting status and estimate, opened again from the New Ticket menu, by recurring schedules and by a category's fulfilment."
user_manual: user-manual/service-desk/ticket-templates
---

The **Ticket templates** feature (`CrestApps.OrchardCore.Tickets.Templates`, depends on Tickets) keeps tickets ready to be opened again. A `TicketTemplate` is a service desk settings record (one document per template in the `ServiceDesk` collection, indexed by `TicketTemplateIndex`) with:

| Value | Use |
| --- | --- |
| `TicketType` | The ticket type (a content type with `TicketPart`) the template opens; required. A template opens tickets of this type only |
| `CategoryId`, `DeskId`, `TeamId`, `PriorityId` | Routing; empty values come from the category, the ticket type and the desk, as for any new ticket |
| `Subject`, `Body` | The subject and the first message |
| `FieldValues` | The ticket type's field values as the content item's JSON holds them, such as `{ "Ticket": { "Model": { "Text": "Dell 7440" } } }`, merged into the new item (the `TicketPart` key is ignored). The editor shows the type's own field editors (the parts with fields, without the parts' own editors) under the `TemplateFields` prefix and keeps only the fields' values; changing the template's type clears them |
| `ChecklistItems` | Added to each ticket as an internal note, one open task (`- [ ]`) per item |
| `Children` | `TicketTemplateChild` rows (subject, first message, ticket type, team, assignee, priority, estimate), opened with the ticket on its desk, for its requester and account, each linked to it with the `Parent` link kind |
| `StatusId` | The status the ticket moves to once opened (the default stage), such as *Scheduled* |
| `EstimatedMinutes` | The estimate |

`TicketTemplateHandler` refuses a template whose type isn't a ticket type, a child without a subject, more than 50 child tickets or 100 checklist items, and a negative estimate; the settings record handler requires a unique name.

## Opening a ticket from a template

`ITicketTemplateService` (Tickets.Abstractions) is the one way in:

- `ApplyAsync(template, request, actor)` refuses a request for another ticket type, then fills in what the request leaves empty (subject, message, category, desk, team, priority, estimate; the field values when the request brings no item an editor already filled), creates the ticket through `ITicketService.CreateAsync` (so every rule of a new ticket applies), moves it to the template's status, adds the checklist note and opens the child tickets. It returns the ticket, the children and warnings for what failed after the ticket existed (such as a child a desk refused).
- `CreateChildrenAsync(template, parent, actor)` opens only the children under an existing ticket; a category's fulfilment uses it.
- `ApplyFields(template, ticket)` puts the subject and field values on a new, unsaved item, as the New Ticket page shows them.

**New ticket** → **From a template** on the ticket list opens `Admin/tickets/new-from-template`, which lists the templates of the ticket types the agent's desks take; with no template it shows an empty state that links to **Add ticket template** for those who may manage templates. Choosing one opens `Admin/tickets/new/{type}?templateId={id}`, the type's New Ticket page filled from the template. The form carries the template id, and saving goes through `ApplyAsync`. The template list's row menu also has **New ticket**.

## Pages and permission

**Service desk** → **Templates** (`Admin/tickets/templates`) lists the templates on `<admin-list>` (List and Grid layouts) with **Add ticket template**, **Edit**, **Delete** and **Copy**. The editor has the **General**, **Ticket**, **Fields and checklist** and **Child tickets** cards; child tickets are added and removed with **Add child ticket** and the trash button (the shared `crestapps-repeater`). Every page needs **Manage ticket templates** (`ManageTicketTemplates`, implied by **Manage ticket settings**); New From Template needs the right to reply on a desk, as New Ticket does.

## Workflows, recipes, deployment and data

| Kind | Name |
| --- | --- |
| Workflow events | **Ticket Template Created**, **Ticket Template Updated**, **Ticket Template Deleted** (input `TemplateId`, `Name`, `TicketType`), started after the change commits |
| Workflow task | **Create Ticket From Template** (`CreateTicketFromTemplateTask`): template id, subject, desk, requester (`Kind:Id`) and account, all Liquid; the ticket's id goes to `Workflow.Properties.TicketId` |
| Recipe step | `TicketTemplates` with `Templates`, matched by id (a template whose id isn't a valid id is refused), schema for CrestApps Recipes |
| Deployment step | **Ticket templates** (`TicketTemplatesDeploymentStep`), every template |
| Data set | `TicketTemplates` in the **Tickets** data source (Data Pipelines and the Report Builder), for readers with **Manage ticket templates** |

```json
{
  "name": "TicketTemplates",
  "Templates": [
    {
      "Name": "New starter",
      "TicketType": "Ticket",
      "Subject": "New starter",
      "StatusId": "<a status id>",
      "ChecklistItems": [ "Order the laptop", "Create the accounts" ],
      "Children": [ { "Subject": "Order the laptop", "EstimatedMinutes": 30 } ]
    }
  ]
}
```
