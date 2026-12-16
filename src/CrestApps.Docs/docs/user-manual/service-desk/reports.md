---
sidebar_label: Reports
title: Service Desk Reports
description: "See ticket volume and backlog, response and resolution times, service-level compliance, agent and team performance, distribution, time on tickets and account health."
technical_manual:
  - modules/tickets/data-sets-and-reports
---

| | |
| --- | --- |
| **Menu** | Reports |
| **Permission** | View ticket reports |
| **Feature** | Tickets and Reports |

<AskYourAdmin />

<YouTube video="service-desk-reports" title="Video overview of the service desk reports: volume, speed, people and accounts, and building your own" />

## The reports

Under **Reports**, each in the category shown, with **View ticket reports**:

| Report | Category | Shows |
| --- | --- | --- |
| **Ticket Volume and Backlog** | Operations | Tickets created and solved each day, the open, overdue and unassigned tickets now, how old the open ones are, and the backlog at the start of each day |
| **Ticket Response and Resolution Times** | Operations | How soon tickets got a first response and how long they took to solve, by priority, and how many were solved on first contact |
| **Ticket Service Level Compliance** | Operations | For each target and for each account, how many ended in the period, met or missed, and how many running now are already late |
| **Ticket Agent and Team Performance** | Agent Performance | For each assignee and team: tickets solved, the time they took, how often they were reopened or escalated, and open tickets now |
| **Ticket Distribution** | Operations | Tickets by channel, desk, ticket type, priority and where they stand now |
| **Ticket Time** | Agent Performance | With Time Tracker: the time logged on tickets, billable and not billed, by person, account, desk and ticket type, and the tickets with the most time |
| **Account Health** | Executive | For each account: tickets opened, solved and open now, service-level targets met, how satisfied requesters were, and, with Time Tracker and [agreements](../administration/agreements.md), the time worked and how much of its agreements' hours are used |
| **Ticket Resolution and Work Time** | Agent Performance | With Time Tracker: for solved tickets, how long they took against how long people worked on them (work time) and everyone's time added up (effort), people per ticket and the touch ratio |

Each report counts only the tickets you may see. Days are counted in your time zone. See [Reports](../reports.md) for running, filtering and exporting reports.

## The compliance report

<YouTube video="service-levels-warnings-and-escalation" title="Video of the Ticket Service Level Compliance report and the Service levels data set" start={239} end={285} />

## Build your own

<YouTube video="service-desk-reports" title="Video of the Tickets data source in the Report Builder" start={230} end={272} />

To build your own, turn on **Report Builder**, a feature of its own on top of Reports, and use the **Tickets** data source in the [Report Builder](../report-builder/index.md). Its data sets are **Tickets**, **Ticket replies and notes**, **Ticket changes**, **Ticket links**, **Ticket backlog** and **Ticket categories**.
