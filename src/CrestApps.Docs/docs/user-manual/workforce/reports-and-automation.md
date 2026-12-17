---
sidebar_label: Reports and Automation
title: Workforce Reports and Automation
description: "Get started with Workforce, load the sample, build reports from punches, timesheets, attendance, time off and predictability pay, start workflows from Workforce events, ask the AI assistant who is working or for your schedule, and move settings between sites."
technical_manual:
  - modules/workforce
---

This page covers what helps you set up Workforce and use what it records: the **Get started** checklist and the sample, reports, workflows, the AI assistant, and moving settings between sites.

| | |
| --- | --- |
| **Menu** | The **Get started with workforce** page; Reports; Workflows; **Tools** → **Recipes**; **Tools** → **Deployments** → **Plans** |
| **Permission** | Manage workforce teams for Get Started; the permission of each data set for reports |
| **Feature** | Workforce, and Reports, Workflows, AI or Workforce API for each part |

<AskYourAdmin />

<YouTube video="workforce-reports-and-automation" title="Video overview of Workforce reports and automation" />

## Get started

<YouTube video="workforce-reports-and-automation" title="Video of the Get Started checklist and the Workforce sample" start={100} end={155} />

Open the **Get started with workforce** page at `/Admin/workforce/get-started`; no menu item links to it. The page lists the steps of setting up Workforce in order: the team tree, workers, shift planning, time off, labor rules, the time clock and My Work. Each step shows what is there now, is marked **Done** once it is set up, and has a button to its page. A step whose feature is off says so, with a link to the features.

To try Workforce with sample data, run **Workforce sample** under **Tools** → **Recipes**. It adds a region with a clinic and two teams, six workers, early and late shift templates, vacation and sick time, an example rule set, and a time clock with pay periods every two weeks. Link the sample workers to user accounts under **Staff** → **All staff** to try My Work as them.

:::warning[The sample rule set is an example]
The sample's labor rules show how rule sets work. Check the rules and numbers that apply where your teams work before you use them.
:::

## Reports

<YouTube video="workforce-reports-and-automation" title="Video of a Workforce report in the Report Builder" start={155} end={206} />

With **Report builder** on, the report builder has a **Workforce** data source. Each data set lists only the teams the reader manages, or all of them with **Manage the whole workforce**, and shows each row's worker and team by name.

| Data set | One row per | Needs |
| --- | --- | --- |
| **Workers** | Worker: main team, employment, status, contracted hours, when hired and when they left | View workers |
| **Schedule changes** | Change to a published schedule: added, moved, reassigned, swapped or removed, for whom, how many hours before the shift, whether the worker asked, and why | Plan team schedules, with Shift Planning |
| **Punches** | Punch: when, what, from where, at the site or not, corrected or removed | Approve timesheets, with the Time Clock |
| **Timesheet lines** | Line of a timesheet: day, pay code, hours, where they came from, and the timesheet's period and status | Approve timesheets, with the Time Clock |
| **Attendance exceptions** | Exception: kind, day, minutes, points and status | Approve timesheets, with the Time Clock |
| **Time-off requests** | Request: dates, amount, status, when asked for and decided | Approve time off, with Time Off |
| **Predictability pay** | Entry: the change, the notice, the premium and its status | Approve predictability pay, with Labor Rules |

The main fields of the data sets are: **Punches**: Punch, When, From, At the site, Corrects a punch, Removes a punch and Reason; **Timesheet lines**: Day, Pay code ID, Hours, From, Period start and Status; **Attendance exceptions**: Exception, Day, Minutes, Points, Status and Raised; **Predictability pay**: Change, Shift start, Notice (hours), Premium (hours), Status and Recorded. Pay code ID shows the id of the code, not its name.

<YouTube video="workforce-time-and-attendance-reports" title="Video of the Punches, Timesheet lines, Attendance exceptions and Predictability pay data sets" />

For example, a report of **Timesheet lines** with **Team** and the sum of **Hours** shows the hours each team worked in a pay period; filter it on **Status** to keep approved or locked timesheets, and one of **Schedule changes** grouped by team, counting those the worker didn't ask for, shows how often each team's schedule changes after it is published.

## Workflows

<YouTube video="workforce-reports-and-automation" title="Video of starting a workflow from a Workforce event" start={206} end={282} />

With **Workflows** on, workflows can start from Workforce events, in the **Workforce** group of the activities:

| Event | Starts when |
| --- | --- |
| **Time off requested**, **Approved**, **Declined**, **Canceled** | Time off is asked for, approved (by a manager, an allotment or the waitlist), declined, or canceled or withdrawn |
| **Schedule published** | A team's schedule is published |
| **Punched in**, **Punched out** | A worker clocks in or out |
| **Attendance exception raised** | A late start, missed punch, no-show or other exception is raised |
| **Attendance points threshold reached** | A worker's points reach their policy's threshold |
| **Timesheet submitted**, **Timesheet approved** | A timesheet is submitted or approved |
| **Shift assigned**, **Shift changed**, **Shift removed** | A shift is added to the published schedule for a worker; moved, given to someone else, swapped or its breaks changed; or taken off, however the change was made |
| **Time off waitlist promoted** | A waitlisted time-off request gets a place because another was canceled |
| **Open shift posted** | A shift with nobody is offered to the team; when someone gets it, **Shift assigned** follows |

Each event can be limited to some teams; a parent team doesn't include its sub-teams here, unlike most team settings of Workforce. The workflow's input has the worker and team, and the ids of what happened, so later activities can look it up. For example, an **Attendance exception raised** workflow can email a team's manager about each no-show.

## The AI assistant

<YouTube video="workforce-reports-and-automation" title="Video of the Workforce tools of an AI profile" start={282} end={347} />

With **AI** and **Orchard Core AI Agent** on, these tools can be chosen for an AI profile, under **Workforce** on its **Capabilities** tab. They don't check the person's permissions and aren't limited to the teams the person manages, so anyone who can chat with the profile can use them across every team. Add them only to profiles your managers and workers use. The tools about the person's own schedule and time off answer that nobody is signed in when a visitor uses them:

| Tool | Ask it |
| --- | --- |
| **Who is working** | "Who's working at the front desk right now?" Lists who is on shift, and whether they are clocked in. |
| **My schedule** | "When am I working next week?" |
| **My time-off balance** | "How much vacation do I have?" |
| **Request time off** | "Book me Friday off as vacation." The request follows the same rules and approvals as one made in My Work. |
| **Find cover** | "Who can cover Sam's shift on Tuesday?" Lists colleagues in the same team who can take it, and why the others can't. It doesn't change the schedule. |
| **Explain schedule problems** | "What's wrong with next week's front desk schedule?" Lists the labor rule problems of the draft. |

The tools and agents register only while **Orchard Core AI Agent** is on, and Workforce has many more tools than these six, for time off, timesheets, attendance, open shifts, shift schedules and labor rules: see [Workforce tools](../../ai/tools.md). Instead of choosing tools one by one, tick an agent under **Agents**. The **Workforce scheduling agent** plans, publishes and changes shifts, finds cover and handles open shifts. The **Workforce requests agent** decides time-off requests, reads and adjusts balances and policies, and handles shift trades. The **Time and attendance agent** works with timesheets, punches, attendance exceptions and a worker's time clock setup, and the **My work agent** answers a worker about their own shifts, time off, open shifts and clock. Each asks you to **Allow** an action that changes something, such as publishing a schedule or approving a request. A tool that a ticked agent already has is hidden from the list of tools. Who may use an agent is set with the permission **Access AI agent** followed by its name, in the role editor.

Here is how an assistant is given the My Work Agent, and what a worker asks it:

<YouTube video="workforce-my-work-agent" title="Video of giving an assistant the My Work Agent" start={92} end={132} />

<YouTube video="workforce-my-work-agent" title="Video of a worker asking about shifts and time off in the chat" start={132} end={183} />

Here is how an assistant is given the Workforce Scheduling Agent:

<YouTube video="workforce-scheduling-agent" title="Video of giving an assistant the Workforce Scheduling Agent" start={86} end={117} />

See [Ask an assistant](./shift-planning.md#ask-an-assistant) for what the Workforce Scheduling Agent does and [Ask an assistant](./time-off.md#ask-an-assistant) for the Workforce Requests Agent:

<YouTube video="workforce-scheduling-agent" title="Video overview of the Workforce Scheduling Agent: planning and publishing shifts from the chat" />

<YouTube video="workforce-requests-agent" title="Video overview of the Workforce Requests Agent: time off and shift trades from the chat" />

See [Ask an assistant](./time-clock.md#ask-an-assistant) for the Time and Attendance Agent and [Ask the assistant](./my-work-portal.md#ask-the-assistant) for the My Work Agent.

## Moving settings between sites

<YouTube video="workforce-reports-and-automation" title="Video of moving Workforce settings between sites" start={347} end={394} />

Under **Tools** → **Deployments** → **Plans**, add the **Workforce settings** step to export shift templates, rotations and coverage requirements, time-off types, policies, allotments and blackout dates, the time clock's pay periods, pay codes, policies, kiosks and payroll CSV columns, and the labor rule sets, for the features that are on. Teams, activities, templates, skills and types are written by name, so they match the teams of the site you import into. Kiosk addresses are never exported: issue a new address on each kiosk after the import. Add the **Workforce teams and workers** step to bring the activity codes and every team too; tick **Include the workers** to bring the people as well. Sensitive details, such as the date of birth, are left out.
