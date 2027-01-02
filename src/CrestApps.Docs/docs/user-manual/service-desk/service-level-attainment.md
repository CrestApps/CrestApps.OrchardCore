---
sidebar_label: Service level attainment
title: See How Often Targets Are Met
description: "Set an attainment goal on a service-level policy and see the share of targets met by policy, target and priority."
technical_manual:
  - modules/tickets/service-level-attainment
---

Attainment is the share of targets met: of the first responses and resolutions that ended in a period, how many ended within their target. Each policy can have a goal, such as 95 %, to compare against.

| | |
| --- | --- |
| **Menu** | **Reports** → **Operations** → **Ticket service level compliance**; the goal is on the policy under the service-level policies |
| **Permission** | **View ticket reports**; editing a policy for the goal |
| **Feature** | Tickets, Reports |

<AskYourAdmin />

## Set a goal

1. Open the service-level policy.
2. In **Attainment goal**, enter the share of targets the policy aims to meet, such as 95.
3. Select **Save**.

## Read the report

1. Go to **Reports** → **Operations** → **Ticket service level compliance** and choose the period.
2. **Summary** shows the targets that ended, the share that was met, how many were breached, and the running ones that are late or close to it.
3. **By policy, target and priority** shows the targets that ended, the ones met, the share met, the goal and whether it was reached. **By target** and **By account** show the same targets grouped another way.

A target counts in the period it ended. It is met when it ended before it was due, counted in the policy's business hours. Targets still running don't count. You only see the tickets you may see.

To group targets another way, such as by month, build a report on the **Service-level timers** data set in the Report Builder and count the rows that were met.
