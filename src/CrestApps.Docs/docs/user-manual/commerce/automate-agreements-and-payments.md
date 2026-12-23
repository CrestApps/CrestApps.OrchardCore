---
sidebar_label: Automate Agreements and Payments
title: Automate Agreements and Payments
description: "Five ready-made workflows for a services business: welcome a signed client, chase a payment method, suspend for non-payment, announce a renewal and offer more hours."
technical_manual:
  - contract-to-cash
---

A **workflow** does something when something else happens, such as opening a task when a client signs. A recipe adds five of them for a services business. You check them, change the texts and turn on the ones you want.

| | |
| --- | --- |
| **Menu** | **Tools** → **Recipes**, **Design** → **Workflows** |
| **Permission** | Manage Recipes to add them; Manage workflows to change them |
| **Feature** | CrestApps Recipes, Workflows and Proposals; Parent Tenant for the steps about client sites |

<AskYourAdmin />

## What each one does

| Workflow | When | What happens |
| --- | --- | --- |
| **Set up a client whose proposal was signed** | A signed proposal became an agreement | Creates the client's site, opens an onboarding ticket and tells your team. A renewal only tells your team. |
| **Chase a missing payment method** | An agreement is charged automatically, but the client has no card or bank account to charge | Tells your team. When it is still missing after three mornings, it e-mails the client and opens a ticket to call them. |
| **Suspend an agreement that stays overdue** | An invoice of the agreement is past its due date | Waits seven mornings. If it still isn't paid, it suspends the agreement and the client's sites. When everything is paid, it resumes both. |
| **Tell the client before an agreement ends** | The end is near: as many days before as the agreement's notice says, 30 unless you change it | E-mails the client and opens a renewal ticket. |
| **Offer more hours at 80 percent** | A client used 80 percent of the included hours | E-mails the client. When it can't, it tells your team to call. |

A sixth one, **Wait until the next morning**, does the waiting for the others. Leave it on.

## Add them

1. Open **Tools** → **Recipes** and find **Contract to cash workflows**.
2. Click **Run** and confirm. The five workflows are added and are off.
3. Open **Design** → **Workflows**. Click a workflow's name to see its steps.

Run the recipe once. Running it again puts the workflows back as they were at first, without your changes.

## Check them before you turn them on

1. **Who is told.** Steps named **Tell the team** go to the user **admin**. Open each one and enter the user names of your own people, with commas between them.
2. **Where tickets go.** Steps that open a ticket use the default desk. Choose a desk for your team only, so that clients don't see these tasks.
3. **The e-mails.** Read every text and make it yours. The client's e-mail goes to the account's **Billing email**, or to the account's members when it has none.
4. **The days.** In **Suspend an agreement that stays overdue**, open the step **7 mornings of grace** and change **To**. In **Chase a missing payment method**, the step is **3 mornings**.
5. **Client sites.** If you don't run sites for your clients, remove the steps that create, suspend or resume a site, and connect the steps before and after them.
6. Turn the workflow on in its properties, and save.

:::warning[Ask your attorney]
Suspending a client for an unpaid invoice, and what you must tell a client before an agreement renews by itself, depend on your contract and on the law where you and the client are. Have an attorney look at both before you turn these workflows on.
:::

## What to expect

- The seven mornings start when the site finds the invoice overdue, within an hour after its due date has passed.
- An invoice whose payment is on its way isn't overdue. A payment from a bank account takes about a week to clear. If the client paid only a part, the rest is overdue once that part has cleared.
- The tasks for your team are tickets. They don't show on the account or the deal in the CRM.
- A client who was suspended is let back in when the money has arrived, not when they press **Pay**. For a bank account that is days later. To let them in sooner, resume the agreement and the site yourself.
- While an agreement is suspended it isn't billed. The days it was suspended are credited afterwards, unless **Credit unused days** is off. See [Agreement Billing](../administration/agreement-billing.md).
- A site that someone on your team suspended stays suspended, whatever the client pays.
- The first invoice of a proposal isn't followed by the workflow that suspends. The normal [reminders](transactions.md) cover it.

## See what a workflow did

Open **Design** → **Workflows** and choose the instances of a workflow to see each run and the step it waits at. A run that waits for a payment stays in the list until the client pays or the days are over. A run that failed says why.
