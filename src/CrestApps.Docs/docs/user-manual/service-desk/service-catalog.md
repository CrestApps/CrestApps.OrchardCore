---
sidebar_label: Service catalog
title: Offer Services in the Catalog
description: "Make a ticket category a catalog item: approval before work, child tickets opened once approved, the accounts it is offered to and a price customers see."
technical_manual:
  - modules/tickets/service-catalog
---

Customers ask for things in the portal by choosing a ticket type, then a category. A category can be a full catalog item, such as **Hardware > New laptop**: someone approves it first, the work is split into child tickets once approved, only some accounts see it, and customers see its price.

| | |
| --- | --- |
| **Menu** | **Content** → **Taxonomies**, then the ticket type's category taxonomy and the category |
| **Permission** | Edit the taxonomy |
| **Feature** | Tickets; **Ticket Approvals** for approval, **Ticket templates** for child tickets |

<AskYourAdmin />

## Make a category a catalog item

1. Open the category in the ticket type's category taxonomy.
2. Under **Service catalog**:
   - add **Approval** steps with **Add step** (a name, approvers and, if you like, **The requester's manager**) and the **Status while waiting**;
   - choose the **Fulfilment template**, whose child tickets open under the request once it is approved (or at once when it needs no approval);
   - choose the **Accounts** the category is offered to, or none for every account;
   - write the **Price customers see**, such as "$120 per laptop".
3. Publish the taxonomy.

A sub-category takes each value it leaves empty from the category above it, so the approval set on **Hardware** applies to **Hardware > New laptop** too.

## What customers and agents see

- In the portal, a customer sees only the categories offered to their account, with the price beside the category's description.
- A request from the portal or the web form in a category not offered to the requester's account is refused.
- A request in a category with approval waits for it, like a ticket type's approval. Once the last step approves, the fulfilment template's child tickets open under it, each linked to it as its parent. A refused request opens none.
- Agents can file a ticket under any category.
