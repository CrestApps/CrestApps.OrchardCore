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
| **Feature** | Subscriptions - Sites, available on the main (default) site only |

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

## My Sites (for customers)

<YouTube video="selling-sites" title="Video of My Sites" start={183} end={201} />

**My sites** lists every site the customer bought, and opens the ones that are ready.


| Badge | What it means |
| --- | --- |
| **Being created** | The site is paid for and is being set up. |
| **Retrying** | The last attempt failed and another one is scheduled. Nothing for the customer to do. |
| **Ready** | The site exists. Click **Open** to go to it and sign in with the administrator account entered at checkout. |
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
| **Abandoned** | Creating the site failed 5 times, so it is no longer retried. The customer has paid and has no site, so a person needs to act. A job is also abandoned when the subscription the site was bought with ended before the site was built; its error then says so, and the site name is free again. A job whose site exists, but is disabled or can't be shown to be the one it created, is abandoned at once, and its error says so. See [A site that exists but isn't recorded](#a-site-that-exists-but-isnt-recorded). |

Each row shows the site name, its status, the **Owner**, when it was **Bought**, the number of **Attempts**, and the last error in red when there is one.

- Use the status filter in the list header to show one status, for example **Abandoned**, or **Any status** for all.
- Use the pager at the bottom, and **Items per page** to show more or fewer rows.

### Retry a site

Use **Retry now** when a job is **Retrying** and you have fixed the cause, so you do not have to wait for the next scheduled attempt.

1. Fix the cause shown in the error, for example the database for new sites.
2. Click **Retry now** on the job. It is offered on **Waiting** and **Retrying** jobs; not on a job that is **Being created** or **Created**. An **Abandoned** job can't finish, so it is offered there only when [its site exists](#a-site-that-exists-but-isnt-recorded).
3. In the confirmation, click **Retry now** to try creating the site immediately, or **Cancel**.

The page then says *The site was created.*, or *The site was not created. The job is queued for another attempt.* When the job can't be tried again, it says *The site was not created, and the job was abandoned. The error on the job says what to do.* A retry starts a fresh count of attempts.

:::warning[Abandoned jobs need a person]
For safety, the administrator password the customer entered is discarded once a job is **Abandoned** after its last attempt, so the site can no longer create it and **Retry now** isn't offered. Create the site by hand, give the customer its administrator account, then close the job as described below, or refund the purchase.
:::

### Check a job waiting for its payment

A site bought with Pay Later or a bank transfer waits for its payment and is created on its own once the site's transaction is paid, or once the installment plan the customer turned that balance into has received every payment. If the payment was recorded and the site still waits:

1. Click **Check for the payment** on the job's row.
2. In the confirmation, click **Check**.

The site is created when its transaction is paid or its installment plan is fully paid. Otherwise the page says no payment was found: record the payment on the site's transaction first. You can't release an unpaid site from here.

While it waits, the site's name, URL prefix and domains are held for it, so no other customer can buy them. If the subscription the site was bought with ends before the payment arrives (it expires, or it is canceled), the job is **Abandoned** and the name is free again; a payment that arrives after that does not create the site.

### Close an abandoned job

Once you have created an abandoned job's site by hand:

1. Type the site's address in **Site URL (optional)** on the job's row. The customer gets an **Open** button for it on **My sites**, and the site is linked to the customer's subscription, so it is suspended if they stop paying. Without the address, or when no site is found at it, you have to suspend the site yourself.
2. Click **Mark as created**, then click **Mark as created** in the confirmation box.

The job becomes **Created**, and the customer sees the site as **Ready**. Only an **Abandoned** job can be marked as created.

### A site that exists but isn't recorded

The error *The site ... is set up, but nothing shows that this job finished it* means that the site is there and running, and that the customer can't see it yet. This happens to a site somebody finished by hand in its setup screen, and to a few sites sold with a preview version of 3.0.0 in which created sites weren't recorded; the others are recorded on their own after the upgrade. *The site ... was created, but it is disabled* means that somebody disabled the site before it was recorded. Don't create the site again.

1. Under **Tenants**, open the site and check that it is the one this customer bought: its name and address are those of the job.
2. On **Site provisioning**, finish the job:
   - **It is the customer's site.** Type its address in **Site URL (optional)** on the job's row and click **Mark as created**. The customer sees the site as **Ready**, and it is linked to their subscription.
   - **It is the customer's site, but disabled.** Enable it under **Tenants** if it should run, then click **Retry now**.
   - **It is another site**, such as one somebody tried the setup screen with. Remove it under **Tenants**, then click **Retry now**: the customer's site is created.

## When the subscription ends

<YouTube video="selling-sites" title="Video of the statuses and what happens when the subscription ends" start={241} end={301} />

A sold site runs for as long as its subscription is current, including the period the customer already paid for after cancelling and the grace period after a failed payment. When the subscription is no longer current, the site is **disabled**: it stops serving visitors, but nothing is deleted. If the subscription becomes current again, for example when the customer pays a late renewal, the site is enabled again exactly as it was.

A site you disabled yourself under **Tenants** stays off whatever the customer pays, until you enable it. The same goes for every site that was disabled before the upgrade to 3.0.0, including those disabled for a lapsed subscription: when such a customer pays, enable their site under **Tenants**.

## Tips and troubleshooting

- **Site provisioning or My Sites is missing.** **Subscriptions - Sites** can only be enabled on the main site. Ask your administrator to enable it there.
- **A job is Abandoned.** Read the last error and fix the cause so the next sale does not fail the same way. Then create this customer's site by hand from the site management screens and [mark the job as created](#close-an-abandoned-job), or refund the purchase from **Commerce** → **Payments** (see [Payments and refunds](payments-and-refunds.md)).
- **The customer says their site disappeared.** Check their subscription under **Subscriptions** → **Agreements**. A site whose subscription expired or was cancelled is disabled, not deleted.
- **The Recipe list on the plan is empty.** Only setup recipes are offered. Ask your administrator which site templates are installed.
