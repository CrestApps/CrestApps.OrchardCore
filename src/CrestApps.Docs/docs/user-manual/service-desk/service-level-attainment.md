---
sidebar_label: Service level attainment
title: See How Often Targets Are Met
description: "Set an attainment goal on a service-level policy and see the share of targets met by policy, target and priority."
technical_manual:
  - modules/tickets/service-level-attainment
---

Attainment is the share of targets met: of the first responses and resolutions completed in a period, how many were done within their target. Each policy can have a goal, such as 95 %, to compare against.

| | |
| --- | --- |
| **Menu** | **Reports** → **Operations** → **Ticket service level attainment**; the goal is on the policy under the service-level policies |
| **Permission** | **View ticket reports**; editing a policy for the goal |
| **Feature** | Tickets, Reports |

<AskYourAdmin />

## Set a goal

1. Open the service-level policy.
2. In **Attainment goal**, enter the share of targets the policy aims to meet, such as 95.
3. Select **Save**.

## Read the report

1. Go to **Reports** → **Operations** → **Ticket service level attainment** and choose the period.
2. **Summary** shows the targets completed, how many were met, and the attainment.
3. The table shows, for each policy, target and priority, the targets completed, the ones met, the attainment, the goal and whether it was reached.

A target counts in the period it was completed. It is met when the work took no longer than the target allowed, counted in the policy's business hours. Targets still running don't count. You only see the tickets you may see.

To group attainment by account or by month, build a report on the **Ticket service level attainment** data set in the Report Builder: sum **Met** and **Completed** and divide.
