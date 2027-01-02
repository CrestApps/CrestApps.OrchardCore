---
sidebar_label: Work Orders
title: Work Orders
description: "Set up job types, then run work orders: parts and time used, checklists, signature and completion, which invoices the customer."
technical_manual:
  - modules/work-orders
---

A work order is a job done for a customer, such as a repair or an installation. Each one is made from a work order type, which gives it what the job usually needs.

Watch the short video of setting up service levels, checklists and work order types, then follow the steps below.

<YouTube video="field-service-work-orders-setup" title="Narrated video of setting up a service level, a checklist, a work order type and a sub-status" />

| | |
| --- | --- |
| **Menu** | **Field service** → **Work orders**, Work Order Types, Checklists, Sub-Statuses, and Service Agreements (with that feature); **Content** → **Service levels** for the service levels |
| **Permission** | Manage work orders, or View work orders to see them; Manage work order types, checklists and service levels (the role editor's name for the settings permission) for the types, checklists and sub-statuses; Manage service level policies for the service levels |
| **Feature** | Work Orders (it turns on Service Levels and Business Hours); Service Agreements for recurring visits; Inventory for parts, Invoicing (or Transactions) for invoices, Geo for territories, Assets for equipment |

<AskYourAdmin />

## Set up a service level

A service level policy says how fast work orders are responded to and resolved, at each priority. Work order policies are kept with every other policy, such as the ticket policies, in **Content** → **Service levels**.

<YouTube video="field-service-work-orders-setup" title="Video of setting up a service level for work orders" start={95} end={166} />

1. Go to **Content** → **Service levels** and select **Add policy**, then **Add** on **Work orders**.
2. Enter a name and choose in **Counted on** the business hours to count in, or **Around the clock**. See [Business Hours Schedules](../administration/business-hours-schedules.md).
3. Under **Targets**, enter the minutes to respond and to resolve for each priority. The last row, **Any other priority**, covers a priority that has no row of its own. Responding means making it ready, scheduling it or starting it; resolving means completing it.
4. Choose when the warning comes, such as at 80% of a target.
5. In the **Work orders** card, under **Pause in**, tick the statuses the timers stop in, such as *On hold*.
6. Select **Save**.

See [Service Levels](../administration/service-levels.md) for every field.

## Make a checklist

<YouTube video="field-service-work-orders-setup" title="Video of making a checklist with a question that is shown only after an answer" start={166} end={226} />

1. Go to **Field service** → **Checklists** and select **Add checklist**.
2. Enter a name, then a row for each question: its section, the question, the kind of answer, whether it is required, and the choices (one per line), the range and the unit where they apply. An optional **Help** box under each question gives the person answering a hint. The editor shows three empty question rows at a time: save the checklist and open it again for more rows.
3. To ask a question only after a given answer, such as a photo of the damage only when a check fails, choose the earlier question under **Shown when** and type the answer, such as `Fail`. A new question can be chosen there once the checklist is saved.
4. Select **Save**.

A required question must be answered before the work order is completed. A checklist that a work order type uses can't be deleted.

## Add a work order type

<YouTube video="field-service-work-orders-setup" title="Video of adding a work order type" start={226} end={309} />

The editor has the cards **Details**, **Billing**, **Who can do it**, **Bookings** (when Scheduling has appointment types), **Finishing the job**, **Checklists** and **Lines every work order starts with**.

1. Go to **Field service** → **Work order types** and select **Add work order type**.
2. Enter a name, such as *Furnace repair*, the usual duration, how many people it takes and the usual priority, choose its **Color**, and choose its service level.
3. Under **Billing**, choose whether it isn't billed, is billed at a fixed price, or is billed for the time and materials used.
4. Under **Finishing the job**, choose whether the customer must sign and how many photos are needed.
5. Under **Who can do it**, choose the skills the job needs, with the lowest level, and the certifications the technician must hold. Dispatch offers only technicians who have them. This card is hidden until the site has a skill or a certification type.
6. Tick its checklists, and list the lines every work order starts with, such as an hour of labor or a filter. With Inventory on, choose the stock item a part comes from; only a line of the kind **Product** with a stock item counts against stock, not a **Service** or **Labor** line.
7. Select **Save**.

Sub-statuses, under **Field service** → **Sub-statuses**, are finer statuses inside one, such as *Waiting for parts* under *On hold*. A sub-status can stop the service level timers.

<YouTube video="field-service-work-orders-setup" title="Video of adding a sub-status and how the service level, checklist, type and sub-status fit together" start={309} end={354} />

A work order type that work orders use can't be deleted, and neither can a service level policy that a type uses.

## Create a work order

<YouTube video="field-service-work-orders" title="Video of creating a work order" start={88} end={156} />

The form has the cards **Who**, **Where**, **When**, **Assets** and **Lines**, after the **Details** card.

1. Go to **Field service** → **Work orders**, select **Add work order** and choose its type.
2. Enter a summary, such as *No heat upstairs*, and change the priority if you need to. **Details** also has the **Minutes** the job takes and a **Description**.
3. Choose the customer, account or CRM contact it is for (a contact in an account brings the account with it), when those can be picked, then enter the contact with their **Phone** and **Email**, the address and how to get in. A CRM contact chosen with no contact name typed fills in the name. With Geo on, click the map to place the job or drag the pin; without a pin, the address is placed on the map in the background. The place gives the work order its territory.
4. Choose when the visit can be, the assets it is for, and change the lines if this job needs others.
5. Select **Create**. The work order's page opens, with its number and, when the type has a service level with a target for the work order's priority, the times it must be responded to and resolved by; otherwise the **Service level** card says *No targets*.

Search the list by number or summary, and filter it by status, type and priority. It shows the work orders still open at first.

## Work a work order

<YouTube video="field-service-work-orders" title="Video of working a work order from New to Completed" start={156} end={287} />

On a work order's page:

- **Move** it to another status, with a sub-status and a note. Canceling needs a note saying why.
- **Record what was used** on each line: how many, and for a counted part, which location it was taken from, such as the van. The parts come off that location's stock. On a phone, the technician chooses the location in the **Parts used** card of the visit on the Field page. For a serialized part, with serial numbers tracked, pick its **Serial numbers**, one per unit, or leave them empty to use the units received first. The line shows the serial numbers used, the units become the customer's assets and are added to the work order's assets. Parts used aren't put back in stock when a work order is canceled.

<YouTube video="field-service-fleet-and-van-stock" title="Video of choosing the stock location a part comes from, on a visit" start={218} end={279} />

- Answer its **checklists** and select **Save answers**.
- **Record signature** with the name of who signed.
- Add a note in the **Notes and history** card at the bottom of the page: write it in the **Write a note** box and select **Add note**. The history shows every change, newest first.
- Photos aren't added here: technicians add them from the **Field** page of **My work**.

When the work order is in progress, select **Complete**; the button is hidden in every other status. If something is missing, such as a required answer or the signature, the page says what. A billed work order then gets its invoice, linked under **About**. With Invoicing on, it is a numbered invoice with the work order's labor and parts, under **Commerce** → **Invoices**.

To come back for more work, enter what it is for under **Follow-up** and select **Create follow-up**. The new work order is for the same customer, place and assets, and links back to this one.

## From bookings, calls and contacts

<YouTube video="field-service-work-orders-from-bookings-and-agreements" title="Video of work orders made from bookings" start={85} end={129} />

- **Bookings.** On a work order type, under **Bookings**, tick the appointment types whose bookings should make a work order of that type. Each confirmed booking then makes one for the customer who booked, with the technician arriving at the booked time; moving the booking moves the work order, and canceling it cancels the work order. The work order's summary is the appointment type's name, and the booking's note becomes its description. With Dispatch on, those appointment types offer only the times a technician who can do the job is on shift and free, and a time is gone once enough bookings fill it.
- **Calls and messages.** In an Interaction Center subject flow, add the **Create work order** action to a disposition and choose the type. When an agent chooses that disposition, a work order is made for the contact, with the agent's notes, once per activity.
- **Accounts.** An account's page lists its work orders, assets and service agreements on its **Service** tab, with **New work order**, **Add an asset** and **Add agreement** to start one for it.
- **Contacts.** A contact's page lists their work orders. **New work order** starts one for them, with their name filled in.

<YouTube video="field-service-work-orders-from-bookings-and-agreements" title="Video of work orders made from contacts, accounts and calls" start={129} end={187} />

## Recurring visits with a service agreement

A service agreement makes the work orders of a customer's recurring visits, such as a furnace service every six months.

<YouTube video="field-service-work-orders-from-bookings-and-agreements" title="Video of a service agreement that makes a work order for each recurring visit" start={187} end={322} />

1. Go to **Field service** → **Service agreements** (the **Agreements** list) and select **Add agreement**, or select **Add agreement** on the account's page.
2. Enter a name, the account, the days it starts and ends, and the notice you want before the end. If the agreement also covers hours of work, set them under **Entitlements**. A new agreement starts as a draft; the **General** card shows its status, and the buttons of the **Lifecycle** card change it once the agreement is saved: **Activate** for the agreement to make work orders, **Suspend** to stop its visits for a while and **Resume** to start them again.
3. Under **Visits**, add a row for each recurring visit: its name, the work order type, how often it repeats, how many days ahead its work order is made, and, when the visit is for only some of the assets covered, those assets. For anything else, choose **Custom rule** and enter an iCalendar rule, such as `FREQ=MONTHLY;BYDAY=2SU` for the second Sunday of each month.
4. Under **Pricing**, choose whether the visits are included, so their work orders aren't invoiced, or invoiced at a price per visit. A price needs the agreement's **Currency**, on the **General** card.
5. In **Who and where**, enter the customer (when the visits are for a person), contact, address and the assets covered; an empty address means the account's location. Select **Save**, then **Activate** on the **Lifecycle** card.

Select **Next visits and work orders** on the **Visits** panel to see the next visits of each schedule and the work orders made so far. Work orders are made each hour; select **Make due work orders now** to make them at once. Each visit gets one work order, for its whole day. The billable labor of the work orders done under the agreement counts against its covered hours. An agreement past its end date becomes expired; a workflow can start when one comes within its notice, such as to offer a renewal.

## Ask an assistant

<YouTube video="field-service-ai-work-orders-and-dispatch-agents" title="Video of asking the Work Orders Agent in the admin chat" start={141} end={213} />

With **Orchard Core AI Agent** and the AI Chat Admin Widget on, an administrator can ask the chat button at the corner of any admin page instead of using the screens. The assistant only knows the work orders when its AI profile has the **Work orders agent** ticked on the **Capabilities** tab, and each person needs the permission **Access AI agent - Work Orders Agent**. The agent's tools also need the person's own permissions: **View work orders** to ask about work orders, and **Manage work orders** to change them.

Ask it which work orders are open, to create one (give the type, the contact, the address and the problem), to put one on hold with a sub-status and a note, or to record a reading of a meter. Ask it to complete a work order and it shows an **Allow this action?** card first: click **Allow** to go on. To set up types, checklists, sub-statuses and service agreements the same way, tick the **Field service setup agent** as well.

<YouTube video="field-service-ai-setup-agent" title="Video of setting up work orders by chat with the Field Service Setup Agent" start={154} end={292} />

## Automate it with workflows

<YouTube video="field-service-workflows-and-ai" title="Video of the work order events of a workflow" start={80} end={157} />

Workflows can start when a work order is created, changes status, nears or misses a service level target, or is completed, and when a service agreement nears its end. In the workflow editor, find the events in the **Work orders** group of the **Activities** list, click the one you want, choose the work order types it reacts to if you like, then click its **Done** outcome to add a task, such as a **Notify** that thanks the customer, and **Publish** the workflow.

## Service levels on the page

The **Service level** card shows when the work order must be responded to and resolved by: *Due soon* after the warning, *Late* once missed, and *Met* or *Missed* when done. While the clock is stopped, it says since when. In the list, a work order's badges say when it must be resolved (*Resolve by ...*) and, when the target is missed, *Past its resolution target*. Workflows can start when a warning comes or a target is missed.

<YouTube video="field-service-work-orders" title="Video of the service level on a work order" start={287} end={352} />
