---
sidebar_label: Teams
title: Teams
description: "Build the team tree of your organization, from regions and sites down to teams and crews, once for the whole site, so Workforce and the other features that organize people use the same teams."
technical_manual:
  - modules/teams
---

Teams describe how your organization is built: a region, a site, a department, a team and a crew. You build the tree once, and every feature that organizes people uses the same teams. Workforce, for example, schedules the staff members of each team and gives each team a calendar.

<YouTube video="teams" title="Video overview of Teams" />

| | |
| --- | --- |
| **Menu** | **Content** → **Teams** |
| **Permission** | Manage teams (Manage workforce teams gives it too when Workforce is on) |
| **Feature** | Teams (Workforce turns it on) |

<AskYourAdmin />

## Build the team tree

<YouTube video="teams" title="Video of building the team tree" start={98} end={138} />

1. Open **Content** → **Teams** and choose **Add Team**.
2. Start at the top, such as your organization or a region, and choose **Save**.
3. Add the teams under it. From a team's **Actions** menu, **Add a Team Under It** starts a new team with that team in **Part of**.

**Team**

| Field | What it does |
| --- | --- |
| **Name** | The team's name. |
| **Kind** | **Organization**, **Region**, **Site**, **Department**, **Team** or **Crew**. A crew is a team sent out as one unit for field work. |
| **Part of** | The team it belongs to, or **Nothing (top level)**. A team can't be placed under itself or under one of its own teams. The managers of a team also manage the teams under it. |
| **Description** | What the team does, shown under its name in the list. |
| **Time zone** | Where the team works. Its days start and end at midnight in this time zone. Leave it on **The site's time zone** to use the site's. |
| **Linked role** | Optional, on the **General** card. Users in this role are treated as part of the team, for example to read its Workforce calendar. |
| **In use** | Untick to stop using a team without deleting it. |

The fields sit on cards: **General** (name, kind, part of, description, time zone, linked role and in use) and, with Addresses on, **Address**. The time zone list shows each zone with its offset (such as `(GMT-05) America/New_York (-05:00)`), and the badge in the team list shows the stored zone name.

With Addresses on, the **Address** card holds where the team works, such as a site's street address, laid out for its country. It is optional; an address you start has to be complete for its country. Workforce starts a site's time clock geofence from it and Payroll reads a work site's tax jurisdictions from it.

Other features add their own cards to the team editor. With Workforce on, the team editor gains the **Work Site**, **Time Clock**, **Shift Planning** (with Shift Planning on) and **Members** cards, and each team gets a calendar; see [Workers and Teams](./workers-and-teams.md#the-workforce-card).

## Add people to a team

People join a team from their own staff record, not from the team. Open **Staff** → **All Staff**, edit the person and find the **Teams** card. Select **Add Team** for each team, and choose the **Team** and a **Role** (**Member**, **Lead**, **Scheduler** or **Manager**). The first row is the person's main team. **From** and **Until** are optional dates for when the membership starts and ends, so a move can be entered ahead of time. Select the trash button to take the person out of a team. The managers and schedulers of a team manage its members, and those of the teams under it, and the team filter of the staff list shows a team together with the teams under it.

## Find a team

<YouTube video="teams" title="Video of finding, turning off and deleting a team" start={236} end={264} />

The list shows each team followed by the teams under it, with badges for its kind, the team it is part of, its time zone, and **Not in use** when it is turned off. Type part of a name in the search box and choose the search button to find a team.

## Delete a team

Open the team's **Actions** menu and choose **Delete**. A team that still has teams under it can't be deleted; move or delete them first. A feature can keep a team it still uses: Workforce keeps a team that still has staff members. The message says why. Deleting a team keeps its Workforce calendar.
