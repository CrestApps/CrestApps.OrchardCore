---
sidebar_label: Set Up a Professional Services Site
title: Set up a site for a managed service provider
description: "Start a site with the Professional Services recipe, then follow the Get Started checklist: company profile, e-mail, business hours, service levels, stages and rates, agreements, accounts and staff."
technical_manual:
  - modules/professional-services
---

The **Professional Services** setup recipe starts a site for a managed service provider with a service desk, service levels, business hours, Time Tracker stages, work roles, a rate card and ready-made roles.

| You need | |
| --- | --- |
| **Feature** | Professional Services (the recipe turns it on) |
| **Permission** | **Manage the professional services settings** for Settings > Professional services and Get Started |
| **Menu** | **Settings** → **Professional services** |

<AskYourAdmin />

## Start the site

Choose the **Professional Services** recipe when you set up the site, and sign in as the administrator.

## Try it with sample data

For a trial or a demo, choose the **Professional Services with Demo Data** recipe instead. It sets up the same site and adds made-up records to look around: four accounts with their contacts, agreements with included hours, open tickets, two projects with tasks, a few days of time and two draft invoices. It also adds two staff users, **sam.taylor** and **priya.patel**, who have no password and can't sign in until you set one. Start your real site from the **Professional Services** recipe.

## Follow the checklist

Go to **Settings** → **Professional services** and open **Get started**. Each step opens the page that does it and shows a check mark once it is done:

1. **Company profile**: your company's name and time zone.
2. **E-mail addresses**: the e-mail provider the site sends from.
3. **Business hours**: the hours your desk works. The recipe adds Monday to Friday, 8:00 to 18:00.
4. **SLA policies**: how fast tickets are answered. The recipe adds Gold, Silver and Bronze.
5. **Stages and rates**: the stages time is tracked in and an active rate card. The recipe adds both.
6. **Agreement types**: the agreements your accounts are on, when Agreements is on.
7. **Import accounts and contacts**: the businesses you serve and their people. Moving from another system? The **Moving from another system** card below the checklist has a sample file for each list; see [Moving from another PSA](./moving-from-another-psa.md).
8. **Invite staff**: the people who work tickets and track time.

## Professional services settings

**Settings** → **Professional services** has a card for each setting:

- **Time approval**: the period people's time is approved for (weekly, every two weeks, twice a month or monthly), unless they have a pay schedule. A link at the top of the card opens **Get started**.
- **Billing**: how Billing Review groups an account's work into draft invoices when the account chooses no grouping, with Invoicing Billing on.

The Time Tracker stage that time logged on a desk's tickets starts in, which decides the rate it is billed at, is set on the desk, in its **Time tracking** card.

## Roles

The recipe adds roles such as **Service Desk Agent**, **Service Manager**, **Dispatcher**, **Finance** and **Portal Administrator**. Give people these roles under **Access control** → **Users**, and change what each role may do under **Access control** → **Roles**.

## Sessions and two-factor sign-in

The recipe signs people out after 30 minutes without activity and after 12 hours in any case. A page you leave open, such as a board, the inbox or a dashboard, keeps refreshing but does not count as activity, and neither does filtering a board or searching the inbox. A phone call keeps its agent signed in while it lasts. If your team works for longer without opening or saving anything, raise **Idle minutes**. New passwords need at least 10 characters, and a sixth wrong password in a row locks an account for 15 minutes. Change this under **Settings** → **Security** → **Session policy**.

The recipe also asks the people in the **Service Manager**, **Dispatcher**, **Account Manager**, **Finance**, **Executive**, **Project Manager**, **Resource Manager**, **Professional Services Administrator**, **Security Administrator** and **Portal Administrator** roles to sign in with two factors: the roles that see money, security settings or every account's tickets. Each of them sets up an authenticator app the next time they sign in. The site's administrator is not asked. Change the roles under **Settings** → **Security** → **User login**, on the **Two-factor authentication** tab.

## Review who has access

The recipe keeps a record of sign-ins and changes for 400 days: open **Audit trail** in the menu to see who signed in, what they changed and when. To review access, open **Reports** → **Security**. The recipe adds three reports there, shared with **Security Administrator**:

- **User Access Review**: each person, whether they may sign in, whether they use two-factor sign-in or passkeys, when they last signed in, their roles and what gave them. Filter on the last sign-in to find accounts nobody uses.
- **Role Permissions Review**: what each role may do. Filter on **Security critical** to review who may change money, rates and security settings.
- **Membership Review**: the teams, accounts and projects each person belongs to, and their role in each.

They are built in the Report Builder on the **Access review** data source, so you can open one in the builder, change it and save your own. A site that was set up before these reports came, or without the Professional Services recipe, adds them with the **Reports: access review reports** recipe under **Tools** → **Recipes**.

Export the reports to Excel or PDF for your records, or subscribe to them to receive them each quarter.
