---
sidebar_label: Dispatch
title: Dispatch
description: "Schedule each work order's visit with a technician who has the skills and is free, see everyone's day on the board, and move visits along as the work is done."
technical_manual:
  - modules/dispatch
  - modules/or-tools
---

A visit is one trip to do a work order's job. Dispatch finds who can do it, books them without double-booking, and puts the job on their calendar.

| | |
| --- | --- |
| **Menu** | **Field Service** → **Dispatch board**, Visits; **Settings** → **Dispatch** |
| **Permission** | Dispatch visits, or View visits and the dispatch board to see them; Manage dispatch settings for the settings |
| **Feature** | Dispatch, with Workforce Shift Planning for shifts; SignalR for a board that updates by itself |

<AskYourAdmin />

<YouTube video="field-service-dispatch-board" title="Video of scheduling visits and running the dispatch board" />

## Before you start

<YouTube video="field-service-dispatch-board" title="Video of what to set up before the first visit" start={84} end={145} />

<YouTube video="field-service-administration" title="Video of the sample and the Get Started checklist" start={140} end={197} />

**Get started** on the dispatch board opens a checklist of what to set up, in order, with what is there now. To try field service with a sample team, territories, assets and work order types, run the **Field service sample** under **Tools** → **Recipes**, then publish a schedule for its Field Operations team.

- Technicians are staff members with the **Technician** capability (**Settings** → **Dispatch** → **Dispatch staff with**), in a team with published shifts. Give them a home base, or their team a place, so travel is counted from there.
- On a work order type, under **Who can do it**, choose the skills the job needs (with the lowest level) and the certifications the technician must hold.
- On a territory's page (**Field service** → **Territories**), choose under **Who serves it** the technicians and teams that work there.
- On a work order, place the job on the map: click the map under the address, or drag the pin. Without a pin, the address is placed in the background when a geocoding provider is set.

## Schedule a visit

<YouTube video="field-service-dispatch-board" title="Video of scheduling a visit" start={145} end={231} />

Every new work order gets an unscheduled visit. Work orders made before Dispatch was on get theirs from **Field service** → **Visits**: select **Make their visits**.

<YouTube video="field-service-dispatch-in-the-field" title="Video of the visits list" start={173} end={211} />

1. Open the visit from the work order's **Visits** panel, the visits list or the board.
2. Under **Schedule it**, choose the day and select **Find technicians**. The best technicians are listed with their **Earliest** start, the **Travel** there, a **Score** (hover it to see what it is made of) and **To know**, a warning when there is one. **Ruled out** says why the others can't.
3. Select **Assign** next to one. Or choose who and when yourself under **Or choose who**; the first one chosen leads.

The visit gets an arrival window to tell the customer, the job shows on the technician's calendar, and the work order becomes *Scheduled*. If the technician isn't free then, the page says who or what is in the way.

## The board

<YouTube video="field-service-dispatch-board" title="Video of the dispatch board" start={231} end={292} />

**Field service** → **Dispatch board** shows a day:

- a row for each technician, with their shift in green, time off hatched, their visits colored by status, and a dashed bar for the trip before each;
- the unscheduled visits on the right, most urgent first;
- every visit on the map.

Drag a visit onto a technician's row at the time it should start to schedule or move it. Select **Find technician** on an unscheduled one to see the best choices and assign with a click. Choose another day with the arrows or the date, or go back with **Today**, and a team to see only its technicians; the list next to it chooses which capability the board shows (**Technicians** by default). **Visits** opens the list of visits and **Get started** the checklist. With SignalR on, the board shows **Live** and changes as others work.

## Optimize the day

<YouTube video="field-service-dispatch-board" title="Video of optimizing a day" start={292} end={331} />

On the board, select **Optimize the day**. **Fit in unscheduled** is ticked by default, so waiting visits are placed too; untick it to leave them out. A list of moves comes up, with the day's travel now and with the moves; untick any you don't want and select **Apply the chosen moves**. Pinned visits and visits already started stay where they are. When a waiting visit fits nobody's day, **Find technician** on it says why. With **OR-Tools Dispatch** on, the OR-Tools solver also looks for a better day and the better of the two is proposed; the list says which solver proposed it.

## Crews and equipment

<YouTube video="field-service-dispatch-board" title="Video of assigning a crew with its equipment" start={331} end={373} />

On a work order type, **People needed** sets the crew: a visit is assigned only with that many technicians. With Fleet on, the equipment the type needs (set in a recipe or through the API) is booked on the equipment's calendar when the visit is assigned, so a lift can't be in two places; if none is free, the page says so.

## Customers

<YouTube video="field-service-dispatch-in-the-field" title="Video of what customers get" start={85} end={142} />

Turn on notices in **Settings** → **Dispatch** → **Customer notices**. The work order's contact then gets a text (or an email) when the visit is scheduled or moved, the day before, when the technician is on the way (with a link to follow them), and when it is done or canceled. The link shows the arrival window and, once on the way, when the technician is expected; it stops working when the visit is over. The visit's page lists what the customer was told, and links to the tracking page.

## Ask an assistant

<YouTube video="field-service-ai-work-orders-and-dispatch-agents" title="Video of the Dispatch Agent planning a day" start={213} end={282} />

Tick the **Dispatch agent** on the **Capabilities** tab of an AI profile, and give the dispatchers **Access AI agent - Dispatch Agent**. In the admin chat they can then ask what a day looks like on the board, who can take a visit, to give a visit to a technician at a time, or to propose a better day: the assistant lists the moves and applies only the ones you approve. Setting a visit's status asks you to allow the action first.

## Visits at risk

<YouTube video="field-service-dispatch-in-the-field" title="Video of visits at risk" start={142} end={173} />

A visit not started, or running over, by the minutes set in the settings, one whose technician arrives after the window, or whose technician is off that day, is marked at risk on the board with the reason, and on its page.

A workflow can start when a visit is assigned, changes status or becomes at risk, for example to warn a supervisor: in the workflow editor, the events are in the **Dispatch** group of the **Activities** list.

<YouTube video="field-service-workflows-and-ai" title="Video of the visit events of a workflow" start={157} end={207} />

## Move a visit along

<YouTube video="field-service-dispatch-in-the-field" title="Video of moving a visit along" start={211} end={261} />

On the visit's page, under **Move it along**, choose what happened: dispatched, en route, on site, paused, completed, or incomplete. En route and on site start the work order. An incomplete visit needs a note saying why, and gets a return visit for what is left. Canceling needs a reason too.

**Unschedule** takes a visit off its technicians; **Pin** keeps it where it is, so it isn't moved by mistake.

## The technician's Field page

<YouTube video="field-service-technician-field-page" title="Video of the technician's Field page" />

With **Technician Mobile** on, technicians have a **Field** page in My Work, made for a phone. It shows their visits today and in the next two days (a setting of the site, see [Technician Mobile](../../modules/dispatch.md#technician-mobile)), and keeps working without a connection, such as in a basement: everything they do is kept on the phone and sent once it is back online. The badge at the top says whether everything was sent, or how many changes are waiting. *Sign in to send your changes* means the technician's session ended: their changes stay on the phone, and are sent once they select **Sign in** in the notice at the top and come back to the page. When someone else signed in on the phone meanwhile, the page takes no more changes, and nothing kept on it is sent in the other person's name.

On a visit, technicians:

- tap **On my way** or **Arrived**, **Pause** and **Finish the visit**, whichever the visit's status allows (the page shows only the buttons that can come next), or **Can't finish** with the reason, which the dispatcher sees as *Incomplete*;
- open **Directions** in the phone's maps app, or **Call** or **Text** the contact;
- see the equipment the job is on, with the earlier work orders on it;
- answer the checklists, record the parts they used and where from (their van first, with how many of each part it has free), and add notes;
- take photos, and have the customer sign with a finger;
- ask for a **Follow-up** when the job needs another visit, such as for a part to order: a new work order for the same customer, place and equipment, named in a note on this one.

**Finish the visit** completes the work order too, so it is refused with the reason until the required answers, the signature and the photos are in.

If you give a visit to someone else while its technician is offline, their changes to it aren't kept: when their phone reconnects, they see that the visit was given to someone else, and it leaves their page.

The first time, the page asks whether to share their location while they work, and says that the position is sent every 60 seconds, so that customers get a better arrival time. If they agree, it is sent only while they have a visit under way or still to come that day, never off shift, and shows as a dot on the board's map, with the time, for positions from the last 30 minutes. They can stop at any time, which removes the positions kept so far; positions are removed after 30 days anyway.

The technician needs a user account linked to their staff record, and the permission to use My Work, to open the Field page; the Get Started checklist counts how many are linked.

## KPIs

<YouTube video="field-service-dispatch-in-the-field" title="Video of the field service KPIs" start={261} end={308} />

**Reports** → **Field service** → **KPIs** shows how field service went over a range of days, the last 30 by default: the share of jobs done the first time, arrivals inside the window, completed jobs per technician a day, return visits, time on the road against time on site, work orders answered and resolved in time, the mean time to repair, what a completed work order bills on average, and repeat work: completed work orders whose asset needed another work order soon after. Below them, **Parts used by stock location** shows the parts each van or store gave. Choose the days and, under **Repeat within**, how many days count as soon after (30 by default), then select **Show**. For your own charts and tables, use the **Field service** data source in the Report Builder, which has a row per work order, visit, asset, meter reading or asset serviced.

## Settings

<YouTube video="field-service-dispatch-in-the-field" title="Video of the dispatch settings" start={308} end={358} />

**Settings** → **Dispatch** has three cards. **Visits** sets whether new work orders get a visit, the arrival window, the minutes kept free between visits, how far ahead to look, the time zone, and how late a visit is before it is at risk. **Choosing technicians** sets whether only a territory's technicians are offered, how much each thing counts when they are ranked (a short trip, the soonest start, skill level, the preferred technician and an even workload), and how long the optimizer looks. **Customer notices** turns the notices and the tracking link on, sets the reminder hour, and holds the five texts.
