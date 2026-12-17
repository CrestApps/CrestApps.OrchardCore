---
sidebar_label: Workers and Teams
title: Workers and Teams
description: "Set up the people who work and the teams they belong to, from regions and sites down to teams and crews, so managers see and plan only their own people, and every team gets a calendar of its shifts and time off."
technical_manual:
  - modules/workforce
---

Workforce keeps the people who work and how they are organized. A **worker** is anyone you schedule: an employee, a part-timer, a contractor or a crew member. A worker can have a user account, so they can sign in to see their schedule, or none at all. **Teams** organize workers from the top down, such as a region, a site, a department, a team and a crew. The managers of a team see and plan its workers and the workers of every team under it.

Every team gets a **Workforce calendar** that holds its published shifts and approved time off. You can open it from the team list.

<YouTube video="workforce-workers" title="Video overview of Workforce workers and teams" />

There is no separate list of workers: a worker is a [staff member](../../modules/staff.md), and everyone you schedule is listed under **Staff** → **All staff**. Workforce's **Get started with workforce** page (at `/Admin/workforce/get-started`) walks through the team tree, adding staff members and planning shifts.

| | |
| --- | --- |
| **Menu** | **Staff** → **All staff**, **Staff** → **Capabilities**, Teams, **Workforce** → **Activity codes** |
| **Permission** | Manage workers, Manage workforce teams, Manage activity codes, Manage the whole workforce (the **View workers** and **View sensitive worker details** permissions are listed but nothing needs them; **View sensitive staff data** of Staff shows the date of birth) |
| **Feature** | Workforce (it needs Calendars, Skills and Teams) |

<AskYourAdmin />

## Build the team tree

Teams are kept by the **Teams** feature, so every feature uses the same tree. Open **Content** → **Teams** to add them; see [Teams](./teams.md) for the fields every team has. Workforce adds the **Work site**, **Time clock**, **Shift planning** and **Members** cards to the team editor, and **Staff**, **Add a staff member** and **Calendar** to each team's **Actions** menu. From a team's **Actions** menu, **Add a team under it** starts a team below it.

<YouTube video="teams" title="Video of building the team tree" start={98} end={138} />

### The Workforce card

<YouTube video="workforce-workers" title="Video of the Workforce settings of a team" start={94} end={136} />

| Field | What it does |
| --- | --- |
| **Address** | The team's address, shown from its **Address** card. |
| **Members** | The people who belong to the team, as listed on the **Members** card; people join a team on the **Teams** card of their staff record. |
| **Site coordinates**, **Time clock policy** | Shown when the Time Clock is on, on the **Work site** and **Time clock** cards. Left empty, the site coordinates are found from the team's address. See [Time Clock](./time-clock.md). |
| **Open shifts go to**, **Shift trades** | Shown when Shift Planning is on. See [Team settings](./shift-planning.md#team-settings). |
| **Shifts under approved time off** | Shown when Shift Planning and Time Off are on. |

The team's **Linked role** on the **General** card is the role whose users can read the team's Workforce calendar, as the team's members can.

A team that still has teams under it, or current staff members, can't be deleted. Move them first. Deleting a team keeps its calendar.

## Who can see what

<YouTube video="workforce-workers" title="Video of who can see what and getting started" start={272} end={317} />

- People with **Manage the whole workforce** see every team and every worker.
- Anyone else sees the workers of the teams where they are a **Manager** or a **Scheduler**, and of the teams under those. They can only add workers to those teams.
- On a team's Workforce calendar, its managers and schedulers (and those of the teams above it) can make changes; its members, and the users in its **Linked role**, can read it.

## Add a worker

Workers are staff members: there is one list of the people who work, under **Staff** → **All staff**, and Workforce schedules them. Managers who aren't allowed to see all staff see the staff of the teams they manage there. Choose **Add staff member**, or **Add a staff member** from a team's **Actions** menu, which starts the editor with the team already chosen.

<YouTube video="staff" title="Video of adding a staff member" start={141} end={197} />

Each staff member has a profile (choose their name in the list). Its side menu shows **Overview**, **Teams**, **Skills** (with their certificates, which you add there), **Work** (their shift rules, **Time clock**, **Timesheets** and **Time off**), **Pay** and **Employment history**, each from the module that keeps it. **Edit staff member** opens the editor with the fields below. The cards are **Person**, **Employment**, **Place of work**, **Teams**, **Skills**, **Capabilities** and Workforce's **Workforce shifts**.

**Person**

| Field | What it does |
| --- | --- |
| **Name** | How the worker is shown. |
| **User account** | Optional. The user the worker signs in as. Without one, the worker can still be scheduled but can't sign in to see their schedule. A user can be only one worker. A worker with an account takes its **Name** and **Email** from it, and they can't be changed here. |
| **Job title**, **Work email**, **Work phone** | Contact details. |
| **Employee number** | Optional, but two workers can't share one. |
| **HR or payroll ID** | The worker's id in another system, for exports. |

**Employment**

| Field | What it does |
| --- | --- |
| **Employment** | **Full time**, **Part time**, **Seasonal**, **Temporary**, **Contractor** or **Subcontractor**. |
| **Status** | **Active**, **On leave**, **Suspended** or **Terminated**. Only active workers are scheduled. |
| **Hire date**, **Seniority date**, **Last day worked** | Employment dates. The seniority date, when set, is used instead of the hire date to award open shifts by seniority. |
| **Date of birth** | Only shown to people with **View sensitive staff data**. It is only used for the rules about young workers. |
| **Contracted hours a week** | The hours of the person's contract. |

<YouTube video="staff-employment-pay-and-badges" title="Video of more employment details" start={80} end={115} />

<YouTube video="staff-employment-pay-and-badges" title="Video of leave and leaving" start={115} end={180} />

Setting **Last day worked** terminates the person the day after it.

**Teams**

Each row is one team the worker belongs to, with their **Role** (**Member**, **Lead**, **Scheduler** or **Manager**) and, optionally, the days the membership starts and ends. The first team is the worker's main team. Select **Add Team** to add one, and the trash button to remove one.

<YouTube video="teams" title="Video of members and managers" start={192} end={236} />

**Place of work**

Shown when **Settings** → **Staff** → **Show where each person works** is on, a module such as Dispatch needs it, or the person already has a value.

| Field | What it does |
| --- | --- |
| **Time zone** | The person's time zone, when it isn't their main team's. |
| **Home base** | Where a field worker starts and ends the day. |

**Workforce shifts**

<YouTube video="workforce-workers" title="Video of hours and availability" start={136} end={181} />

| Field | What it does |
| --- | --- |
| **Fewest hours a week**, **Most hours a week**, **Most hours a day** | Limits scheduling takes into account. |
| **Availability** | When the worker can work, one line per day, such as *Monday 09:00-17:00*, *Tuesday 08:00-12:00 preferred, 13:00-17:00* or *Saturday unavailable*. A time can run past midnight, such as *Sunday 22:00-06:00*. Leave it empty when the worker can work any time. |

**Skills**

One line for each enabled skill: choose how well the worker holds it, from **1 - Trainee** to **5 - Expert**, or **Doesn't hold it**. These are the same skills as [Skills and Certifications](./skills-and-certifications.md).

**Certificates**

Certificates are on the **Skills** section of the person's profile. Add one with **Certification**, **Number**, **Issued on**, **Valid until** (leave it empty to work it out from the certification) and **Checked**, then choose **Add**. The certificate also appears in **Content** → **Certificates**.

## From the user editor

<YouTube video="staff" title="Video of linking a user account" start={197} end={241} />

People with an account are managed with their user too. The user editor (**Access control** → **Users** → **Edit**) has a **Staff** card, for anyone who may manage the person. It holds no employment fields:

- For a user who isn't a staff member yet, tick **They work for us** to make them one, with the user's name and email.
- For a staff member, the card says **A staff member** and offers **Open their staff profile** and **Edit employment**, where the employment details live.
- Whenever the user is saved, their staff record takes the user's name and email.

Staff members without an account (such as people who clock in only at a kiosk) stay in the list, and so do the records kept after an account is closed.

## Capabilities

A capability puts a person in a pool, such as **Contact Center agent**, **Technician**, **Cashier**, **Bookable** or **Instructor**: pickers, filters and settings then offer only the people who have it. Tick a person's capabilities on the staff editor. Some are set by themselves: signing in to a queue makes someone an agent, and opening a register makes them a cashier.

**Staff** → **Capabilities** lists them, with a search box. The modules that rely on one add it; you can change its name, description and position, or turn it off, but not delete it. Choose **Add capability** to add your own for your own lists and filters:

| Field | What it does |
| --- | --- |
| **Technical name** | What is stored on staff members and used by filters and settings, such as Inspector: letters, digits, dots, dashes and underscores, starting with a letter. It can't be changed later. |
| **Name** | How it is shown in the editor, filters and pickers. |
| **Description** | Shown under its checkbox in the staff editor. |
| **Position** | Lower comes first in the editor and filters. |
| **Offered** | Untick to stop offering it in the editor, filters, pickers and settings. People who have it keep it. |

A capability is a yes or no. How good someone is at something, from 1 to 5 with certifications, is a skill: see [Skills or capabilities?](./skills-and-certifications.md#skills-or-capabilities).

## Find workers

<YouTube video="staff" title="Video of the staff directory" start={106} end={141} />

**Staff** → **All staff** lists the staff members you can see. Search by name, email, job title or employee number, and filter by team (a team includes the teams under it), status or capability. A badge shows staff members with **No account**.

## Activity codes

<YouTube video="workforce-workers" title="Video of activity codes" start={181} end={230} />

An activity code says what a worker does during part of a shift: work, a break, a meal, a meeting, training and so on. The usual codes are added the first time Workforce is turned on. Open **Workforce** → **Activity codes** to change them or add your own. With the time clock on, each code also has the Time Tracker **stage** its clocked time is kept in.

| Field | What it does |
| --- | --- |
| **Name** | The activity's name. |
| **Short code** | Shown on schedules where there is little room, such as *BRK*. |
| **Kind** | What kind of activity it is. Breaks, meals, meetings, training, coaching, offline work, travel and time off keep a worker from being booked during them. |
| **Color** | The color it is drawn in. |
| **Paid** | Whether the time is paid. |
| **Counts as work** | Whether the time counts toward hours rules, such as the most hours a week. |
| **Counts toward staffing** | Whether the worker counts as available to take work during it. |
| **Enabled** | Untick to stop using a code. |

## Shifts and appointments

When **Scheduling** is on, a staff member whose hours come from **Shifts on a calendar** can use their team's Workforce calendar as a **Shift calendar**; someone on two teams picks both teams' calendars. They can then be booked during their shifts, but not during the breaks, meals, meetings and training inside them.
