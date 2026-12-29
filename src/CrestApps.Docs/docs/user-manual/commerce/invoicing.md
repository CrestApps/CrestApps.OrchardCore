---
sidebar_label: Invoicing
title: Invoicing
description: Create, issue, void and write off invoices, and set what new invoices start with.
technical_manual:
  - modules/invoicing
---

An **invoice** tells a customer what they owe you, line by line, with tax. While it is a **draft** you can change it freely. When you **issue** it, it gets its number, such as **INV-1001**, and what it says is owed is added to the customer's balances under **Commerce** → **Transactions**, where it is paid, reminded about and reported like any other balance. An issued invoice never changes: it is corrected with a credit note, voided, or written off.

<YouTube video="invoicing-invoices" title="Video overview of invoicing: finding, creating and issuing invoices, splitting them into payments and what issuing does" />

| | |
| --- | --- |
| **Menu** | **Commerce** → **Invoices**; **Settings** → **Commerce** → **Invoicing** |
| **Permission** | View invoices; Create invoices and change drafts; Issue invoices; Void and write off invoices; Issue credit notes; Manage invoicing settings |
| **Feature** | Invoicing |

<AskYourAdmin />

## Find an invoice

<YouTube video="invoicing-invoices" title="Video of the invoices list, its search box and its filters" start={89} end={129} />

Go to **Commerce** → **Invoices**. The newest invoices come first. Search by number, customer name or your reference, and narrow the list with the **Status** filter (**Draft**, **Open**, **Written off**, **Void**) and the **Payment** filter (**Unpaid**, **Partly paid**, **Paid**). The search box reads *Search by number, customer or reference*. Click an invoice to open its page.

## Create an invoice

<YouTube video="invoicing-invoices" title="Video of the invoice editor, from who it is billed to to the printed text" start={129} end={341} />

1. Go to **Commerce** → **Invoices** and click **New invoice**.
2. Under **Billed to**, click **Find a customer** and pick a user, customer or business account. To bill someone you only know by name, leave it empty and fill in **Name on the invoice** and **E-mail**.
3. Under **Lines**, fill in the first row: pick its **Kind**, type what it is for (the details button opens a longer description), the **Quantity**, the **Unit**, the **Price**, a **Discount %** if you give one, and its **Tax category**. With **Products** on, the box button next to the description finds a product and fills the name, price and tax category. A **Text** line prints a note and a **Section heading** a heading between lines; neither has an amount.
4. Click **Add line** for each further line, the cross at the end of a row to remove it, and the arrows to move it up or down. Each line's amount and the totals change as you type; the tax shown is an estimate from each line's last saved rate, and is worked out again when you save.
5. Check **Payment** (currency, issue date, payment term, whether the customer may pay part of it, purchase order and reference) and **Printed text** (notes, terms, footer and an internal note only staff see). Fields left empty use the customer's details or the invoicing settings.
6. Click **Save draft** to keep it as a draft, or **Save and issue** to issue it now.

The editor's cards are **Billed to**, **Lines**, **Payment schedule** (with **Installment plans** on), **Payment** and **Printed text**; the bar at the bottom has **Save draft**, **Update**, **Save and issue** and **Cancel**.

A draft has no number and owes nothing. Edit it as often as you like from its page with **Edit draft**, or delete it with **Delete draft**. Tax is worked out again when it is issued.

## Issue an invoice

<YouTube video="invoicing-invoices" title="Video of issuing an invoice and what happens when it is issued" start={341} end={389} />

On the draft's page, click **Issue** and confirm. You need **Issue invoices**.

## What happens when an invoice is issued

- It gets the next number of the invoice series. A draft that can't be issued (no customer, no currency, no line, or a line out of range) keeps no number.
- It keeps the **Issue date** you chose on the draft, or is dated today when you left it empty. It can't be dated after today unless **Allow issue dates after today** is on. Its due date comes from its payment term and that date.
- Your business details are copied onto it from the store profile, and the customer's details from their billing profile, so later changes to either never change it.
- What it says is owed is added to the customer's balances. An invoice that totals zero is paid at once.
- Its page shows what was paid and what is still due, and **Open the transaction** takes you to the balance under **Commerce** → **Transactions**, where payments are recorded. The balance's page names the invoice and links back to it.
- It can't be changed any more: **Edit** opens its page instead.

## Send, print and share an invoice

<YouTube video="invoicing-sending-and-payments" title="Video overview of sending an invoice, printing it, sharing it and taking payments on it" />

On the invoice's page, **Send and share** has:

- **Send**: opens the send page. Under **Recipients**, check **To** (the customer's billing e-mail), add **Copy to** and **Blind copy to** addresses if you like, separated by commas, and click **Send**. The invoice goes as a PDF attachment with a link to view it online and, while something is owed, a link to pay it. Sending a draft issues it first when **Sending a draft issues it** is on in the settings. E-mail must be set up for the site.
- **Print**: shows the invoice as the customer gets it, with **Print** and **Download PDF**.
- **PDF**: downloads the invoice. Once issued, it is always the PDF made when it was issued.
- **Share link**: click **Copy** and paste the link anywhere. Whoever opens it sees the invoice, can pay it and download it, without signing in. It stops working after the number of days set under **Share links last (days)**.

The card shows when the invoice was sent and when the customer first opened it. A credit note's page has **Print** and **PDF** too. To change the e-mail, edit **Invoice sent to its customer** under the commerce e-mails; to change how invoices look, edit the **Invoices** document template.

## What your customers see

<YouTube video="invoicing-sending-and-payments" title="Video of what the customer sees: the pay page of the link and the Invoices page of their account" start={168} end={221} />

A customer who signs in finds **Invoices** in their account. It lists the invoices billed to them and, for an admin of a business account, the account's invoices. They open an invoice, download it, and pay it; to pay several at once, they tick them and click **Pay selected**. Invoices owed by different customers, or in different currencies, are paid separately. They need the **View own invoices** permission.

On a business account's page, the **Invoices** section shows what the account owes and how much of it is overdue, its latest invoices, and **New invoice**, which starts an invoice billed to the account.

## Payments on an invoice

<YouTube video="invoicing-sending-and-payments" title="Video of recording a payment on an invoice" start={221} end={265} />

An invoice shows what was paid, what was credited and what is still due, and its history lists each payment and each payment taken back. Payments are recorded on the invoice's balance: click **Open the transaction** on the invoice's page, then use **Record an offline payment** or **Apply customer credit** there. The invoice follows at once; if it was busy at that moment, it catches up the next time you open it.

## Credit an invoice

<YouTube video="invoicing-credit-notes-and-corrections" title="Video of starting a credit note and crediting the lines" start={90} end={182} />

Correct an issued invoice with a **credit note**, for example for goods returned or a price that was wrong. You need **Issue credit notes**.

1. On the invoice's page, under **Credit notes**, click **New credit note**. A draft is made with every line that can still be credited. Its editor has two cards: **Credit** (**Reason**, **Give the credit by** and **Notes**) and **Lines**.
2. Type the **Reason**, printed on the credit note.
3. Pick how to give the credit under **Give the credit by**:
   - **Lower what is owed on the invoice**, while it is not paid in full. It can't lower the balance by more than is still owed.
   - **Refund what was paid**, through the payment provider the customer paid with.
   - **Keep it as the customer's credit**, for their next purchase or invoice (with the **Store credit** feature).
4. To credit part of a line, lower its **Quantity** or **Price**; to leave a line out, remove it with the cross at the end of its row. The total credited changes as you type.
5. Click **Save and issue**, or **Save draft** to finish later.

The credit note gets its own number, such as **CN-1001**, and the invoice shows what it credited. An invoice can never be credited by more than its total, line by line. A draft credit note can be deleted; an issued one can't.

If a card declines part way through a refund, the credit note stays a draft and shows **Already refunded** and **Still to refund**. Click **Issue** again to refund only what is left. If the rest can't be refunded, click **Edit draft**, lower the amount to what was already refunded, and issue it. This draft can't be deleted, because money already went back for it.

## Void, write off or reinstate an invoice

<YouTube video="invoicing-credit-notes-and-corrections" title="Video of voiding an invoice, writing it off and reinstating it" start={182} end={239} />

These are on the invoice's page, each with the reason you give.

- **Void** an invoice that was issued by mistake and on which nothing was paid. Its number is kept and nothing is owed any more. If a payment was recorded, or a credit note was issued for it, it can't be voided: refund the payment or issue a credit note instead.
- **Write off** what is still owed when you won't collect it. The invoice becomes **Uncollectible**.
- **Reinstate** a written-off invoice when the customer pays after all: what was written off is owed again.

You need **Void and write off invoices** for these, and you are asked for a reason each time.

## Choose what new invoices start with

<YouTube video="invoicing-settings-and-automation" title="Video of the invoicing settings: what every invoice starts with, links and printed text" start={84} end={165} />

1. Go to **Settings** → **Commerce** → **Invoicing**. The page has four cards: **General**, **Behavior**, **Links and validity** and **Printed text**.
2. Fill in the fields below.
3. Click **Save**.

| Field | What it does |
| --- | --- |
| **Default payment term** | When an invoice is due, for customers who have no term of their own. **Due on issue** means it is due the day it is issued. Terms are kept under **Commerce** → **Payment terms**. |
| **Default currency** | The three-letter code, such as **USD**, of an invoice whose customer has no currency of their own. |
| **Prices include tax** | Line prices are taken as including tax, and the tax is worked out of them. |
| **Let customers pay part of an invoice** | Customers can pay any amount up to what is due from the invoice's pay link. |
| **Sending a draft issues it** | Sending a draft first issues it, so it gets its number. |
| **Approve invoices from** | An invoice totaling at least this amount is submitted for approval and issued only when someone else with the **Approve invoices** permission approves it. **0** means every invoice; leave it empty for none. See [Approve large invoices](#approve-large-invoices). |
| **Allow issue dates after today** | An invoice can be issued with a date in the future. Off: it is dated the day it is issued or earlier. |
| **Date invoices in the order they are numbered** | An invoice can't be dated before the last invoice issued, so numbers and dates go up together, as some countries require. |
| **Cash rounding** | Rounds each total to this step, such as **0.05**, and prints the difference. Leave it empty for no rounding. |
| **Share links last (days)** | How long the link that shows an invoice without signing in keeps working. |
| **Estimates are valid for (days)** | How long the customer can accept a sent estimate that has no expiry date of its own. Used with **Invoicing Estimates**. |
| **Default notes**, **Default terms**, **Default footer** | Printed on every invoice that has none of its own. |

## Automate invoices

<YouTube video="invoicing-settings-and-automation" title="Video of the invoicing events and tasks of a workflow" start={215} end={262} />

With **Workflows** enabled, a workflow can start when an invoice is created, issued, sent, opened by the customer for the first time, receives a payment, is paid in full, becomes overdue or is voided, or when a credit note is issued for it. With **Invoicing Estimates** and **Invoicing Recurring** on, a workflow can also start when an estimate is sent, accepted, declined or expires, and when a recurring plan makes an invoice or a run fails. In the workflow designer, the activities are in the panel on the left, which has the tabs **All**, **Events** and **Tasks**; you find these events and tasks in the group **Invoicing**, for example **Invoice Paid**, **Estimate accepted** or **Recurring run failed**. A workflow can also create an invoice with one line (**Create invoice**), issue it (**Issue invoice**), send it (**Send invoice**), record a payment received outside the site (**Record invoice payment**), void it (**Void invoice**), or credit it in full (**Create credit note**); each of these steps asks for the invoice, which in a workflow started by an invoice event is `{{ Workflow.Input.InvoiceId }}`.

For example, to thank customers when they pay, start a workflow with **Invoice Paid** and send an e-mail to `{{ Workflow.Input.BillToEmail }}`.

With **Commerce Webhooks** enabled, the same moments can be sent to another system: tick the events under **Invoicing** when you add a webhook under **Settings** → **Webhooks** (see [Webhooks](webhooks.md)).

## Ask for a deposit first

<YouTube video="invoicing-sending-and-payments" title="Video of asking for a deposit before the work" start={265} end={307} />

To be paid part of a job before you start:

1. Create the invoice for the whole job and click **Save draft**.
2. On its page, under **Deposits**, enter a percent (or an amount) and click **Ask for a deposit first**. A **deposit invoice** is drafted for that part; issue and send it.
3. When the customer has paid the deposit, open the draft again: the deposit is listed under **Deposits**. Click **Deduct from this invoice**; a line takes what was paid off the total.
4. Issue the invoice when the work is done.

An estimate that asked for a deposit works the same way: the deposit invoice made from it is deducted automatically when you invoice the whole estimate. Customers can also pay an invoice in installments when the store offers installments for invoices; see [Installment plans](installment-plans.md).

## Split an invoice into payments

<YouTube video="invoicing-invoices" title="Video of splitting an invoice into payments" start={231} end={262} />

With **Installment plans** enabled, an invoice can be paid in parts that fall due on their own dates. In the invoice editor, under **Payment schedule**, choose once whether the parts are **Amounts** or **Percents of the total**, then click **Add payment** for each part and give it a **Due** date and its value; the cross removes a part. Below the parts, **Allocated** and **Left to allocate** show what is still to share out (amounts must add up to the total, percents to 100). When you issue the invoice, each part becomes a payment of its own: the customer can pay it from its pay link, is reminded about it, and, if you ticked **Charge the customer's saved payment method**, it is charged on its date. The invoice's page lists the parts and their status, the PDF prints them, and the invoice is partly paid as each part is paid. To stop the schedule, void the invoice while nothing is paid.

## Charge an invoice to the customer's saved card

<YouTube video="invoicing-sending-and-payments" title="Video of recording a payment and charging the saved card" start={221} end={265} />

Tick **Charge the customer's saved payment method** in the invoice editor, or choose **Issues the invoice and charges the customer's saved payment method** on a recurring plan. When the invoice is issued, it is charged to the customer's default saved card: at once when it is due, or on the morning of its due date. A declined card is tried again on the retry schedule set under **Settings** → **Commerce** → **Transactions**. When the customer has no saved card (customers billed by name and e-mail only never do), or every try is declined, the invoice is e-mailed to them to pay instead. The invoice's transaction shows the scheduled charge; see [Transactions](transactions.md#a-balance-charged-to-a-saved-card).

A payment that takes a few days shows as **Payment processing** on the invoice, and as **Processing** on the customer's **My invoices** page. The customer can't pay the invoice again meanwhile, and no reminder or late fee goes out. When the customer's bank takes a payment back, the invoice shows **Payment returned** and is owed again. See [A payment being processed](transactions.md#a-payment-being-processed).

## Estimates

<YouTube video="invoicing-estimates" title="Video overview of estimates: writing, sending, revising, the customer's page, recording an answer and turning it into an invoice" />

With **Invoicing Estimates** enabled, **Commerce** → **Estimates** lists the quotes you send before the work.

1. Click **New estimate**, choose who it is for, add the lines, and set the **Currency** (a list of the currencies Products manages, when it manages some), **Valid until**, a **Deposit** if you ask one, and **When accepted** (do nothing, make the invoice, or make a deposit invoice).
2. Click **Save and send**. The estimate gets its number, such as **EST-1001**, and can no longer be changed. With e-mail set up, **Send to the customer** e-mails it with its PDF; otherwise copy the **Link for the customer** from its page.
3. The customer opens the link, reads the estimate, and types their name to **Accept** it, or **Decline** it. If they answer by phone or e-mail, use **Mark accepted** or **Mark declined** on its page. **E-mail it again** sends it once more, and **Cancel the estimate** cancels it.
4. **Make the invoice** puts the estimate on a draft invoice; **Invoice the deposit** makes a deposit invoice first. Check the draft and issue it.

To group the lines, add a **Section heading** line: the lines under it are its section. For a service you bill each month, quarter or year, set the line to **Recurring**. Recurring lines are shown under the one-time total and are never on the invoice of the estimate.

To have the customer sign online and to get an agreement from the recurring lines, send it as a [proposal](proposals.md).

To bill a large job as it goes, use **Invoice in part** on the estimate's page: enter the percent of each line done (for example 30), and click **Invoice these percents**. A draft invoice bills that share; the card shows how much of each line is invoiced, and no line can be billed past 100%. Voiding one of these invoices makes its share billable again.

To change a sent estimate, click **Revise**: you get a copy to change, sent as **EST-1001-2**, and the old one is canceled; its page then offers **Open the revision that replaced it**. An estimate nobody answered expires the day after **Valid until**. How long estimates are valid by default is set under **Settings** → **Commerce** → **Invoicing**.

### Quotes with options, recurring services and labor

An estimate can be a full quote. On each line, **Quote options** (the sliders button) lets you:

- tick **Optional** so the customer chooses whether they want it, and **Included** to offer it already chosen; on a **Section heading** line it makes the whole section optional;
- make a **Recurring** line billed **Monthly**, **Quarterly** or **Yearly**, for a number of months;
- make a **Labor** line for a **Work role** (and a **Stage**): with Rates on, its hourly price comes from the rate cards for the customer. Type another price to override it; clear it to take the card's price again;
- type the **Unit cost**, if you may see costs. The customer never sees it;
- on a section heading, choose what accepting makes of the section, such as **Project**, or **Order** for a section of products when the store takes orders.

When the margin or discount of a quote crosses what **Settings** → **Commerce** → **Invoicing** → **Estimate approval** allows, it can't be sent yet: click **Submit for approval**. An approver (with Approvals on, the people its policy names; or anyone with **Approve estimate margins** on the estimate's page) approves or rejects it. Withdrawing the approval request makes the quote a draft again; submit it again when it is ready. Once approved, send it as it is; changing what it sells, its lines or its prices asks for approval again. If you can't see costs and choose another product for a line, the line no longer has a cost, so the quote asks for approval. A line with a price but no cost always asks for approval, since its margin is unknown, and so do optional lines that would bring the margin below the lowest allowed if the customer chose them. People who may see costs see a **Margin** card on its page.

The customer opens the link, ticks the options they want, clicks **Update totals** to see the new totals, types their name and clicks **Accept**. The **Accepted** card of the estimate's page shows who accepted it and a fingerprint (SHA-256) of what the estimate said then.

When the quote is accepted, each section that names what it becomes is made into it once, such as a draft order with the section's products. The estimate's page and its document show what each section comes to, in the estimate's currency, under the section. The **Sections** card of the estimate's page shows what each section became, with a link to it, and lets you **Convert** a section or **Try again** if it failed, saying why it failed.

A section of products becomes a draft order for the customer, as if you made it on the draft order page: one line per product, in the same quantity, at the price the customer accepted (less the discounts), in the estimate's currency, held in stock like any order. The order notes which estimate it came from. Send it to the customer to pay: the estimate's invoice leaves that section out, and its history says which order it is on. A section can't become an order when it is on an invoice already, has recurring lines, lines that aren't products, part units, or no e-mail address for the customer; the card says which. When the card says a section is on neither an order nor an invoice, try the order again, or bill the section with **Invoice in part**. When the order is canceled or deleted later, the estimate still counts the section as ordered: to bill it after all, add its lines to an invoice by hand.

To quote a sales opportunity, open it and click **Create quote** in its **Quotes** card. The quote is made for the opportunity's account and linked to it; the opportunity shows the one-time and monthly amounts of its accepted quote, or else of its newest open one. Its **Forecast category** (Pipeline, Best case, Commit or Closed) is set on the opportunity.

## Draft orders and quotes

<YouTube video="invoicing-sending-and-payments" title="Video of the invoices made for orders" start={307} end={349} />

With **Orders** on, **Send invoice** on a draft order issues a numbered invoice from the order instead of the order's own e-mail. The buyer pays it from the invoice's **Pay this invoice** button, which opens the order's own checkout, so there is one amount to pay and one way to pay it; when they pay, the invoice is marked paid (anything the checkout adds, such as shipping, goes on a small debit note paid at the same time). A coupon the buyer uses at the order's checkout is credited on the invoice with its tax, and a gift card or store credit is recorded as a payment, so the invoice is settled. Canceling the order voids the invoice, and refunding it adds credit notes for what was given back (on the invoice, and on the shipping's debit note), with the tax the payment had for a part refund, so the invoice still shows as settled and isn't chased. On **My invoices**, an order's invoice has its own **Pay** button that opens the order's checkout; it can't be ticked and paid with other invoices. The order page says whether the invoice was e-mailed, or only made because e-mail isn't set up, so you know to share its link. With **Invoicing Estimates** on, **Send quote** sends an estimate instead: the buyer accepts it on the estimate's page and goes straight to the order's checkout, and once they pay, the estimate shows **Invoiced**. The order's **Invoice** links open the invoice.

## Orders paid on account

When a customer checks out on account terms (or pays later) and the whole order goes on their account, the order gets a numbered invoice automatically, with the order's lines, shipping, discounts and tax, billed to their account. It is the same debt, not a second one: paying the invoice pays the order's balance. If the invoice's total doesn't match the order's (for example because tax came out differently), it is left as a draft under **Commerce** → **Invoices** for you to check and issue.

A subscription paid with **Pay later** is invoiced for its first period when the customer checks out, and again at each renewal: when a period ends and the next one's balance is recorded, an invoice for that period is issued automatically for the same balance, so paying the invoice pays the renewal. When the subscription was bought in an order, the first period is on the order's invoice. Anything else bought with Pay Later or on account terms outside an order, such as a membership, gets an invoice the same way.

## Ask the AI assistant about invoices

<YouTube video="invoicing-settings-and-automation" title="Video of the Invoicing tools of an AI profile and an answer in the admin chat" start={262} end={304} />

With AI on, open an AI profile's **Capabilities** tab and, in the card **Agents and tools**, tick the tools of the category **Invoicing**, or use **Select All in Invoicing**. The assistant can then find an invoice and read it in full (for example *which invoices are overdue?*), sum up what customers owe and how late it is (**Summarize receivables**), draft an invoice or an estimate, issue an invoice, approve or reject one waiting for approval, void or write off an invoice, record a payment, preview and issue a credit note, send an estimate, a reminder or a statement, convert an estimate to an invoice, and pause or resume a recurring invoice plan. The person chatting needs the same permissions as on the pages, such as **View invoices**, **Create invoices and change drafts**, **Issue invoices** or **Record invoice payments**. Preview tools show what a credit note, or a void, write-off or payment, would do before anything is changed.

## Approve large invoices

<YouTube video="invoicing-settings-and-automation" title="Video of approving large invoices" start={165} end={215} />

To have large invoices approved before they go out, set **Approve invoices from** under **Settings** → **Commerce** → **Invoicing** (for example 1000; 0 means every invoice). Such an invoice is not issued when you click **Issue**: click **Submit for approval** on its page instead. Someone with the **Approve invoices** permission, other than you, then opens it and clicks **Approve and issue**, or enters a reason and clicks **Reject**, which makes it a draft again with the reason shown.

## Revise an invoice

<YouTube video="invoicing-credit-notes-and-corrections" title="Video of revising an invoice" start={239} end={277} />

To change an invoice you issued that nothing was paid on, click **Draft a revision** on its page. A copy opens in the editor: change it and click **Save and issue**. The new invoice gets its own number, and the old one is voided in the same step with *Replaced by* and a link; each shows the other. If something was paid or credited on it, correct it with a credit note instead.

## Bill expenses and time

<YouTube video="invoicing-billing-time-expenses-and-usage" title="Video of keeping a charge to bill later and billing charges and time on an invoice" start={88} end={227} />

With **Invoicing Billing** enabled:

- **Commerce** → **Unbilled charges** keeps what you will bill a customer later: click **Add a charge**, choose the customer, describe it, and enter the quantity, your cost and a **Markup (%)** (for example 10 to pass an expense on at cost plus 10%). Pick its **Currency** (from the currencies Products manages, when it manages some) and its **Tax category** from the list of tax categories; **Default** leaves the tax to the invoice's own rules.
- On a draft invoice's page, the **Unbilled work** card lists the customer's unbilled charges: tick them and click **Add the charges chosen**. With Time Tracker on, choose a person, the days and the **Rate an hour**, click **Find time**, and add the hours you want to bill.

A charge or hours on an invoice are billed: they aren't offered again, and billed time can't be changed in Time Tracker. Taking the line off the draft, deleting the draft or voiding the invoice makes them unbilled again. A recurring plan can bill the customer's charges on each run: tick **Also bill the customer's unbilled charges**.

## Review and post billing

**Commerce** → **Billing review** is where the work you will bill waits: approved time, rebillable expenses and charges entered by hand. What an agreement itself bills (its recurring charges, overage and milestones) goes on invoices through [Agreement Billing](../administration/agreement-billing.md) instead. Filter by customer, agreement, project, period, source or state, then for each item or for the ones you tick:

- **Approve** it for the next posting.
- **Adjust** the quantity, description or (with **Adjust billable rates**) the price, with a reason; the item keeps what it was before and after.
- **Mark non-billable** to take it off the bill, or **Defer** it to a later day; **Reopen** puts it back in the queue.

For the items you tick, choose the action from the list's **Actions** menu. **Mark non-billable**, **Defer** and **Reverse** open a dialog for an optional **Reason**, kept in each item's history; click **Continue** to run the action.

Click **Post to invoices**, choose the day in **Post work up to**, and the approved items up to that day go on draft invoices: one per customer and currency, split further when the customer's billing profile says so (by agreement, by project or by subject). Posting again never bills an item twice. Before an invoice is issued, **Reverse** takes an item off it and back to the queue.

**Commerce** → **Billing posting rules** approves the items of a source you trust automatically, up to an amount, and can post them at once. A rule that posts at once leaves an item in the queue until the cut-off day of the settings reaches it, so you can still change or defer it until then.

## Invoices in other currencies

With **Exchange rates** on and a reporting currency set (see [Exchange rates](exchange-rates.md)), an invoice issued in another currency records the rate of its issue day, and reports on invoices can total in your reporting currency.

## Bill usage

<YouTube video="invoicing-billing-time-expenses-and-usage" title="Video of usage meters and recording usage" start={227} end={320} />

To bill customers for what they use, such as API calls, seats or storage:

1. Under **Commerce** → **Usage meters**, click **Add usage meter**. Give it a **Name** (printed on invoices), a **Code** (such as `api-calls`), a **Unit** (such as calls) and choose how **A period's usage is** worked out: added up, the most at once, or the latest reading. Click **Save**.
2. Record usage. Your systems usually send it through the commerce API; you can also click **Usage** on the meter, choose the customer, enter the quantity and when, and click **Record**. Give an **Event ID** to make sure a retry is never counted twice.
3. On the customer's recurring plan, in the **Usage** card, choose the meter and enter the price tiers: for each, the quantity it goes **Up to** and the **Price of each**, leaving the last tier's limit empty. Choose **Graduated** to price each band at its own price (the first 1,000 at one price, the next at another), or **Volume** to price all of it at the price of the tier it reaches. **Add tier** adds another tier and **Add usage charge** another charge; the trash button removes one. A charge without a meter and a tier without a price are left out when you save.

<YouTube video="invoicing-recurring-invoices" title="Video of billing usage on a recurring plan" start={198} end={235} />

Each run bills the usage of the period that just ended, from the previous run up to the day before, so the first run bills none. A plan that bills only usage makes no invoice for a period with no usage.

## Late fees

<YouTube video="invoicing-late-fees-and-statements" title="Video of late-fee policies, charging a late fee and keeping someone out of late fees" start={80} end={233} />

With **Invoicing Collections** enabled, **Commerce** → **Late fees** holds the policies that charge customers who pay late. Each late fee is a separate **debit note**, numbered like an invoice and linked to the overdue invoice; the invoice itself never changes.

1. Click **Add late-fee policy** and give it a name.
2. Choose whether **Each fee is** a fixed amount or a percent of what is still due, and enter it.
3. Set the **Grace days** after the due date before the first fee. For a monthly fee, set **Repeat every (days)** to 30, and optionally **Most fees** and a **Cap** on the total.
4. Optionally, set a **Minimum balance** below which no fee is charged, tick **Tax the fee** if late fees are taxed where you are, and tick **E-mail each fee to the customer**.
5. Click **Save**.

Fees are charged automatically every hour. An overdue invoice's page lists its late fees and has **Charge the late fee due now**; a debit note's page links to the invoice it charges a fee on. To spare one invoice, tick **No late fees** in its editor. To spare a customer altogether, open their account or customer page and tick **Charge no late fees** (and **Send no payment reminders** to stop reminders too) under **Reminders and late fees**, then click **Save**. A late fee can be voided or credited like any invoice.

## Send a customer their statement

<YouTube video="invoicing-late-fees-and-statements" title="Video of showing and e-mailing a customer statement" start={233} end={285} />

With **Invoicing Collections** enabled, **Commerce** → **Statements** prints a customer's statement:

1. Choose the customer (a user, customer or business account).
2. Choose **The invoices still owed, with how late each is**, or **What was charged and paid in a period** and its dates.
3. Click **Show the statement**.
4. Click **Download PDF**, or **E-mail** it (to the address on their latest invoice, or one you type).

A statement of a period starts with the balance brought forward, lists every invoice, payment, credit and refund in the period with the balance after each, and ends with the balance due (or the credit the customer holds). Each currency has a statement of its own.

## Recurring invoices

<YouTube video="invoicing-recurring-invoices" title="Video of recurring invoices: the plans list, the schedule, who and what it bills, starting the plan, pausing, resuming and canceling" start={84} end={352} />

With **Invoicing Recurring** enabled, **Commerce** → **Recurring invoices** lists the plans that bill a customer on a schedule, such as monthly hosting or a yearly support contract.

1. Click **New recurring plan** and give it a name.
2. Under **Schedule**, choose how often it repeats (every so many weeks, months or years, counted from **Starts**), and, if it should stop, **Ends** or **Number of invoices**. A **Custom schedule** takes a recurrence rule, such as `FREQ=MONTHLY;BYMONTHDAY=-1` for the last day of each month.
3. Choose what **Each run** does: make a draft for you to check, issue the invoice, issue and e-mail it, or issue it and charge the customer's saved payment method.
4. Choose who it bills and add the lines. Write `{{ period.month }} {{ period.year }}` in a line, such as `Hosting {{ period.month }} {{ period.year }}`, to print the month each invoice bills; `{{ period.start }}` and `{{ period.end }}` print the first and last day.
5. Optionally, set a **Price rise (%)**, such as 5% every 12 runs.
6. Click **Save**, then **Start the plan** on its page. A plan can be saved unfinished, but it starts only once it has at least one line and someone to bill.

The plan's page shows its next runs and every run it made, with a link to each invoice. Runs happen on their own; **Run what is due now** makes the invoices due today at once. A run that can't issue its invoice (for example, with no one to bill) keeps the draft and shows as **Failed** with the reason, and the plan carries on with its next run. A plan that starts in the past catches up the runs it missed when it next runs, up to 12 runs at a time.

**Pause** stops the runs; **Resume from today** carries on, without invoicing what was missed while paused. **Cancel the plan** stops it for good; the invoices it made stay as they are. A change to a running plan applies to the runs after it.

## See how invoicing is doing

<YouTube video="invoicing-settings-and-automation" title="Video of the invoicing reports" start={304} end={342} />

With **Reports** enabled, **Reports** → **Commerce** has six invoicing reports. Each shows amounts per currency.

- **Receivables aging**: what customers still owe today and how late it is, from not due yet to over 90 days.
- **Invoice register**: every invoice issued in a period, with what was paid and what is still due.
- **Payments collected**: the payments received toward invoices in a period, by method, and the refunds.
- **Invoiced sales by customer** and **Invoiced sales by item**: what was invoiced in a period, less credit notes.
- **Invoiced tax summary**: the tax invoiced per tax and rate, less what credit notes gave back.

Pick the period at the top of a report; it starts on the last 30 days. To build your own report or export, use the **Invoicing** data source in the Report Builder or a data pipeline.

## Privacy requests

When you download or erase a customer's data under **Commerce** → **Customers**, their invoices and credit notes are included: those billed to them, to their account on the site, or to their e-mail. Invoices billed to a business account stay the business's. Erasing removes the customer's name, e-mail, phone and addresses from their invoices, but keeps the invoice numbers, amounts, dates and tax ids and the PDFs that were issued, because a business must keep its invoices. The invoice then shows **No name kept** as who it was billed to.

## Move invoices to another site

<YouTube video="invoicing-settings-and-automation" title="Video of moving invoices to another site with a deployment plan" start={342} end={394} />

Under **Tools** → **Deployments** → **Plans**, add the **Invoices** and **Credit notes** steps to a plan to take every invoice and credit note to another site. Leave **Also export the transactions the invoices posted** ticked on the Invoices step, so what customers owe comes along and open invoices can be paid on the other site. Issued invoices keep their numbers there. An open invoice that arrives without its transaction says **Payments are not available on this site** on its page, and customers see no way to pay it until the transaction is imported. An invoice the other site already issued is left as it is, and one whose number the other site already uses is not imported. New invoices on the other site skip the numbers that came in.

## Connect another system

With **Invoicing API** enabled, an accounting or back-office system with an API token can list, create, issue, send and void invoices, record payments taken elsewhere and download PDFs, and a signed-in customer's app can show them their invoices. A developer sets it up; see [Invoicing](../../modules/invoicing.md#api).

## Related pages

- [Transactions](transactions.md): the balances invoices post.
- [Payment Terms](payment-terms.md): when invoices are due.
- [Document Templates and Number Series](document-templates-and-number-series.md): how invoices look and how their numbers are written.
