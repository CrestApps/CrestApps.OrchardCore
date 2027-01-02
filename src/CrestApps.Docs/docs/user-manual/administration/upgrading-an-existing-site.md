---
sidebar_label: Upgrading an Existing Site
title: Upgrading an existing site to the professional services release
description: "What changes on a site that already ran Tickets, Agreements, Accounts, Invoicing or the other blocks when it is upgraded to the release with the Professional Services modules: features turned on, upgrade steps, permissions, behavior and two-factor sign-in."
technical_manual:
  - modules/professional-services
---

This release adds the professional services automation (PSA) modules: projects, rates, time approval, expenses, accounting sync, RMM, the client portal and more. A new site gets them from the **Professional Services** recipe. A site that already runs some of the modules they build on changes in a few ways when it is upgraded, even if you never turn a Professional Services feature on. Read this page before you upgrade, and check the points marked for your site afterwards.

| You need | |
| --- | --- |
| **Who** | The site's administrator |
| **When** | Before and after you deploy the new version |

## Features that are turned on for you

Some features now need another feature. When a site already had the first one on, the upgrade turns the second one on, once, the first time the site starts on the new version. Nothing else about the feature changes.

| When this feature was on | This one is turned on | Why |
| --- | --- | --- |
| Tickets | Boards | Ticket boards are now boards of the Boards module. |
| Approvals | Rate Limits (Orchard Core) | The e-mailed decision link is rate limited. |
| AI Suggestions | Rate Limits (Orchard Core) | Each user may ask for a limited number of suggestions in ten minutes. The first time Rate Limits is on, Orchard Core also adds a **Default Global Policy** of 1,000 requests a minute for each client. Visitors who aren't signed in share the count of their IP address, so behind a proxy make sure the site sees their own addresses, or change the policy under **Tools → Rate limits**. |
| Assets | Addresses | An asset's location is edited with the shared address editor. |
| Contact Center queues, Agent Entitlements | CrestApps Resources | Their admin lists use the shared list scripts. |
| Payroll | CrestApps Resources | The same. |
| Teams | CrestApps Resources | The same. |
| Commerce Foundation | CrestApps Resources | The admin list filters moved from Commerce Foundation to Resources. |

If you turn one of these off afterwards, the feature that needs it is turned off too, so leave them on. You can see them under **Tools** → **Features**.

## Upgrade steps that run in the background

A few changes copy or index records that were saved before the new version. They run in the background a batch at a time after the site starts, pick up where they stopped after a restart, and are safe to run again. The site works while they run: where a page needs the new records, it reads the old ones until the copy is done.

- **Ticket boards** are copied to the Boards module with the same ids, so links and pins keep working, and every copy is checked against its board.
- **Ticket links** are copied to the shared record links and checked before tickets read them there.
- **Agreement hours** become an **Hours** entitlement on each agreement that had hours. The step compares each agreement's balance before and after, and administrators get a notice when it finds a difference.
- **Ticket coverage**: with Tickets and Agreements on, the step compares which agreement new tickets would take before and after the change, and tells administrators once about any difference.
- **Account teams** are indexed again so the "my accounts" lists show accounts saved before.
- **Billable items** waiting for billing are indexed for the billing review queue.

Large sites can take a while to finish. The progress and any differences are written to the site's log.

## Permission changes

Check your own roles under **Access control** → **Roles** after the upgrade. The roles of the Professional Services recipe already have these changes.

- **View estimates** is new. Managing estimates and approving estimate margins include it, but they no longer include **View invoices**: someone who only quotes no longer sees every customer's invoices. Give **View invoices** to the roles that need both.
- **Review billing of the accounts one looks after** is new. It shows the billing review queue only for the accounts the person is on the team of. **Review billing** still shows every account.
- **Choose the owner and team of accounts** is new. Editing an account no longer lets someone put themselves on its team: give this permission to the roles that set account owners and teams.
- In the Professional Services recipe, **Professional Services Administrator** no longer has **Manage users** or the access review: a new **Security Administrator** role has users, roles, sign-in settings, the session policy, the access review and the audit trail. Managing users reaches every user, the site administrator too, so give the Security Administrator role only to the people who answer for the site's security. If you ran the Professional Services recipe on an earlier build, update your Professional Services Administrator role the same way.
- In the Professional Services recipe, **Account Manager** and **Sales** may edit and publish accounts only, no longer every kind of content. If you ran the recipe on an earlier build, open each of the two roles under **Access control** → **Roles**, clear **Edit content for others** and **Publish or unpublish content for others**, and tick the same permissions of the **Account** type.
- **View professional services trends for the whole site** is new. The trend charts of the professional services KPI reports and the two snapshot data sets count every record of the site, so they need it on top of the permission for the figures. Give it only to the roles that may see totals of the whole site; in the Professional Services recipe those are Service Manager, Finance and Executive.
- **Manage professional services insights** is new. Dismissing, handling, opening again and explaining an insight card need it, and every reason of the card. Seeing cards needs what it did.
- **Ask for AI suggestions** is new. Asking for a suggestion, on a record's page and in a chat, needs it as well as the permissions of the record. Give it to the roles that use AI suggestions, or their buttons are gone after the upgrade.
- Some permissions are marked security critical (who may change money, rates and security settings), so they stand out in **Role Permissions Review**.

## Behavior changes

- **Billing posting rules from a recipe or deployment no longer post on their own.** A rule set to post at once posts only after someone allowed to post billing saves it, and only while that person may still post. Until then it approves the items and the hourly task logs a warning. Open each such rule under **Commerce** → **Billing posting rules** and save it.
- **Ticket e-mail from an unchecked sender** is no longer filed as the customer's. When the receiving mail system did not confirm the sender's domain, the new ticket keeps only the sender's name and address, is marked as from an unverified requester, and its **Requester** card warns you. The same goes for an e-mail that a form on your own website sent for a visitor. An e-mail from an agent's address that fails the check becomes an internal note, not a reply.
- **The e-mailed approval decision link needs sign-in.** Decisions on pay runs, purchase orders, expense reports, estimates, change orders, time, changes and knowledge articles ask the approver to sign in first, and so do the requests your workflows ask for with an approval type of their own. Only a type that a module of yours registers without asking for sign-in still decides from the link alone. Each such decision is marked as made from an e-mailed link.
- **A page left open no longer keeps you signed in.** Boards, the dispatch board, the messaging inbox, the Contact Center dashboards and other pages that refresh themselves don't count as activity for the session policy's idle limit. Raise **Idle minutes** under **Settings** → **Security** → **Session policy** if people watch such pages for longer than the limit. A phone call keeps its agent signed in while it lasts. When a session ends, the open page says **Your session ended.** and links to the sign-in page; agents are offline until they sign in again.
- **An agreement's status** changes only through its **Lifecycle** buttons, not on the **General** card, so billing always follows it.
- **A project's agreement must be one of its own account.** A project saved earlier with another account's agreement keeps it, but time logged from now on is no longer charged to it: it goes to the agreement of the project's own account that covers the work, or to none. Time logged before keeps its charge. The project's edit page asks for another agreement the next time someone saves it. To find these projects, add the **Projects** and **Agreement register** data sets to a report in the [Report Builder](../report-builder/joins.md), join them on their **Agreement ID** columns, show both **Account ID** columns, and look for rows where the two differ or the project's is empty.
- **Change orders have a second pair of eyes.** Nobody approves or rejects a change order they wrote, submitted or last changed the hours or amount of, and one that nobody else may approve under its approval policy can't be submitted. Check that each policy for change orders names more than one person.
- **An expense report that waits in Approvals** is decided only there: a workflow's **Approve Expense Report** or **Reject Expense Report** task ends with **Refused** meanwhile. Withdrawing the approval request returns the report to a draft.
- **A quote with a line that has no cost** needs margin approval when a minimum margin is set, and so does one whose optional lines could bring the margin below it.

## Two-factor sign-in

Two-factor sign-in comes from Orchard Core's own setting, by role: **Settings** → **Security** → **User login**, on the **Two-factor authentication** tab. The Professional Services recipe asks the roles that see money, security settings or every account's tickets to use it. On an existing site, choose the roles there yourself: the upgrade doesn't change that setting.

With the **Professional Services** feature on, the administrators of a customer account, who manage the account's people in the client portal, are put in the **Portal Administrator** role, and taken out when no account makes them an administrator. Add that role to the two-factor roles to ask them for a second factor too.

## Before and after you upgrade

1. Back up the database.
2. Deploy the new version and start the site. The features above are turned on, and the upgrade steps start.
3. Check your roles for the permission changes above.
4. Open and save any billing posting rule that posts at once.
5. Choose the two-factor roles.
6. Watch the log, or the administrators' notices, until the upgrade steps report that they are done.
