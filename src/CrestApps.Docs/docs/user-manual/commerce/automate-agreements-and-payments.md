---
sidebar_label: Automate Agreements and Payments
title: Automate Agreements and Payments
description: "Five ready-made workflows for a services business: welcome a signed client, chase a payment method, suspend for non-payment, announce a renewal and offer more when most is used."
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
| **Set up a client whose proposal was signed** | A signed proposal became an agreement or an invoice | Opens an onboarding ticket and tells your team. For an agreement it then creates the client's site, and says whether that worked. A renewal only tells your team. |
| **Chase a missing payment method** | An agreement is charged automatically, but the client has no card or bank account to charge | Tells your team. When it is still missing after three mornings, it e-mails the client and opens a ticket to call them. It stops when a payment method is added, or when the agreement ends or is collected by hand. |
| **Suspend an agreement that stays overdue** | An invoice of the agreement is past its due date | Waits seven mornings, and up to seven more for a payment that is on its way. If it still isn't paid, it suspends the agreement and the client's sites. When everything is paid, it resumes both. |
| **Tell the client before an agreement ends** | The end is near: as many days before as the agreement's notice says, 30 unless you change it | E-mails the client and opens a renewal ticket. The ticket says so when the e-mail couldn't be sent. |
| **Offer more at 80 percent** | A client used 80 percent of the hours, money or incidents that the agreement includes for the period | E-mails the client. When it can't, it tells your team to call. |

A sixth one, **Wait until the next morning**, does the waiting for the others. Leave it on.

## Add them

1. Open **Tools** → **Recipes** and find **Contract to cash workflows**.
2. Click **Run** and confirm. The five workflows are added and are off.
3. Open **Design** → **Workflows**. Click a workflow's name to see its steps.

Run the recipe once. Running it again puts the workflows back as they were at first, without your changes.

## Check them before you turn them on

1. **Who is told.** Steps whose name starts with **Tell the team**, and **Leave it to the team**, go to the user **admin**. Open each one and put the user names of your own people between the quotes in place of `admin`, with commas between them. Leave `| upcase` as it is: some databases find a user only by the name in capital letters.
2. **Where tickets go.** Steps that open a ticket use the default desk. Choose a desk for your team only, so that clients don't see these tasks.
3. **The e-mails.** Read every text and make it yours. The client's e-mail goes to the account's **Billing email**, or to the account's members when it has none.
4. **The days.** In **Suspend an agreement that stays overdue**, open the step **7 mornings of grace** and change **To**. In **Chase a missing payment method**, the step is **3 mornings**.
5. **Client sites.** If you don't run sites for your clients, remove the steps that create, suspend or resume a site. If you do, and your clients may start from more than one setup recipe, open **Create the client's site** and enter the name of one under **Setup recipe**.
6. Turn the workflow on in its properties, and save.

:::warning[Ask your attorney]
Suspending a client for an unpaid invoice, and what you must tell a client before an agreement renews by itself, depend on your contract and on the law where you and the client are. Have an attorney look at both before you turn these workflows on.
:::

## What to expect

- The seven mornings start when the site finds the invoice overdue, within an hour after its due date has passed.
- **A workflow starts only for what happens after you turn it on.** It does nothing for an agreement that is overdue or has no payment method already. Look for unpaid invoices in the **Receivables aging** report, and at the **Billing** card of each agreement that is charged automatically, and handle those yourself.
- An invoice whose payment is on its way isn't overdue. A payment from a bank account takes about a week to clear. If the client paid only a part, the rest is overdue once that part has cleared.
- An invoice that was overdue before the client paid from a bank account stays overdue until the money is there. The workflow doesn't suspend the client while the payment is on its way, but waits up to seven more mornings. After that it tells your team and leaves the decision to you.
- A bank payment is on its way from the moment the client asks for it, even when nobody puts it in a bank file. Make and send your bank files, or it stays so for good.
- The tasks for your team are tickets. They don't show on the account or the deal in the CRM.
- A client who was suspended is let back in when the money has arrived, not when they press **Pay**. For a bank account that is days later. To let them in sooner, resume the agreement and the site yourself.
- **Only money lets a client back in.** When you void, revise, credit or write off the overdue invoice, or give it a later due date, the workflow tells your team and leaves the agreement and the site suspended. Resume them yourself if the client may go on. An agreement you canceled stays canceled.
- A client with several agreements gets the site back when none of them is overdue or suspended. Until then your team is told that the site stays closed.
- While an agreement is suspended, its unpaid invoice isn't charged automatically, not even when the client adds another card or bank account. The client pays it with the link of the invoice or in **My account**, or you take the payment. When **Credit unused days** is off, it is charged as usual.
- When a bank returns a payment weeks after it cleared, the invoice is overdue again and the seven mornings start again. It isn't charged automatically a second time, not even when the agreement is collected automatically: the bank just took the money back. The client pays it with its link or in **My account**, or you decide to take the payment again.
- **A payment doesn't undo a suspension that wasn't made for it.** When someone suspended the agreement by hand, or it stayed suspended after an earlier invoice was voided or revised, your team is told that it is paid but still suspended. Resume it yourself.
- While an agreement is suspended it isn't billed. The days it was suspended are credited afterwards, unless **Credit unused days** is off. See [Agreement Billing](../administration/agreement-billing.md).
- A site that someone on your team suspended stays suspended, whatever the client pays. A site that a workflow suspended is opened, also when that was another workflow of yours, with another reason. When a client pays before you suspended the agreement, the notice that the site is open again gives the reason it was closed for. If it was for something else, suspend it again.
- A second agreement for a client who has a site already doesn't need another one. The step then says that the site wasn't made, because its address is taken. Check the notice: if you gave the first site another address, the workflow makes a second site.
- The invoice for the one-time work or the deposit of a proposal isn't followed by the workflow that suspends. The normal [reminders](transactions.md) cover it. Invoices of the agreement itself are followed, the first one too.

## See what a workflow did

Open **Design** → **Workflows** and choose the instances of a workflow to see each run and the step it waits at. A run that waits for a payment stays in the list until the client pays. A step that couldn't do its work, such as a ticket or a site that couldn't be made, doesn't stop the run: a notice tells your team. A run that stopped on an error is shown as faulted, with the reason.
