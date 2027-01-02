---
sidebar_label: Service level attainment
title: Service Level Attainment
description: "Service level attainment of tickets: targets met over targets ended by policy, target and priority, the policies' attainment goals, and where the figures come from."
user_manual: user-manual/service-desk/service-level-attainment
---

Attainment is the share of a period's service-level targets that were met: met ÷ ended. A target is met when its timer ended without a breach (`ServiceLevelTimer.IsMet`). Running timers don't count, and a timer belongs to the period it ended in. The **Ticket service level compliance** report, the `ServiceLevelTimers` data set and the [Professional services KPIs](../professional-services-analytics.md) all use this one rule.

A timer that was stopped before it was due, such as one of a ticket whose policy no longer has the target, ended without a breach, so it counts as met.

## Goals

A service-level policy has an **Attainment goal** (`ServiceLevelPolicy.AttainmentGoalPercent`, 1 to 100, empty for none) on its **General** card, in the `ServiceLevelPolicies` recipe step's schema and in its deployment. It is used for reporting only: nothing is held or escalated by it.

## Report

**Reports** → **Operations** → **Ticket service level compliance** (`tickets-service-levels`, permission **View ticket reports**, the last 30 days by default) shows the targets that ended in the period, how many were met or breached, and the running ones that are breached or warned. Its tables are by target, by policy, target and priority (with the policy's goal and whether it was reached, compared unrounded), and by account.

## Data set

The **Service levels** data source has the [`ServiceLevelTimers`](../service-levels.md#data-set) data set: one row per timer, with `SubjectKind` (`Ticket` for tickets), `SubjectId` (the ticket), `Metric`, `PolicyId`, `Priority`, `EndedUtc`, `ElapsedMinutes`, `Met` and `Breached`. A reader sees the timers of the tickets they may see. In the Report Builder, filter on the record kind and join the **Tickets** data set on the ticket's ID to group by account or desk.
