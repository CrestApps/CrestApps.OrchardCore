---
sidebar_label: PSA
sidebar_position: 20
title: PSA
description: Professional services automation for a managed service provider, composed from the service desk, service levels, business hours, accounts, staff, Time Tracker and rates.
---

| | |
| --- | --- |
| **Feature Name** | PSA |
| **Feature ID** | `CrestApps.OrchardCore.Psa` |

The PSA module composes the building blocks a managed service provider needs: [Tickets](./tickets.md), [Service Levels](./service-levels.md), business hours, [Accounts](./accounts.md) with their team, [Staff](./staff.md), Time Tracker and [Rates](./rates.md). It adds no menu of its own: work stays in each module's menu, and the PSA adds only **Settings > PSA**.

## The Psa setup recipe

Choose **PSA** when you set up a site or a tenant. The recipe enables the features and creates:

- a **Service Desk** desk with a priority matrix from impact and urgency;
- the **Incident**, **Service Request** and **Problem** ticket types;
- **Business hours**, Monday to Friday, 8:00 to 18:00;
- the **Gold**, **Silver** and **Bronze** service level policies;
- the Time Tracker stages **Remote support**, **Onsite**, **After hours** and **Internal**, with the **Billable** and **Payable** categories (Internal time is payable but not billable);
- the work roles **Technician**, **Senior Engineer** and **Project Manager**, and a **Standard rates** card, with after-hours work at one and a half times the rate;
- the role templates below;
- the [session policy](./users.md#session-policy): 30 minutes idle, 12 hours at most, and two-factor sign-in for the holders of rate, cost, finance, security and cross-account permissions and for portal administrators.
- the Orchard Core **Audit Trail** with the **Users Audit Trail**, keeping events 400 days, so sign-ins and changes can be reviewed for a year;
- the [Access Review](./users.md#access-review) data source, readable by the PSA Administrator role, for reports of who has access to what.

## Role templates

The recipe adds these roles, each holding only permissions that exist. Change them under **Access Control > Roles** to suit your team.

| Role | For |
| --- | --- |
| Service Desk Agent | Working the tickets of their teams. |
| Service Manager | Running the service desk: every ticket, assignment, boards, service levels and business hours. |
| Dispatcher | Assigning tickets. |
| Field Technician | Working the tickets assigned to them. |
| Project Manager | Running projects with their team's tickets and time. |
| Resource Manager | Staff and their time. |
| Account Manager | Accounts, their tickets and rates. |
| Sales | Winning and growing accounts. |
| Finance | Rates, costs, exchange rates, time and pay. |
| Executive | Seeing how the business is doing. |
| PSA Administrator | Setting the PSA up. |
| Portal User | A person at an account who signs in to the portal. |
| Portal Administrator | A person at an account who manages its portal users. |

## Settings

**Settings > PSA** (permission `ManagePsaSettings`) holds:

- the **default stage per desk**: the Time Tracker stage time logged on a ticket of the desk starts in, which decides the rate it is billed at;
- the **time approval period** people's time is approved for: weekly, every two weeks, twice a month or monthly.

## Get Started

The **Get Started** page (`/Admin/psa/get-started`, not in the menu; linked from Settings > PSA) lists what to set up on a new site, each step linking to the page that does it and showing whether it is done: company profile, e-mail addresses, business hours, SLA policies, stages and rates, agreement types (with Agreements enabled), import accounts and contacts, and invite staff.
