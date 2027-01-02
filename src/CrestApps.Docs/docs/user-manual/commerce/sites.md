---
sidebar_label: Selling Sites
title: Selling Sites
description: "Sell websites as a subscription, let customers watch their site being created, and fix sites that could not be created."
technical_manual:
  - modules/subscriptions
  - modules/checkout
---

With **Selling Sites**, a subscription plan sells a whole website. The buyer names their new site and its administrator during checkout, pays, and gets a running site of their own a minute or two later. The site keeps running for as long as their subscription is current.

Creating a site happens after the purchase, in the background, so a slow or failed setup never loses a sale: the customer always has a record of what they bought, and a site that could not be created is retried and, if needed, handed to an administrator.

| | |
| --- | --- |
| **Menu** | **Subscriptions** → **Site Provisioning (administrators)**, **Subscriptions** → **My Sites (customers)** |
| **Permission** | Manage subscriptions (Site provisioning), Manage own subscriptions (My Sites) |
| **Feature** | Subscriptions - Sites, on the main (default) site or on a parent site |

<AskYourAdmin />

<YouTube video="commerce" title="Narrated video of selling a site: the checkout, payment, the site being created, and Site provisioning" start={231} end={305} />

This video shows how to set up a plan that sells a site, the buyer signing up, My Sites, Site provisioning, and the statuses:

<YouTube video="selling-sites" title="Narrated video overview of selling sites" />

## Set up a plan that sells a site

<YouTube video="selling-sites" title="Video of setting up a plan with Tenant Onboarding" start={78} end={125} />

A site plan is an ordinary [subscription plan](subscriptions.md) with the **Tenant onboarding** part added.

1. Open **Design** → **Content Definition** → **Content Types** and edit your plan type, or create one as described in [Subscriptions](subscriptions.md#create-a-plan-type).
2. Click **Add Parts**, tick **Tenant onboarding**, and save.
3. Open a plan of that type. In **Tenant onboarding**, pick the **Recipe** the new site is set up from, for example a blog or an agency site. It is required.
4. Set the price and billing terms as for any plan, then click **Publish**.

When a customer signs up for that plan, the checkout adds a **Your new site** step:

<YouTube video="selling-sites" title="Video of the buyer signing up and the Your new site step" start={125} end={183} />

| Field | What it does |
| --- | --- |
| **Site name** | Letters, digits, and underscores, starting with a letter, at most 63 characters. It identifies the site and cannot be changed later. It must not already be taken, including by a site another customer bought that is waiting for its payment, and a few names, such as *CON*, *NUL* or *wpad*, are reserved. |
| **Site title** | What visitors see. The customer can change it at any time. |
| **URL prefix** | The part of the address after your domain, for example *contoso* for a site at your-domain/contoso. It must not belong to another site. |
| **Custom domains** | Optional domain names the site answers on, separated by commas, such as *contoso.example.com*. They must not belong to another site. |
| **Site template** | Shown only when more than one template is available. It starts on the plan's recipe. |
| **User name**, **Email**, **Password**, **Confirm password** | Under **Site administrator**: the account the customer signs in to their new site with. When the customer comes back to this step, **Password** can be left blank to keep the one already entered. |

Everything the customer can fix is checked on this step, before they pay: a taken name, a domain or prefix that belongs to another site, or passwords that do not match. See [Checkout](checkout.md) for the rest of the purchase.

### Choose the database new sites use

New sites are created on the database chosen on the **Tenant onboarding** tab of **Settings** → **Subscriptions** (permission **Manage subscriptions settings**). The buyer never chooses it.

| Field | What it does |
| --- | --- |
| **Database for new sites** | Every site sold is created on this database. **Sqlite (a file per site)**, the default, needs no database server. |
| **Connection string** | Required for every provider except Sqlite. It is stored encrypted and never shown again: leave it blank to keep the one already saved, unless you change the database. Each site gets its own table prefix, derived from its name. |
| **Schema** | Optional. Leave blank to use the provider's default. |

### Sell sites from a parent site

When your platform administrator made your site a [parent site](../administration/tenant-hierarchy.md), the sites you sell are its child sites. Selling them is simpler:

- On the plan, **Tenant onboarding** asks what the **Site starts from** and, if you want to limit what its people can turn on, for a **Feature profile**. You choose from what the platform administrator allows.
- **Limits** on the same card say how much a site may use, such as 5 staff accounts. The people of the site see them under [Plan and Usage](../administration/plan-and-usage.md).
- There is no database and no domain to set up under **Settings**. Each site gets an address below your own.
- The **Your new site** step asks for these fields:

| Field | What it does |
| --- | --- |
| **Site name** | What visitors see. It can be changed at any time. |
| **Address** | The first part of the site's address. It is suggested from the name, and must be free. |
| **Name**, **E-mail** | Under **Site administrator**: who runs the site. There is no password: once the site is ready, this person gets an e-mail to choose one. |

Your site must be able to send e-mail, or nobody can be invited. If an invitation fails, **Site provisioning** says so and tries again. You can also send it yourself from the site's **Site administrator** page.

Two buyers can't pay for the same address at the same time. The second one is told to choose another address, and isn't charged.

### Start from a ready store

A new parent site can be made into a store that sells sites in one step.

1. Go to **Tools** → **Recipes**.
2. Select **Run** next to **Site seller store**. If you sell training sites, choose **Training site seller store** instead.
3. Open **Commerce** → **Set up your store** and follow its steps. Enter the keys of your payment provider first.
4. Buy a site in test mode, as a customer would.

Run it on a new site only: it replaces the home page and the theme.

You get three monthly plans with a **Plans** page, late-payment notices, backups, and the roles **Site operator** and **Site support** for your people. Two things are only examples, and no site is sold for real money until you have decided them:

- **The prices.** Plans with an example price are marked **Example price** in the list of plans. Open each one and change the price, or check **This is the price I sell it at**. Then publish it.
- **The texts that buyers accept.** See [Ask buyers to accept your terms](#ask-buyers-to-accept-your-terms).

## Ask buyers to accept your terms

Enable **Subscriptions - Site Terms** to have everybody who buys a site accept your terms of service, privacy notice and data processing terms.

1. Go to **Content** → **Waivers** and select **Add waiver**. Add one for each text.
2. Under **Signing**, check **Tick a box to agree**. Under **General**, check **Ask for it only where it is needed**.
3. Enter the text, such as the one your lawyer gave you.
4. Under **Site sales**, check **People who buy a site accept this text**.
5. Once the text is final, check **The text above is approved for live sales**, and select **Save**.

Until every such text is approved, the list shows **Not approved for site sales**. You can try everything with test payments. With live payments on, no site can be bought and no plan that sells one can be published.

Buyers find the texts on the **Your new site** step, and can't continue without accepting them. To see who accepted what, and the exact text, open **Signatures** on the text's row.

**When you change a text**, everybody who has a site is asked to accept the new version the next time they sign in, and before they can open **My sites**. They can choose **Not now** and still pay or cancel. For a small change, such as a typo, clear **Everyone signs the new version again**, and nobody is asked. In both cases, the new text needs the approval check again: clear it while the text waits for approval.

Customers read what they accepted with **Terms you accepted** on **My sites**.

## My Sites (for customers)

<YouTube video="selling-sites" title="Video of My Sites" start={183} end={201} />

**My sites** lists every site the customer bought, and opens the ones that are ready.


| Badge | What it means |
| --- | --- |
| **Being created** | The site is paid for and is being set up. |
| **Retrying** | The last attempt failed and another one is scheduled. Nothing for the customer to do. |
| **Ready** | The site exists. Click **Open** to go to it and sign in with the administrator account entered at checkout. |
| **Suspended** | The site is not running, because its subscription isn't paid or has ended, or because you suspended it. **See subscription** opens the customer's subscriptions, where an overdue payment can be paid. |
| **Needs help** | The site could not be set up. The page says *We could not finish setting this site up. Please contact support.* |

Each row also shows the **Site name** and when it was **Bought**. While a site is still being created, the page notes that a new site usually takes a minute or two to appear; reload the page to see its progress.

## Site provisioning (for administrators)

<YouTube video="selling-sites" title="Video of Site provisioning and Retry now" start={201} end={241} />

**Site provisioning** lists every site that has been bought, with the job that creates it. Use it to spot sites that could not be created and to try them again.

| Status | What it means |
| --- | --- |
| **Waiting** | Paid for and waiting to be created. The site checks for waiting jobs every minute. |
| **Being created** | Being created right now. |
| **Created** | The site exists and the customer can sign in. |
| **Retrying** | The last attempt failed and another is scheduled, with a longer wait after each failure. |
| **Needs attention** | The site was refused before anything was set up, for a reason only you can change, such as a prefix that was reserved after the customer paid. It is checked again every hour, and given up by itself only once its subscription has ended. The row shows since when it needs attention. See [A site that needs attention](#a-site-that-needs-attention). |
| **Waiting for payment** | Bought with Pay Later or a bank transfer, and created once it is paid. See [Check a job waiting for its payment](#check-a-job-waiting-for-its-payment). |
| **Abandoned** | Creating the site failed 5 times, so it is no longer retried. The customer has paid and has no site, so a person needs to act. A job is also abandoned when staff give it up with **Abandon site**, or when the subscription the site was bought with ended before the site was built; its error then says so, and the site name is free again. |

Each row shows the site name, its status, the **Owner**, when it was **Bought**, the number of **Attempts**, and the last error in red when there is one.

- Use the status filter in the list header to show one status, for example **Needs attention** or **Abandoned**, or **Any status** for all.
- Use the pager at the bottom, and **Items per page** to show more or fewer rows.

### Retry a site

Use **Retry now** when a job is **Retrying** and you have fixed the cause, so you do not have to wait for the next scheduled attempt.

1. Fix the cause shown in the error, for example the database for new sites.
2. Click **Retry now** on the job. It is offered on **Waiting**, **Retrying** and **Needs attention** jobs; not on a job that is **Being created** or **Created**, and not on an **Abandoned** one, which can't finish.
3. In the confirmation, click **Retry now** to try creating the site immediately, or **Cancel**.

The page then says *The site was created.* or *The site was not created. The job's error says why, and it is tried again by itself.* When the subscription the site was bought with has ended, the job is **Abandoned** instead, and the page says so. A retry starts a fresh count of attempts.

:::warning[Abandoned jobs need a person]
For safety, the administrator password the customer entered is discarded once a job is **Abandoned**, so the site can no longer create it and **Retry now** isn't offered. Create the site by hand, give the customer its administrator account, then close the job as described below, or refund the purchase.
:::

### A site that needs attention

A job that is marked **Needs attention** was refused before anything was set up. The customer paid, and nothing goes on until you act. The error on the row says why.

- **Correct the cause**, for example the onboarding settings or the plan, then click **Retry now**. Without the click, the site is created at the next hourly check.
- **Create the site by hand**, then [mark the job as created](#close-an-abandoned-job). When you give it the name the customer chose, the job's error says that the name is already in use until you mark the job.
- **Give the site up** with **Abandon site**, as described below.

A workflow that starts with **Subscribed Tenant Failed Setup Event** is told once when a job starts to need attention, not every hour. **Retry now** tells it again only when the site is refused for another reason.

### Give up a site

**Abandon site** is offered on jobs that are **Waiting for payment** or **Needs attention**.

1. Click **Abandon site** on the job's row.
2. In the confirmation, click **Abandon site**.

The job becomes **Abandoned**, the site is not created, and its name, URL prefix and domains are no longer held for it. When a tenant with that name is there, such as one that an earlier setup left or a site you made by hand, the page says so: remove it under **Tenants**, or the name stays taken.

- **Nothing is refunded by itself.** If the customer paid anything, or a payment provider bills their subscription, the site is listed under **Commerce** → **Payment issues** (with the **Transactions** feature on) as **A paid order was not fully delivered**. The issue names no amount: look up what the customer paid, including renewals and gift cards, and what they already got back. Refund the rest as described in [Payments and refunds](payments-and-refunds.md), then mark the issue resolved. If you create the site after all, nothing is owed: mark the job as created and the issue as resolved.
- **The subscription goes on.** If the site was sold with one, cancel it under **Subscriptions** → **Agreements**.
- **A site that waits for its payment and is already paid for is not given up.** The page says so, and the site is created within a few minutes. This can happen when the payment was recorded while **Subscriptions - Sites** was turned off.
- **A site that exists is not given up**, such as one that somebody finished in its setup screen. If it is this customer's site, [mark the job as created](#close-an-abandoned-job). If it isn't, remove it under **Tenants** first.
- **What is still owed stays owed.** Cancel the balance on its [transaction](transactions.md) if the customer doesn't have to pay it any more.

### Check a job waiting for its payment

A site bought with Pay Later or a bank transfer waits for its payment and is created on its own once the site's transaction is paid, or once the installment plan the customer turned that balance into has received every payment. If the payment was recorded and the site still waits:

1. Click **Check for the payment** on the job's row.
2. In the confirmation, click **Check**.

The site is created when its transaction is paid or its installment plan is fully paid. Otherwise the page says no payment was found: record the payment on the site's transaction first. You can't release an unpaid site from here.

While it waits, the site's name, URL prefix and domains are held for it, so no other customer can buy them. If the subscription the site was bought with ends before the payment arrives (it expires, or it is canceled), the job is **Abandoned** and the name is free again; a payment that arrives after that does not create the site. If you know that the payment will never arrive, [give the site up](#give-up-a-site).

### Close an abandoned job

Once you have created the site of a job that is **Abandoned** or **Needs attention** by hand:

1. Type the site's address in **Site URL (optional)** on the job's row. The customer gets an **Open** button for it on **My sites**, and the site is linked to the customer's subscription, so it is suspended if they stop paying. Without the address, or when no site is found at it, you have to suspend the site yourself.
2. Click **Mark as created**, then click **Mark as created** in the confirmation box. The page warns you when the site is off, or could not be suspended or enabled as the subscription asks: do that under **Tenants**.

Type the whole address, such as `https://example.com`, or a path of your own site, such as `/bluebird`. The customer opens the site there. To give the address of a site that this job didn't create, such as one you made by hand, you need the permission **Manage tenants**. When a tenant that this job didn't create has the site's name, it can be this customer's site or not. The page then asks for the address, and takes one of your own store only when a site is there. It never takes the address of another customer's site.

The job becomes **Created**, and the customer sees the site as **Ready**. Only a job that is **Abandoned** or **Needs attention** can be marked as created.

### A site that exists but isn't recorded

Some errors mean that the site is there, but the customer can't see it yet. Don't create the site again.

| Error | What to do |
| --- | --- |
| *The site ... is set up, but nothing shows that this job finished it.* Somebody may have finished it by hand in its setup screen. | Under **Tenants**, check whether it is the site this customer bought. If it is, wait until the job is **Abandoned** (within three hours; **Retry now** starts the count again), unless it already **needs attention**, then type the site's address on its row and click **Mark as created**. If it isn't, remove it under **Tenants** and click **Retry now**. An **Abandoned** job has no such button: create the site by hand, then close the job as described above. |
| *The site ... was created, but it is disabled.* | Enable it under **Tenants** if it is meant to run. The next attempt records it. |
| *The subscription this site was bought with has ended, but the site exists and is not recorded with it.* | Under **Tenants**, check whether it is the site this customer bought. If it is, type the site's address on its row and click **Mark as created**, which suspends the site. See [Sites that stop after an upgrade](#sites-that-stop-after-an-upgrade) if you want to keep it on. If it isn't, decide under **Tenants** what to do with it. |
| *The site was created, but it could not be recorded with its subscription.* | Nothing while the job is **Retrying**: it is tried again on its own. Your administrator finds the cause in the log. Once the job is **Abandoned** and the cause is fixed, type the site's address on its row and click **Mark as created**. |

### Sites that stop after an upgrade

On a preview build used since 30 December 2026, a site could be created without being recorded, and it kept running when its subscription ended. After the upgrade these sites are recorded, and one whose subscription isn't current any more is suspended.

To see which sites that will be, before you upgrade:

1. Open **Subscriptions** → **Site provisioning**. The sites in question are **Retrying** or **Abandoned**, and their error says that the site name *is already in use*, or that the subscription *ended before the site was built*. Look the site up under **Tenants**: one that isn't there was really not created, and nothing happens to it. Note when each of the others was **Bought**.
2. Open **Subscriptions** → **Agreements** and show the status **Expired**, then **Paused**.
3. Open each of these agreements. Under **History**, compare when it **Started** with the times you noted, and compare the customer. The site bought at that time will be suspended.

A **Canceled** agreement still has paid time left. It becomes **Expired** within half an hour after that is over, and its site is suspended then, also one you kept on before.

To keep the site of an **Expired** agreement on, do one of these:

- **Before the upgrade:** once its job is **Abandoned** (within three hours), type the site's address on its row and click **Mark as created**. The upgrade leaves the site as it is.
- **After the upgrade:** once its job is **Created**, enable the site under **Tenants**. If the job is still **Abandoned**, click **Mark as created** on it first.

The site then stays on until its agreement changes again. Nothing is billed for it. If the customer pays again, or the agreement is **Paused**, click **Resume** on the agreement where it is offered instead: the site comes back on with it.

Nothing is deleted when a site is suspended.

## When a customer changes plan

Give the plans a customer may change between the same **Plan group** and the same **Recipe**. The three plans of the ready store have it already. Customers then find **Change plan** under **Your account** → **Subscriptions**, and you find it on their agreement; see [Change a subscriber's plan](subscriptions.md#change-a-subscribers-plan).

- The site gets the limits of the new plan when that plan starts: right away for a plan that costs more, at the end of the paid period for one that costs less.
- Nothing in the site is deleted. When it uses more than the new plan allows, for example 60 learners on a plan for 50, everyone keeps their place and the site only takes nobody new. The page says so before the customer confirms.
- The address, the content and the people of the site stay as they are.

## When the subscription ends

<YouTube video="selling-sites" title="Video of the statuses and what happens when the subscription ends" start={241} end={301} />

A sold site runs for as long as its subscription is current, including the period the customer already paid for after cancelling and the grace period after a failed payment. When the subscription is no longer current, the site is **disabled**: it stops serving visitors, but nothing is deleted. If the subscription becomes current again, for example when the customer pays a late renewal, the site is enabled again exactly as it was.

The customer gets an e-mail that says their site is suspended and, when a payment is overdue, a link to pay it. Write its text under **Settings** → **Commerce** → **Emails**, kind **Site suspended**.

When your store sells sites from a [parent site](#sell-sites-from-a-parent-site), the address of a suspended site shows visitors **This site is not available right now**, without a reason. Its customer follows **Sign in to see what you can do** on that page, pays what is overdue and gets an **Open your site** button. When you suspended the site yourself, they are asked to contact you.

A site you disabled yourself under **Tenants** stays off whatever the customer pays, until you enable it. The same goes for every site that was disabled before the upgrade to 3.0.0, including those disabled for a lapsed subscription: when such a customer pays, enable their site under **Tenants**.

## Tips and troubleshooting

- **Site provisioning or My Sites is missing.** **Subscriptions - Sites** can only be enabled on the main site. Ask your administrator to enable it there.
- **A job needs attention.** The customer paid and the site is refused until you act. See [A site that needs attention](#a-site-that-needs-attention).
- **A job is Abandoned.** Read the last error and fix the cause so the next sale does not fail the same way. Then create this customer's site by hand from the site management screens and [mark the job as created](#close-an-abandoned-job), or refund the purchase from **Commerce** → **Payments** (see [Payments and refunds](payments-and-refunds.md)).
- **The customer says their site disappeared.** Check their subscription under **Subscriptions** → **Agreements**. A site whose subscription expired or was cancelled is disabled, not deleted.
- **The Recipe list on the plan is empty.** Only setup recipes are offered. Ask your administrator which site templates are installed.
