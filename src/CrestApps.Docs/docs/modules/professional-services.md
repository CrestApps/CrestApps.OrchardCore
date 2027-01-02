---
sidebar_label: Professional Services
sidebar_position: 20
title: Professional Services
description: Professional services automation for a managed service provider, composed from the service desk, service levels, business hours, accounts, staff, Time Tracker and rates.
---

| | |
| --- | --- |
| **Feature Name** | Professional Services |
| **Feature ID** | `CrestApps.OrchardCore.ProfessionalServices` |

The Professional Services module composes the building blocks a managed service provider needs: [Tickets](./tickets.md), [Service Levels](./service-levels.md), business hours, [Accounts](./accounts.md) with their team, [Staff](./staff.md), Time Tracker and [Rates](./rates.md). It adds no menu of its own: work stays in each module's menu, and the Professional Services module adds only **Settings > Professional services**.

## The Professional Services setup recipe

Choose **Professional Services** when you set up a site or a tenant. The recipe enables the features and creates:

- a **Service desk** desk with a priority matrix from impact and urgency;
- the **Incident**, **Service Request** and **Problem** ticket types;
- **Business hours**, Monday to Friday, 8:00 to 18:00;
- the **Gold**, **Silver** and **Bronze** service level policies;
- the Time Tracker stages **Remote support**, **Onsite**, **After hours** and **Internal**, with the **Billable** and **Payable** categories (Internal time is payable but not billable);
- the work roles **Technician**, **Senior Engineer** and **Project Manager**, and a **Standard rates** card, with after-hours work at one and a half times the rate;
- the role templates below;
- a dashboard for each role on the admin dashboard (see [Role dashboards](#role-dashboards));
- [Professional Services Analytics](./professional-services-analytics.md): the KPI reports, a snapshot every night, *View professional services KPIs* for the managers and *View professional services financial KPIs* for Finance and Executive;
- the [session policy](./users.md#session-policy): 30 minutes idle, 12 hours at most, passwords of 10 characters and a 15-minute lockout after repeated wrong passwords;
- Orchard Core's two-factor sign-in (`RoleLoginSettings`, **Settings > Security > User login**, Two-Factor Authentication tab) required of the Service Manager, Dispatcher, Project Manager, Resource Manager, Account Manager, Finance, Executive, Professional Services Administrator, Security Administrator and Portal Administrator roles, which see rates, costs, pay, finance, security settings or every account's tickets (not of the Administrator role). The Professional Services feature names **Portal Administrator** as the role of account admins (`AccountMembersOptions.AdministratorRoleName`, see [Accounts](./accounts.md#account-members)), so everyone who is the admin of a customer account is put in it and must sign in with a second factor;
- the Orchard Core **Audit trail** with the **Users Audit Trail**, keeping events 400 days, so sign-ins and changes can be reviewed for a year;
- the [Access Review](./users.md#access-review) data source, readable by the Security Administrator role, for reports of who has access to what.
- the asset types **Workstation**, **Server**, **Network device**, **Printer** and **Mobile device**;
- [Content Transfer](./content-transfer.md), for the [migration toolkit](./professional-services-migration.md).

## The Professional Services with Demo Data recipe

The **Professional Services with Demo Data** setup recipe (`ProfessionalServicesDemo`, `Recipes/professional-services-demo.recipe.json`) is for trials and demos. It runs the Professional Services recipe and the CRM starter recipe (`OmnichannelCrmStarter`, for the `Contact` type) with the `recipes` step, then adds sample records: two staff users without a password, **sam.taylor** (technician) and **priya.patel** (project manager), with the `Users` step; four accounts with six contacts (content step), three active agreements with entitlements (`Agreements`), six open tickets created through the ticket service (`NewTickets`), two projects with five tasks (`Projects`, `ProjectTasks`), five time entries of the technician over the last days (`TimeTracker`) and two draft invoices (`Invoices`). Dates are worked out when the recipe runs (`[js: ...]` expressions), so the sample time and projects are recent on any day. The sample records use made-up names; start a real site from the Professional Services recipe.

## Role templates

The recipe adds these roles, each holding only permissions that exist. Change them under **Access control > Roles** to suit your team.

| Role | For |
| --- | --- |
| Service Desk Agent | Working the tickets of their teams. |
| Service Manager | Running the service desk: every ticket, assignment, boards, service levels and business hours. |
| Dispatcher | Assigning tickets. |
| Field Technician | Working the tickets assigned to them. |
| Project Manager | Running projects with their team's tickets and time, and seeing the agreements and reviewing the billing of the accounts they look after. |
| Resource Manager | Staff and their time. |
| Account Manager | Accounts, their tickets and rates, and reviewing the billing of the accounts they look after. Edits and publishes accounts, no other content. |
| Sales | Winning and growing accounts. Edits and publishes accounts, no other content. |
| Finance | Rates, costs, exchange rates, time and pay. |
| Executive | Seeing how the business is doing. |
| Professional Services Administrator | Setting the site up: settings, desks, service levels, rates, staff and account teams. It can't manage users or roles. |
| Security Administrator | Users, roles, sign-in and two-factor settings, the session policy and the access review. Managing users reaches every user, the Administrator's too, so give it only to the people who answer for the site's security. |
| Portal User | A person at an account who signs in to the portal. |
| Portal Administrator | A person at an account who manages its portal users. Nobody is added by hand: every admin of an account is put in it, and taken out when no account makes them an admin. |

## Role dashboards

The recipe turns on Orchard Core's **Admin Dashboard** and gives each staff role *Access admin dashboard*, so **Dashboard** is the first page a person sees. It adds [report widgets](./reports.md#dashboard-widgets) shown to the roles that use them:

| Widget | Report | Size | Shown to |
| --- | --- | --- | --- |
| Professional services KPIs | [Professional services KPIs](./professional-services-analytics.md), this month, figures | 6 x 3 | Service Manager, Project Manager, Resource Manager, Account Manager, Executive |
| SLA attainment | Ticket service level compliance, last 30 days, figures | 3 x 2 | Service Manager, Executive |
| Payments collected | Payments collected, this month, figures | 3 x 2 | Finance, Executive |
| Financial KPIs | Professional services financial KPIs, this month, figures | 4 x 2 | Finance, Executive |
| Ticket backlog trend | Ticket volume and backlog, last 30 days, chart | 2 x 2 | Service Manager, Executive |
| Response times | Ticket response times, last 30 days, figures | 3 x 2 | Service Manager |
| Workload by agent | Agent and team performance, top 5 | 3 x 2 | Service Manager |
| Account health | Ticket account health, top 5 | 3 x 2 | Account Manager |
| Entitlement usage | Agreement usage, this month | 3 x 2 | Account Manager |
| Receivables aging | Receivables aging, all time | 3 x 2 | Finance, Executive |
| Hours by category | Hours by category, last 30 days | 3 x 2 | Project Manager, Resource Manager |

The widgets are listed in their order on the dashboard; the size is columns by rows of Orchard Core's dashboard grid. On a screen 1400 pixels wide or more the grid has six columns, and the widgets fill it with no gaps, the professional services KPIs across the top. Each widget is large enough to show what it holds without scrolling.

A person sees a widget only when they hold one of its roles and may run its report, so a role's dashboard shows just its own figures and nobody sees a tile they can't open. The Professional Services Administrator role manages the dashboard (*Manage admin dashboard*) and sees every widget; change a widget's roles, period and what it shows under **Manage dashboard**, or add a widget for any other report.

The recipe also gives Account Manager *View agreements* and gives Finance and Executive *View invoices*, *View agreements* and *View agreement financials*, the permissions of their widgets' reports (the recurring revenue of the financial KPIs reads the agreements and their recurring lines).

## Settings

**Settings > Professional services** (permission `ManageProfessionalServicesSettings`) has one card per setting, each a label and field per line with its hint under the field:

- **Time approval** (`ProfessionalServicesSettings_Edit`): the period the time of people without a pay schedule is approved for: weekly, every two weeks (counted from Monday, January 5, 2026), twice a month or monthly. `ProfessionalServicesSettings.TimeApprovalPeriod` is a Payroll `PayFrequency`, and the periods are those of a `PaySchedule`. Its first line links to Get Started.
- **Billing** (`ProfessionalServicesBillingSettings_Edit`, with Invoicing Billing on): the default invoice grouping of billing review.

The Time Tracker stage that time logged on a desk's tickets starts in is set on the desk (**Tickets** → **Desks**, the **Time tracking** card), not here.

## Get Started

The **Get started** page (`/Admin/professional-services/get-started`, not in the menu; linked from Settings > Professional services) lists what to set up on a new site, each step linking to the page that does it and showing whether it is done: company profile, e-mail addresses, business hours, SLA policies, stages and rates, agreement types (with Agreements enabled), import accounts and contacts, and invite staff. Below the checklist, the **Moving from another system** card links the CSV templates of the [migration toolkit](./professional-services-migration.md).
