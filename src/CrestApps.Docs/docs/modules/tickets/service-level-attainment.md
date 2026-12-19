---
sidebar_label: Service level attainment
title: Service Level Attainment
description: "Service level attainment of tickets: met over completed targets by policy, metric, priority, account and period, the policies' attainment goals, the TicketServiceLevelAttainment data set and the attainment report."
user_manual: user-manual/service-desk/service-level-attainment
---

Attainment is the share of a period's completed service-level targets that were met: met ÷ completed. A completed timer (`ServiceLevelTimerState.Completed`) meets its target when the work took no longer than it allowed (`ElapsedSeconds ≤ TargetSeconds`; equal is met). Running and cancelled timers don't count, and a timer belongs to the period of its completion's local date. `ServiceLevelAttainment` (Service Levels abstractions) holds the rule: `IsMet`, `Percent` (rounded to 2 places, midpoint away from zero; none completed gives no percentage), `InPeriod` and `Compute`, which groups timers by metric and priority. Its golden test reads the `sla-attainment` case of `tests/fixtures/psa/analytics/kpis.json`.

## Goals

A service-level policy has an **Attainment goal** (`ServiceLevelPolicy.AttainmentGoalPercent`, 1 to 100, empty for none) on its **General** card, in the `ServiceLevelPolicies` recipe step's schema and in its deployment. It is used for reporting only: nothing is held or escalated by it.

## Data set

The **Tickets** data source has a `TicketServiceLevelAttainment` data set: one row per completed target of a ticket the reader may see (the reader's ticket scope, as the other ticket data sets), with `TimerId`, `TicketId`, `AccountId` (the ticket's), `PolicyId`, `Policy`, `GoalPercent`, `Metric`, `PriorityId`, `Priority`, `CompletedUtc`, `TargetMinutes`, `ElapsedMinutes`, `Met` (1 or 0) and `Completed` (always 1). In the Report Builder, sum `Met` over `Completed`, grouped by policy, metric, priority, account or the completion's period. The isolation harness has a probe for it.

## Report

**Reports** → **Operations** → **Ticket service level attainment** (`tickets-service-level-attainment`, permission **View ticket reports**, the last 30 days by default) shows the period's completed targets, how many were met and the attainment, then a table by policy, target and priority with the policy's goal and whether it was reached.
