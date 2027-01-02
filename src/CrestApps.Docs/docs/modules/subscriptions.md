---
sidebar_label: Subscriptions
sidebar_position: 14
title: Subscriptions
description: Sell recurring subscriptions and onboard tenants in Orchard Core, with a multi-step checkout, pluggable payment methods, and a hardened Stripe integration.
---

| | |
| --- | --- |
| **Feature Name** | Subscriptions |
| **Feature ID** | `CrestApps.OrchardCore.Subscriptions` |
| **Category** | Subscriptions |
| **Dependencies** | `OrchardCore.Contents`, `OrchardCore.ContentTypes`, `OrchardCore.Title`, `CrestApps.OrchardCore.Users`, `CrestApps.OrchardCore.Products`, `CrestApps.OrchardCore.Checkout`, `CrestApps.OrchardCore.Receipts` |

The **Subscriptions** module lets you sell recurring plans built on ordinary Orchard Core content items. It adds a **`SubscriptionPart`** that turns a content type into a billable plan, a durable **subscription agreement** that outlives the purchase, and the lifecycle that keeps that agreement honest as payments succeed, fail, and stop.

Subscriptions owns no checkout of its own. Buying a plan runs through the [Checkout](checkout.md) framework exactly like any other purchase, so there is one path that takes money and one ledger that records it. That is what makes a subscription's revenue reconcilable against the payments the site actually collected.

<YouTube video="selling-sites" title="Narrated video overview of selling sites" />

## Features

This video shows the subscription screens in the admin:

<YouTube video="subscriptions" title="Video overview of subscriptions and memberships" />

The module ships several composable features:

| Feature | Feature ID | Description |
| --- | --- | --- |
| Subscriptions | `CrestApps.OrchardCore.Subscriptions` | Subscription plans, the durable agreement, its lifecycle, entitlements, and the admin and customer screens. Depends on the [Checkout](checkout.md) framework. |
| Subscriptions - Sites | `CrestApps.OrchardCore.Subscriptions.Tenants` | Sells whole Orchard Core sites, provisioning each from a durable job (default tenant only). |
| Subscriptions - Site Terms | `CrestApps.OrchardCore.Subscriptions.SiteTerms` | The buyers of a site accept the store's terms at checkout and when a text changes, and live payments stay closed until the texts are approved. See [Terms the buyers of a site accept](#terms-the-buyers-of-a-site-accept). |
| Subscriptions - Installment Plans | `CrestApps.OrchardCore.Subscriptions.Installments` | Payment plans for a customer: an optional down payment taken by card, then a fixed number of scheduled payments. Set up by an administrator, by another module, or by the customer at checkout. Does not require the Subscriptions feature. See [Installment Plans](installment-plans.md). |

Payment options are contributed by other modules rather than by dedicated Subscriptions sub-features:

- **Stripe** — enable the **Stripe** module (`CrestApps.OrchardCore.Stripe`). When it is enabled alongside Subscriptions, the Stripe payment method is wired into the subscription checkout automatically; there is no separate *Subscriptions - Stripe* feature to switch on.
- **Pay later** — enable the standalone **[Pay Later](pay-later.md)** module (`CrestApps.OrchardCore.PayLater`). It contributes an offline pay-later option to the checkout framework for both subscriptions and one-time purchases.

## The Subscription part

Set a content type's stereotype to **Subscription** and it gets both **`SubscriptionPart`** and **`ProductPart`**, added automatically and kept on the type. Attaching `SubscriptionPart` by hand sets the stereotype. Every plan is therefore a product, which [lists, filters and shows](#listing-your-plans) like any other. The part defines the recurring billing terms:

| Property | Description |
| --- | --- |
| `InitialAmount` | An optional one-time initial charge applied at signup (for example a setup fee). |
| `InitialAmountDescription` | The line-item label shown for that initial amount. |
| `BillingDuration` | The number of `DurationType` units in each billing cycle (for example `1`). |
| `DurationType` | The unit for the cycle — `Year`, `Month`, `Week`, or `Day` (for example `1` + `Month` = monthly). |
| `BillingCycleLimit` | Optional cap on how many cycles are billed before payments stop. |
| `SubscriptionDayDelay` | Optional number of days to delay the start of the subscription. |
| `TrialDays` | Optional free trial, in days, before the first cycle is billed. Not the same as a delayed start — see [Free trials](#free-trials). |
| `PlanGroup` | The name shared by the plans a subscriber can change between. Without it only the other prices of the same plan are offered. See [Changing plan](#changing-plan). |
| `Sort` | A stored order for the plan. A plan whose **Product** part has no **Position** is placed by it in a listing's **Recommended** sort. |

Each content item of that type becomes a purchasable plan, editable and securable like any other Orchard Core content.

## Listing your plans

Plans are listed by the [Product Listing](products.md#product-listing) feature, like any other product. There is no built-in plans page. To publish one:

1. Enable **Product Listing** under **Tools** → **Features**.
2. Create a **Product listing** content item (**Commerce** → **Product listings** or **Content** → **New** → **Product listing**), give it a title and a permalink such as `plans`, choose **Only these product types** and tick your plan content types.
3. Choose its default sort. **Recommended** orders the plans by the **Position** on their **Product** part (or their `Sort` value when they have none); *Price: low to high* is the other common choice.
4. Plans rarely need filters, so untick **Show filters** and **Let visitors change the sort**, then publish it.

Each plan shows its price with its billing period, such as *$10 / month*, and its **Sign up** button, or the price chooser when it offers [more than one price](#offering-more-than-one-price). To give each plan a page of its own with the same details, turn on **Show product details on the product page** in the type's Product part settings, and add an **Autoroute** part for a readable address.

The [Commerce starter](#getting-started-quickly) recipe sets all of this up, with a **Plans** page at `/plans`.

## Buying a plan

<YouTube video="commerce" title="Narrated video of a visitor signing up to a plan, and the Agreements screen" start={160} end={232} />

### Offering more than one price

A plan sold one way needs no choice, and the plan card is a single **Sign up** button. Attach the
**Product prices** part (see [Products](products.md)) and the same plan can be offered monthly and annually,
per seat, or for whatever the buyer thinks it is worth — the card becomes a chooser and the checkout is
started on the price they picked.

The choice is recorded on the checkout itself rather than carried in the request. That matters because a
checkout outlives the request that began it: the buyer can leave the payment page and come back, or have
their purchase completed by a provider notification with no browser involved, and either way they are
charged the terms they chose.


A plan is bought through the shared [Checkout](checkout.md), started from the **Sign up** button on any published plan. A plan with several prices shows them in **Choose your plan**, and the **Amount** and **Quantity** fields follow the chosen price: its amount, its limits, and only the fields it uses. The buyer has to fill in **Amount**, which starts empty for a price without an amount of its own. The button posts to `Subscription/Signup/{contentItemId}` with the antiforgery token, and only that post starts a checkout; each post counts against the same per-network limit as an order's pay link (`checkout-start-network`), and over it the buyer gets the plan's page below, with what they chose and when to try again. Opening `Subscription/Signup/{contentItemId}` as a link, from an e-mail, a bookmark or a link scanner, starts nothing: it shows the plan and its price with a **Continue to checkout** button, so a sign-up link sent before buttons were posts still works. For a price where the buyer names the amount, the posted amount is read with a dot as its decimal point, the way a number input always sends it, whatever the store's culture, or with the culture's decimal comma; an amount with a group separator, or anything else that is not a plain number, is refused with *400 Bad Request* and starts no checkout. The checkout resolves the plan, records what is being bought, and hands the customer to the ordinary checkout experience.

The plan itself contributes the charges: the recurring price and, when configured, a one-time setup fee. Those sit on a step that is never drawn — the customer already chose the plan, so there is nothing to ask them — but the charges are still billed. Other handlers contribute the steps that do ask for something:

| Step | Contributed when |
| --- | --- |
| Content | The plan's `SubscriptionPartSettings.ContentTypes` names content the subscriber must fill in. |
| Registration | The visitor is not signed in. It is hidden again the moment they are, including when they sign in on another tab midway through. |
| Site details | The **Subscriptions - Sites** feature is enabled and the plan provisions a site. |
| Payment | Always, and always last. |

The price comes from the plan through `IProductSnapshotResolver`, so a future pricing engine changes what is charged without changing the checkout. The invoice is built in the plan's own currency rather than a site-wide default, because an invoice built in one currency from prices set in another charges a number that belongs to a different currency. Amounts always come from the server-side invoice, never from anything the browser submitted.

### A plan that can't be sold

**Sign up** asks `SubscriptionPlanPricing` for the plan's price and recurrence before it starts a checkout. A plan the pricing seam can't price (typically no currency on the plan and no default currency on its content type), or whose price doesn't recur, gets a *This plan can't be bought right now* page instead, and a warning in the log names the plan and what to fix. Nothing is charged, and no account, agreement or site is created.

`SubscriptionPlanCheckoutHandler` also refuses to complete a subscription checkout whose invoice bills nothing that recurs, for a plan changed after its checkout began. The engine then rolls back every completing handler's writes, so nothing is handed out for a purchase that wasn't paid.

### Buying without an account

When the visitor is not signed in, the account step collects their details and the account is created **before** any money moves. The browser they bought with is signed in once the purchase completes there. When it completes without them, such as in the reconciliation sweep, the account is ready for their next visit. If the checkout fails, that account is deleted again — after verifying the password matches, so only the account this checkout created is ever removed. Creating it after payment would leave a paying customer with no account whenever account creation failed; leaving it behind on a failure would let a visitor accumulate accounts by abandoning checkouts.

Turn on **Allow guest sign-up** in the subscription settings to let somebody buy without creating an account at all.

## Receipts

Receipts come from the **Send Payment Receipts** feature of the [Transactions](transactions.md#payment-receipts) module, which sends one for every payment applied to a ledger transaction: an installment plan's payments, a Pay Later balance, or anything settled online or recorded by hand. A plan bought by card at the checkout is recorded on the payment ledger rather than as a transaction, and is not receipted by that feature.

## Admin management

Administrators get a **Subscriptions** admin area with two screens:

- **Agreements** — every durable subscription agreement, filterable by status. From an agreement's detail page an administrator can cancel it (immediately or at the close of the paid period), pause billing, and resume it. Every one of those actions goes through the lifecycle service rather than editing the record, so an administrator cannot race a gateway webhook or the nightly sweep, and each action is written to the agreement's own history.
- **My plans** — the matching customer screen, where a subscriber sees what they subscribe to and cancels it themselves. Cancelling there defaults to ending at the close of the period they already paid for, because they bought that time.

Payments, refunds, and outstanding balances live in the [Transactions](transactions.md) module rather than here, because they are not specific to subscriptions.

A **Subscription Summary** widget (`SubscriptionSummaryPart`) surfaces headline numbers on a page. Every figure it shows is read from the durable agreement and the payment ledger, never from checkout sessions, so an abandoned checkout is never counted as a subscriber or as revenue.

## The subscription agreement

A completed checkout used to be the only record that somebody had subscribed. That made every ordinary question expensive: who is subscribed right now, whose payment failed last night, what renews next month, and what should happen when a customer cancels.

Every recurring obligation a checkout settles now also creates a durable **subscription agreement**. A checkout session records how something was bought once; the agreement records what the customer is entitled to from then on, and it outlives the checkout.

An agreement carries who owns it, what it bills and on what cycle, the gateway's own identifier for it, the period the customer has paid through, when the next cycle is due, the lines that make it up, and a full event history. It is created only from payment attempts the checkout actually confirmed, so an unpaid checkout never grants an active subscription, and it is looked up by obligation before being created, so a checkout that completes twice never produces two agreements.

The status is one of `Active`, `Trialing`, `PastDue`, `Canceled`, `Expired`, `Paused`, or `Incomplete`. Whether a subscriber currently has access is a separate question from the status, and the agreement answers it: a cancelled agreement is still current until the paid period runs out, and a past-due one is current through its grace window.

A subscription bought with a promise to pay ([Pay Later](pay-later.md), a bank transfer) starts `Incomplete` and grants nothing until a transaction of its checkout is paid (`SubscriptionFirstPaymentTransactionHandler` then resumes it), unless the plan's product ticks **Deliver before payment**. Its first period starts when that payment arrives, not when the checkout completed, so a buyer on payment terms gets the whole period they paid for; the period the paid transaction records for the Pay Later renewal sweep moves with it, so the next cycle is invoiced when the new period ends. A period of such a subscription left unpaid past its due date marks it `PastDue` (`SubscriptionOverdueTransactionHandler`, which finds the subscription by its checkout first). Both handlers hold one rule: a subscription is past due while any transaction of its checkout is overdue and unpaid, a sign-up fee or a one-time item bought with it included, and paying one brings it back once none is. A subscription a payment gateway bills is not brought back this way: it fell past due because the gateway's renewal failed, and only the gateway's payment brings it back. Whether a subscription is billed offline is decided by its payment provider's **defers payment** capability (`OfflineSubscriptionBilling`), not by whether it has a provider reference: Pay Later and the other offline methods record a generated reference for every agreement they take.

### Transitions

Subscription state is edited from four directions at once: a gateway webhook, a nightly sweep, an administrator, and the customer. Every transition therefore goes through one service, takes a lock on the single agreement it changes, re-reads it inside that lock, and is idempotent.

| Transition | What it does |
| --- | --- |
| Record renewal | Advances to the next period and schedules the next bill. Reporting the same cycle twice advances it once, so a webhook and the sweep cannot skip a payment between them. |
| Mark past due | Starts the dunning window. A second failure inside the same window does not restart the grace clock. |
| Cancel | Stops future billing. At period end it keeps the paid-through date; immediately it ends access now. An agreement with no paid period ends at once whichever is asked for: a paused one, and an `Incomplete` one still waiting for its first payment. A past-due one canceled at period end keeps access only until its grace window ends. |
| Resume | Returns a paused or past-due agreement to active, and an expired offline agreement the customer did not cancel. One whose trial still runs, with nothing billed yet, goes back to `Trialing`, which raises **Subscription renewed** and resumes collection at the gateway as a return to active does. `SubscriptionTransitionRules.CanResume` is the rule, for the service and for the button on the agreement's page. Paying the overdue invoice of a past-due Pay Later agreement resumes it once no other invoice of it is overdue. An `Incomplete` agreement is started only by its first payment, never by the Resume button. |
| Resume a paused agreement | One this site bills itself (Pay Later, a bank transfer) whose period ended during the pause starts its next period on the day it is resumed, and is invoiced from then on; the time it was paused is not invoiced. One whose period still runs keeps it. A payment provider keeps the schedule of the agreements it bills. |
| Pause | Suspends billing without ending the agreement. An `Incomplete` agreement can't be paused: it bills nothing yet, and a paused one is what Resume starts. |
| Expire | Ends the agreement when the grace window elapses, or when the last of the agreed cycles ends. |
| A late payment | An agreement a gateway bills that expired because its grace window ended comes back when the gateway reports the payment, or when the customer pays on its card page: it goes back to `Active` with the period the gateway named, and everything that reacts to **Subscription renewed** runs, so its entitlements are applied again and a site bought with it starts again. One that was canceled, or that billed every cycle it was sold for, does not come back. |
| Resume an expired agreement | Only one this site bills itself (Pay Later, a bank transfer) that nobody canceled. Its invoices start again (`SubscriptionRestoredScheduleHandler`), but the time it was expired is not invoiced and uses up none of a fixed term's cycles: one whose period is over starts its next period on the day it is restored. One whose period still runs, or that was already invoiced for the current period, keeps that period and is next invoiced when it ends. When a trial ended while the agreement was off, its first cycle starts on the day it is resumed, and what is still owed for it, all or a part, falls due as long after that as before. Invoices issued before it expired are still owed. One that billed every cycle it was sold for is refused once its last period is over. |
| Sync from provider | Adopts the gateway's period, pending cancellation, and status. It will not revive an agreement cancelled locally, because that would start billing a customer who already left. |

The dunning grace period is the **Grace days** of **Settings** → **Subscriptions**, 7 by default and 0 to 90. It is read when a payment fails, so a change applies to payments that fail after it. A failed renewal is usually an expired card rather than a customer who left, so cutting access off the same night loses subscribers who would have paid, while never cutting it off gives the plan away.

A background sweep runs every thirty minutes. It expires agreements whose grace window has elapsed, canceled agreements whose paid period has ended, and those that have billed every cycle they were sold for, once the last one ends. It never charges anyone: a gateway-backed agreement is billed by the gateway, and an offline one is invoiced by its own provider's renewal path.

## Ask an assistant

<YouTube video="ai-agents-customers-accounts-and-billing" title="Video of asking the Subscriptions Agent about subscriptions" start={258} end={304} />

The **Subscriptions agent** lists subscriptions with their status in the chat, and pauses, resumes or cancels one. Tick it on the profile; the role needs **Access AI agent - Subscriptions Agent**.

## Renewals and cancellation

Who moves an agreement forward depends on who bills it:

- **A gateway** (Stripe) owns the schedule. Each cycle it bills arrives as a payment notification for a subscription cycle, and that notification records the renewal against the period the gateway named. The notification is delivered at least once and the renewal is idempotent, so a duplicate never advances twice.
- **An offline provider** (Pay Later) has no gateway to report anything. The lifecycle sweep advances any agreement whose provider has no gateway once its next billing date passes, and the Pay Later sweep records the debt for the new cycle. The two are independent: the debt exists whether or not the customer has paid the previous one, which is what lets an unpaid balance be chased.


Cancelling, suspending, and resuming all reach the gateway. That is worth stating plainly, because the
opposite failure is silent and expensive: an agreement marked cancelled here while the gateway keeps
charging the customer's card every cycle. Cancelling at period end asks the gateway to stop after the period
the customer has already paid for; cancelling immediately stops it now. Suspending an agreement suspends
collection at the gateway too, and resuming puts it back on the schedule.

The traffic only ever goes one way per change. A cancellation the gateway itself reported carries the
gateway as its source and is not sent back, so a subscription the gateway ended is not asked to end again.

:::note
A gateway that suspends collection still reports the agreement as **active** — pausing is not a status
there. A local suspension is therefore treated as a decision the gateway cannot express, and a later
notification saying "active" does not undo it. The same protection covers a local cancellation.
:::

A subscription does not end when checkout completes; it renews, can fall behind, and can be cancelled. The module tracks that afterlife from the payment gateway's notifications, so the site does not have to infer a subscription's fate from payments quietly stopping.

| Gateway notification | Effect on the recorded subscription |
| --- | --- |
| Cycle payment succeeded | The payment is recorded with **its own collection date**, and the subscription's expiration advances by exactly one billing cycle. |
| Cycle payment failed | The subscription moves to **Past due** and the date it first fell behind is recorded, so a dunning window can be measured from it. |
| Subscription updated | The status, paid-through date, and pending cancellation are adopted from the gateway — except where they would undo a local suspension or cancellation. |
| Subscription deleted | The subscription is marked **Canceled** with the cancellation date. |

Each recorded subscription carries a `SubscriptionLifecycleStatus` (`Active`, `Trialing`, `PastDue`, `Canceled`, `Expired`, `Paused`). Some deliberate rules:

- The expiration advances **from the previous expiration**, not from the moment the webhook was processed, so a renewal handled late never shortens the period the customer paid for.
- A cancellation scheduled for the end of the period keeps the paid-through date, so access is not revoked early.
- A status the adapter does not recognize leaves local state untouched rather than guessing, and a late-arriving payment failure never resurrects an already-cancelled subscription.
- Because payments now carry their own dates, revenue, tax, and product reports attribute a renewal to the month it was collected instead of the month the subscription started.

:::note
Grace-period enforcement, cancellation, pausing, and the revocation of whatever a plan granted are handled by the subscription agreement described above — an agreement that stops being current has its entitlements revoked by the same handler that applied them. The subscriber is told about an unpaid renewal by the notices below.
:::

## Changing plan

A subscriber moves from one plan to another under **Your account** → **Subscriptions** → **Change plan**, and staff do it for them from the agreement's page. Both go through `ISubscriptionPlanChangeService`: `GetOffersAsync` lists the plans, `PreviewAsync` says what a change costs and what it changes, and `ChangeAsync` makes the change that was confirmed.

**What is offered.** The other published plans with the same **Plan group** and the same currency, and the other prices of the plan itself. A plan that sells a site is offered only to a subscription whose site was made with the same recipe. A new plan brings no setup fee and no new free trial.

**When it starts.**

| The new plan | Starts | To pay today |
| --- | --- | --- |
| Costs at least what is left of the paid period | Now | The price for the days that are left, less what was paid for them |
| Costs less | At the end of the paid period | Nothing |
| Is billed on another cycle and costs at least what is left | Now, with a new period from today | The full price, less what was paid for the days that are left |
| Is chosen during a free trial | Now | Nothing; the trial keeps its end |

A change that waits for the end of the period is shown on the subscription with its date, and can be taken back until then. Another plan can be chosen only after that.

**What can't change.** A subscription that is not running and paid, one that ends with its period, one sold for a fixed number of payments, and one that bills several items. A provider that can't change a running agreement is refused too.

**Who is asked first.** When a gateway bills the agreement, the gateway is changed first (`ICheckoutRecurringPaymentProvider.UpdateRecurringAsync`) and the agreement only after its answer, so a refused card changes nothing. The change is recorded before the gateway is asked. When the answer is lost, `SubscriptionPlanChangeBackgroundTask` asks again with the same key until it is known what happened. Amounts shown for a gateway's agreement are the gateway's own, when it implements `ICheckoutRecurringChangePreviewProvider`. A confirmed page is valid for 30 minutes, and only while its amounts still hold.

An agreement this site bills itself gets a transaction for the difference and its next invoices at the new price. That transaction is an ordinary one: it is followed up like any other, and it does not make the subscription past due.

**What changes with it.** The entitlements are read from the new plan, what the old plan gave is taken away when the new one starts, and a [sold site](#limits-of-a-sold-site) gets the limits of the new plan in the same step. Nothing in a site is deleted when its use is above a new limit: it only stops growing, and the page says so before the subscriber confirms.

To say what a change means for something your module grants, implement **`ISubscriptionPlanChangeRule`**: `CheckAsync` leaves out plans that don't fit, and `DescribeAsync` adds a line to **What changes**.

The subscriber gets the e-mail `subscription-plan-changed` when the new plan starts. Its values are those of the notices below with `PreviousPlan` and `NextPayment`.

:::note[Cards that ask for a confirmation]
A change is refused when the bank wants the cardholder to confirm the payment (3-D Secure), because nobody is at the gateway's page at that moment. The subscriber first gives the card again under **Change card** and then changes the plan.
:::

## Notices to the subscriber

With the **Follow-ups** and **Email** features on, the subscriber is told by e-mail before something happens to their subscription. Each notice is a kind of follow-up (see [Follow-ups](follow-ups.md)), so the site turns it on or off and sets its days and its send window on **Settings** → **Follow-ups**, and its text is a template of **Settings** → **Commerce** → **Emails**. Without Follow-ups nothing is sent, and a subscription's life is the same.

| Notice | Follow-up kind | E-mail kind | Sent by default |
| --- | --- | --- | --- |
| Overdue subscription payment | `SubscriptionPastDue` | `subscription-past-due` | When the payment fails, and 3 days later |
| Last warning before an unpaid subscription ends | `SubscriptionGraceEnding` | `subscription-grace-ending` | 1 day before the grace window ends |
| Free trial ending | `SubscriptionTrialEnding` | `subscription-trial-ending` | 7 days and 1 day before the trial ends |

Two other e-mails need no Follow-ups: `subscription-site-suspended` (see [Selling sites](#selling-sites)) and `subscription-plan-changed` (see [Changing plan](#changing-plan)).

- The notices of a subscription are scheduled and stopped in the same unit of work as its change (`SubscriptionFollowUpScheduler`), and each one looks at the subscription again before it is sent (`SubscriptionNoticeHandler`), so a customer who paid a minute ago is not asked again.
- The e-mail is written in the language the customer bought in (`Subscription.Culture`), with dates in the site's time zone.
- The values of a template are `Subscription`, `SubscriberName`, `Amount`, `PayUrl`, `AccountUrl`, and `GraceEnds` or `TrialEnds`.
- `PayUrl` is the page where the subscriber puts it right without signing in: the card page below when a gateway bills the subscription, or the pay page of the overdue transaction when this site does. Links in an e-mail sent in the background need the **Base URL** of **Settings** → **General**; without it the e-mail goes without them.
- A subscription this site bills itself has a transaction, so its customer may also get the payment reminders of [Transactions](transactions.md). Turn off one of the two when you don't want both.
- The agreement's page shows its notices under **Follow-ups**, to people who may manage subscriptions.

### The card page

A subscriber whose card expired gives the gateway another one on `/subscriptions/card/{token}`, from the e-mail or from **Change card** and **Pay now** on their own subscriptions. The link is signed, works for 30 days and only for that one subscription; the page shows what the subscription is called and what it costs, never the card or the subscriber. The card is typed on the gateway's own page and never reaches the site. An unpaid renewal is charged right after, and a subscription that ended unpaid comes back.

It is offered when the provider of the subscription implements `ICheckoutRecurringPaymentMethodProvider` (see [Checkout](checkout.md#recurring-obligations)), which Stripe does. Opening the page and sending it are in the `subscription-card` [rate-limit group](commerce-rate-limits.md).

## Member-only access

A subscription that only records money is not much use to a site that wants to sell membership. **Entitlements** are what a subscription grants its owner while it is current.

Attach the **Subscription Entitlements** part to a plan and pick the roles a subscriber holds. Only someone who may assign roles to users (**Assign any role to users**) changes them; anyone else who edits the plan keeps the roles it has, and a save through the content API, an import, a restored version or an AI tool that adds a role is refused for them (`SubscriptionEntitlementPartRolesHandler`), also on a plan whose type doesn't have the part. A subscription never grants the administrator role (whatever the tenant named it), another system role, or a role that holds a security-critical permission such as managing users or roles or assigning roles (`IRoleGrantPolicy`); the editor doesn't offer them, and `RoleSubscriptionEntitlementApplier` skips them if a plan names one. A plan that names roles, none of which a subscription may grant, can't be bought: its sign-up page says the plan is unavailable, nothing is charged, and a warning in the log says which plan needs other roles. Subscriptions already sold keep renewing. The roles **Settings** → **Subscriptions** gives every account a subscription checkout creates follow the same rule. The entitlement lives on the plan rather than in a site setting because different tiers grant different things, which a single site-wide list cannot express. What the plan grants is copied onto the subscription when it is created, so editing the plan afterwards does not silently change what an existing subscriber was sold.

Roles already gate content, features, and permissions across Orchard Core, so putting a subscriber in a role makes every one of those gates subscription-aware without any of them knowing subscriptions exist.

The role is added when the subscription becomes current and removed when it stops being current — which is later than when it stops billing. A subscriber who cancels mid-cycle keeps the role through the period they paid for, and one whose renewal failed keeps it through the grace window. Removing it when access genuinely ends matters as much as granting it: a subscriber who stops paying and keeps the role keeps everything they were paying for.

The role goes through `IRoleGrantService`, which records the grant on the user by source (`Subscription`) and the subscription's ID. When the subscription ends, the role is removed only when nothing else still grants it, such as an active membership, and never when the user was in the role before the subscription granted it. `SubscriptionRoleGrantSource` reports the roles of current subscriptions made before grants were recorded.

To ask the question from your own code, inject **`ISubscriptionAccessService`**:

| Member | Returns |
| --- | --- |
| `HasEntitlementAsync(userId, kind, value)` | Whether the user currently holds that entitlement. Pass no value to match any of the kind. |
| `GetEntitlementsAsync(userId)` | Everything the user currently holds. |
| `GetCurrentSubscriptionsAsync(userId)` | The user's subscriptions that are current right now. |

Ask it rather than reading a subscription's status: status and access are not the same thing, and a status check locks out exactly the paying customers you least want to lose.

To grant something other than a role, implement two interfaces for your own kind and register them:

- **`ISubscriptionEntitlementSource`** reads what a plan grants from the version that was bought, when the agreement is made and again when its plan changes. A plan edited after the purchase changes nothing for those who have it.
- **`ISubscriptionEntitlementApplier`** gives or takes it. The subscription decides whether the entitlement is current; your applier decides what that means. It must be safe to run twice.

An applier that throws does not roll the transition back: the agreement's state is the fact. What failed is put in a work queue and tried again by `SubscriptionEntitlementBackgroundTask`, with the state the subscription has by then, until it succeeds. The site a plan sells keeps its own way in, because the entitlement names the site, which is known only once it is made.

## Reacting to what happens

The reactions a site owner wants when a subscription changes — welcoming a new subscriber, warning one whose
card was declined, asking a leaver why, telling a channel — differ from site to site. Hard-coding any of them
would be wrong, and a setting for each would never end, so the module raises workflow events instead.

| Workflow event | Raised when |
| --- | --- |
| **Subscription started** | A subscriber's first payment settles and the agreement is created. |
| **Subscription renewed** | A cycle is paid, including a recovery from past due. |
| **Subscription plan changed** | Another plan starts. It carries the plan before it in `PreviousPlanId` and `PreviousTitle`. |
| **Subscription past due** | A renewal payment fails and the dunning window starts. |
| **Subscription canceled** | The customer, an administrator, or the gateway ends the agreement. |
| **Subscription expired** | The grace window elapses, or the last of the agreed cycles ends. |

Each event carries the subscription id, title, owner, current and previous status, amount, the date access
runs through, and the grace end date. Events are correlated by the subscription id, so one workflow can wait
for a later stage of the same agreement — for example expiry after a past-due warning.

Only a genuine status change raises an event. A sweep or a provider sync that only moves dates raises
nothing, so a customer is not told their payment failed every time something touches their record.

## Getting started quickly

The **Commerce starter** recipe (under **Configuration** → **Recipes**) enables the suite, creates a `Member`
role, defines a **Membership Plan** content type carrying a price and an entitlement, publishes a `$10`
monthly plan that grants the `Member` role, and publishes a **Plans** page at `/plans` that lists it. It is a
starting point to edit rather than a production configuration: pick your own currency, price, and roles before
selling anything.

To sell sites, run [Site seller store](#the-site-seller-store-recipe) instead.

### Example prices

A plan that comes with a recipe can have an example price: `SubscriptionPart.PlaceholderPrice` holds the same amount as the price. While both are equal (`HasPlaceholderPrice()`):

- the plan can be bought in test mode, but `PlaceholderPricePaymentGate` refuses a payment for real money and says that nothing was charged
- the plan's editor warns, with the box **This is the price I sell it at**, and the list of plans shows **Example price**
- the **Decide the prices of your plans** step of the [setup guide](store-setup.md) stays open.

Changing the price, adding named prices or ticking the box decides it. Publishing the plan then clears `PlaceholderPrice`, so going back to the same amount later is a decision too.

A payment is for real money when the payment method charges in its live environment (`CheckoutGatewayModes.IsLivePayment`). One without a test mode, such as Pay Later, follows the others.

## Free trials

A recurring plan can start with a free trial. Set **Free trial days** on the plan and the gateway is told about it, so the gateway holds the schedule and starts billing when the trial ends.

That is deliberate: if the site simply did not charge and promised itself to start billing later, a restart would break the promise. It is also different from delaying the start of the agreement. A trial establishes the agreement now, with a payment method attached, so a trial converts into a paying subscriber without asking them to come back and buy again.

A subscription in a trial is `Trialing`, is treated as current, and grants everything the plan entitles the subscriber to. Nothing is collected at checkout and no cycle counts as billed, so a plan sold as "three cycles with a two-week trial" still bills three cycles. The first real cycle is due the moment the trial ends: a gateway bills it and reports the payment; an offline agreement is advanced by the lifecycle sweep and the first debt is recorded for that date.

A delayed start (`SubscriptionDayDelay`) is handled the same way. To the money they are the same thing: a payment method is attached now and billing begins later.

## Selling sites

<YouTube video="commerce" title="Narrated video of selling a site: the checkout, payment, the site being created, and Site provisioning" start={231} end={305} />

With **Subscriptions - Sites** enabled on the Default tenant or on a [parent tenant](tenant-hierarchy.md), a plan can sell a whole Orchard Core site. The customer names their site and its administrator during checkout, and gets a running site once they have paid.

The buying and the building are deliberately separate. Creating a tenant is slow, touches a database, and fails for reasons that have nothing to do with the buyer, so doing it inline in the request that completes the checkout means a slow recipe, a brief outage, or a deployment restart leaves somebody who paid with no site and nothing to retry.

Instead the checkout only records a **provisioning job**, and a sweep builds the site from it:

- Everything the customer can still fix is checked **before** payment. A name that is taken, a domain that belongs to another site, a URL prefix already in use: all are refused by the step editor while they can still change them.
- The administrator password is data-protected the moment it is captured, never rendered back into the form, and dropped once provisioning reaches a terminal outcome.
- Each attempt is claimed under a lock, so two nodes cannot build the same site twice, and a job stranded by a process that died is picked up again rather than left in limbo.
- A failure is recorded on the job **and logged**, with a growing back-off. After enough failures the job is **abandoned** rather than retried forever, because at that point the honest answer is that a person needs to look at it. The job keeps only the newest message, so the log is where the first attempt's reason — usually the real one — survives.
- A retry is judged on its own merits. Setup registers the tenant before it creates anything, so a failed attempt leaves the name behind in the running process; that residue is not treated as a name collision, or a job that failed once could never succeed. The tenant is saved with the id of the job that created it (`SubscriptionProvisioningJobId` in its settings), and only that job's retry takes it over: another buyer's job for the same name fails with *already in use* instead of inheriting the tenant's id. A leftover tenant saved before this was recorded, or by another purchase, is removed under **Tenants** before its job is retried.
- A job is claimed, and the outcome of its attempt saved, in units of work of their own, and the outcome is saved before its workflow event is raised. A process that stops in between raises the event on the task's first run after five minutes: until then the finished job keeps a `NextAttemptUtc`. An event can so be raised again, when the process stops while its workflows run. The site and the subscription's entitlement to it are saved together. While they can't be, the job is retried with the error *The site was created, but it could not be recorded with its subscription*. An attempt that fails after another one took the job over saves nothing.
- A site that was created is recorded even when the process stops in between. While a job's setup runs, the tenant also names the job as the one setting it up (`SubscriptionSetUpByJobId`), and Orchard Core saves that only with a site whose setup finished. The job's next attempt finds it (`TenantProvisioningFollowUp.InspectSiteAsync`), records the site and links it to the subscription, without setting it up again. When the subscription isn't current by then (ended, paused, or past due beyond its grace period), the site is recorded and suspended, and no workflow event is raised before the site is on; none is once the subscription has ended; while it can't be suspended, the job stays open and is tried again. A site that another job set up, or that is still being set up, is never recorded.
- A site sold on a preview build that didn't record it has no such mark, but its subscription can prove the same: a `Tenant` entitlement naming the job and the site's tenant id is only added once the job's own setup finished the site.
- The **Tenant provisioning** task looks once an hour, and when the store starts, for abandoned jobs whose own site runs, in batches, and queues them so they are recorded (`UnrecordedSites`). Each repaired job leaves one warning in the log, with its id and what proved the site. One that was abandoned because its site couldn't be saved with its subscription isn't queued again: staff were told, and **Mark as created** links the site.
- A site that names the job that saved it, with neither proof, is left to a person: somebody can have finished the leftover of a failed setup in the setup wizard, and nothing tells the two apart. The job's error says so, and it is abandoned after its last attempt like any other. A site that was disabled before it was recorded isn't recorded either, until it is enabled. When the subscription has ended, the job of either site is abandoned at once and its error asks staff to check the site; **Mark as created** then suspends it.
- A job's error is a text written for staff. An error nobody expected is logged with the job's id, and the job's error points to the log.
- A site that is refused before anything is set up (the onboarding rules, the plan's feature profile or recipe, or a leftover tenant under its name) waits for a person: `TenantProvisioningJob.WaitingForPersonSinceUtc` says since when, and **Site provisioning** shows the job as **Needs attention**. It is checked again every hour, and these checks are not counted as attempts. The **Subscribed Tenant Failed Setup Event** is raised once for each wait, after the wait was saved (`IsWaitAnnounced`). A process that stops in between raises it at the next check. Its input `IsWaitingForPerson` is `true` then, and `false` for an abandoned job. The wait ends when the site is set up, when a setup was tried and failed, or when staff close the job. A new one starts when staff press **Retry now** and the site is refused for another reason (`WaitReason`). It goes on when a check fails with an error, whose message repeats the last refusal (`LastRefusal`), and when staff created the site by hand under the job's name, so they can still use **Mark as created**. A job that was refused before the upgrade is shown and announced at its next check.
- A setup that stopped after it had begun to write its database (a crash, or a recipe that failed) can't be finished by a retry: Orchard Core refuses a database that already holds tables. The job is abandoned after its last attempt, and staff create the site by hand.

- A failed setup leaves nothing open. The site is saved as uninitialized, with its prefix or host, a random setup secret and the plan's recipe, **before** Orchard's setup runs, so the tenant Orchard reloads after an error answers only on its own address and its setup screen asks for a token only the host has. The administrator's user name, e-mail address and password are held to the store's identity rules in the step, while the buyer can still change them.

### The Site seller store recipe

`site-seller-store.recipe.json` (`SiteSellerStore`) makes a new [parent tenant](tenant-hierarchy.md) into a store that sells sites. Make the tenant a parent first, then run the recipe under **Tools** → **Recipes**, because child tenants can't be sold anywhere else. It:

- turns on subscriptions with **Sites** and **Site Terms**, the product listing, checkout with its rate limits, receipts, customers, Stripe, the store profile, [Follow-Ups](follow-ups.md) for the late-payment notices, and [Site Backups](site-backups.md)
- adds the content type **Site plan** and three monthly plans, *Starter*, *Standard* and *Premium*, with [example prices](#example-prices), a limit on staff and the days their backups are kept. The plans start a site from the `Blank` recipe: choose another one on each plan under **Site starts from**
- makes a **Plans** page at `/plans`, which is also the home page, and sets the [CrestApps Theme](theming.md)
- gives a late payer 14 days before the site is suspended (**Grace days** in the subscription settings)
- adds the three texts that [buyers accept](#terms-the-buyers-of-a-site-accept), as drafts that are not approved, so no site is sold for real money yet
- adds two roles: **Site operator** (creates, suspends, backs up and restores sites, and looks after subscriptions) and **Site support** (sees sites and subscriptions, and enters a site that an access grant covers).

Then enter the Stripe keys and try a purchase in test mode. Before live payments, decide the prices, replace the three texts and approve them, set up outgoing mail, and [set up the backups](site-backups.md).

For training sites, [Training site seller store](learning-business.md#the-training-site-seller-store-recipe) runs this recipe and changes the plans.

### Limits of a sold site

On a parent tenant, the **Tenant onboarding** part of a plan also holds the limits of the sites it sells, such as `Staff` with 5. They become the plan of the site (`ChildTenantPlan.Limits`) with its feature profile, and the [Site Limits](site-limits.md) feature of the site applies them. Site Limits [lists the kinds](site-limits.md#the-kinds-of-limit). A limit for a kind that the site doesn't count has no effect.

The parent can raise one limit of one site for a while on the **Limits** page of the child tenant. It stays when the subscription writes the plan again.

### Where a sold site answers

**Subscriptions** → **Tenant onboarding** decides it, and the step checks it before payment, again before payment begins, and again before the site is set up:

- **On a base domain** (`BaseDomain`): each site gets `{name}.{base domain}`. A separate registrable domain (for example `sites-example.net` for a store on `example.com`) keeps the sites out of the store's cookies entirely.
- **On the buyer's own domains** (**Buyers may use their own domains**): at most five per site. IP addresses and public suffixes (`co.uk`, `github.io`, `azurewebsites.net`, `foo.ck`) are refused, by the whole [Public Suffix List](https://publicsuffix.org) (ICANN and private sections, a copy shipped with the module) with its wildcard and exception rules (`www.ck` can be taken), and so is any name under, or a parent of, a host another buyer's site already has (`www.v.com` next to `v.com`), or under another site's wildcard host (`a.v.com` beside `*.v.com`). The names around the buyer's own sites are theirs to take; the exact host never is. The store's own hosts and the base domain are reserved with every name under them and every name above them, and so is every name under the registrable domain of one of the store's hosts (`mail.operator.com` beside the store's `shop.operator.com`); a shared suffix such as `azurewebsites.net` holds only the store's own name. The platform does not prove that the buyer controls the domain, so only turn this on if you check that yourself.
- **On a prefix of the store's own address** (**Sell sites on a prefix of this site's own address**, `AllowPrefixOnStoreHost`): `store.com/shop1`. Such a site runs in the store's origin: script its owner adds can read the store's pages, the admin included, with the session of anybody who opens it, and it receives the store's cookies. It is off for new stores; with it off and no base domain or own domain, a site on a prefix is refused with *Enter a domain for your site*, and the onboarding settings and **Site provisioning** show a warning. Upgrading turns it on only for a store that already completed a site on a prefix of its own address.

With a base domain, a site name is also refused when it is a reserved prefix or a label that mail, sign-in, file transfer or hosting panel services answer on (`www`, `mail`, `smtp`, `autodiscover`, `autoconfig`, `sso`, `cpanel` and similar), or that browsers and operating systems look up on their own (`wpad`, `isatap`, `localhost`). The same labels are refused as prefixes.

A site name is at most 63 characters (the longest host label), and a Windows device name (`CON`, `PRN`, `AUX`, `NUL`, `COM0`–`COM9`, `LPT0`–`LPT9`) is refused, because the name is also the site's folder name.

The name, prefix and hosts of a site bought earlier and not built yet are held for it: a job waiting for its payment, queued, running, or failed and due to be retried (`ITenantProvisioningJobStore.GetOpenAsync`). A later buyer is refused them in the new-site step and before payment, so a site waiting out its payment terms can't lose its name to another purchase. The hold ends when the site is built or its job is abandoned; a job waiting for its payment is abandoned when the subscription it was bought with ends (`TenantProvisioningSubscriptionEndedHandler`; one that needs attention is by its next hourly check), when the balance that pays for it is canceled or written off with no installment plan still running in its place (`TenantProvisioningPaymentReceivedHandler`), or when staff press **Abandon site**, which a job whose site was refused offers too. This covers a site bought once, with no subscription, too. A name is also taken when the table prefix it derives to (its letters and digits) is one another site already uses, so two sites on a shared database never share tables.

A prefix is refused when it is reserved (**Reserved prefixes**, the admin prefix, and the built-in list, which covers the storefront's own segments such as `account`, `subscription`, `products` and `checkout`), and also whenever the store already answers on it: the first literal segment of any route the store registers, the first segment of any of its pages' Autoroute paths (compared without case; on a database that compares text exactly, such as PostgreSQL, the path is looked up as typed, in lower and upper case, capitalized, and with each word capitalized), the id of any module or theme, whose static files are served under `/{id}/` (`TheAdmin`, for instance), any top-level entry of the host's web root, the first segment of every path an authentication scheme answers on before routing (a remote sign-in's callback such as `signin-google`, read from the scheme's options, so a changed callback path counts as changed), and any segment that starts with `signin-` or `signout-`, the names ASP.NET Core gives those callbacks, so a provider turned on later finds its callback free (`StoreRouteSegments`).

### The database new sites are created on

Every site sold is created on the database configured under **Subscriptions** → **Tenant onboarding**. The buyer
never chooses it and setup refuses to run without one, so it is a site-wide decision the operator makes once.

Leave it empty and sites are created on **Sqlite**, which needs no server and gives each site its own file
under its tenant folder — so selling a site works before anything is configured. Point it at SQL Server,
PostgreSQL, or MySQL instead and every new site is created there, each with its own table prefix derived
from its name, so the sites stay apart without anybody inventing a prefix per purchase.

The providers offered are the ones Orchard Core registers (`IEnumerable<DatabaseProvider>`). The editor needs **Manage subscriptions settings** (`ManageSubscriptionSettings`). The connection string is stored protected with ASP.NET Core data protection (purpose `SubscriptionOnboardingConnectionString`, in `SubscriptionOnboardingSettings.ProtectedConnectionString`) and is never sent back to the browser: leaving the field blank keeps the stored one, as long as the provider doesn't change. Choosing a provider that needs no connection string drops the stored one.

Customers watch progress under **My sites**. Administrators see every job under **Subscriptions** → **Site provisioning**, including the abandoned ones. A waiting or failed job can be retried once the cause is fixed. A job waiting for its payment (Pay Later, a bank transfer) can't: it is created once the payment arrives, which `TenantProvisioningPaymentRelease` decides from a paid transaction of the site's obligation or from a fully paid installment plan that replaced it. Its **Check for the payment** button (`ReleasePaid`) runs the same check again; it never releases an unpaid site. Its **Abandon site** button (`Abandon`, `TenantProvisioningPaymentRelease.AbandonByStaffAsync`) gives the job up, for an order that will never be paid. It looks for the payment first: a site that is paid for is queued instead. The same button gives up a job that needs attention, unless the site the job saved is set up: that is for staff to close with **Mark as created**, or to remove. Giving a site up refunds nothing, and changes neither the balance nor the subscription. When something was paid for the site (`SoldSitePayments`: at the checkout, with a gift card or another balance that `ICheckoutTenderProvider.DefersPayment` doesn't say is owed later, since on its balances and the installment plans that replaced them, or by a payment provider that bills the subscription itself), a payment issue in the same save asks staff to refund the customer, and the job isn't given up when that can't be recorded. The issue names no amount, since a purchase can be paid with several charges, gift cards and renewals and be refunded in part. A payment that arrives for a site already given up is kept and nothing is built, so it is recorded as a payment issue for staff to refund or apply by hand. An abandoned job whose own site turns out to run after all is recorded like any other (`UnrecordedSites`), so that its subscription suspends the site. A site whose subscription has ended (expired, or canceled with no paid time left) is never built: a payment that arrives late abandons its job instead, with the error *The subscription this site was bought with ended before the site was built*, and so does a queued job that reaches setup after its subscription ended. A site whose subscription stopped being current while it was being built (paused, or lapsed during setup) is suspended as soon as it exists. An abandoned job has already dropped the administrator password, so it can't be retried: the administrator creates the site by hand and closes the job with **Mark as created** (`TenantProvisioningAdminController.MarkCreated`), which a job that needs attention offers too. That sets it to `Succeeded`, optionally with the site's URL. The tenant that answers at that URL is then linked to the subscription the site was sold with (`TenantProvisioningFollowUp.GrantHandMadeEntitlementAsync`), whatever the tenant is called, so the site is suspended when the customer stops paying. A tenant that the job didn't save itself is linked only by somebody with the `ManageTenants` permission (`TenantProvisioningFollowUp.IsSiteOfAnotherOriginAsync`), and an address has to be an http or https one, or a path of this site. When a tenant that the job didn't save has the job's name, the page needs the address of the customer's site, and one of the store has to lead to a site (`NeedsSiteAddressAsync`). The address of a site that is known to be another purchase's is never taken. The store's hosts are the one of the request, the one of the site's base URL, and those of the default tenant. A job that is closed without its site being found stands for no tenant (`IsSiteUnlinked`), and `GetByTenantNameAsync` doesn't return it. A tenant that only has the job's name, or that belongs to another job, is never linked (one that was sold before and removed since is told by the tenant id its subscription names); when none is found at the URL, the screen says the site has to be suspended by hand. `TenantProvisioningJobActions` holds the rules for these buttons, and the screen and the actions share them.

### What a sold site may enable

A sold site runs in the same process as the store, so its administrator must not be able to turn on features that reach the host, such as the MCP local client, data connectors, or tenant management. Every plan that sells a site names a **feature profile** (Orchard Core's **Tenants** → **Feature Profiles**, which needs the `OrchardCore.Tenants.FeatureProfiles` feature on the default tenant), and the site is created with it.

- Create one profile for sold sites before selling, for example **Sold site**, that excludes the Tenants features, the MCP clients, data connectors, Subscriptions, and anything else you keep to the host, and choose it on each plan's tenant onboarding.
- The profile is checked by its id against the profiles that exist, when the buyer fills in the new-site step, again before payment (`TenantProvisioningPaymentGate`) and again before the site is set up. Orchard Core treats a tenant whose profile it can't find as allowed every feature, so a profile that was renamed or deleted, or a plan that arrived by recipe, import or API naming one that doesn't exist, stops the sale instead of creating an unrestricted site. Without the Feature Profiles feature no site is sold (`ITenantFeatureProfileCatalog`).
- Before the site is set up, the job's profile must be the plan's, read from the checkout as the recipe is, and the tenant is given the profile's exact id as the catalog holds it, so a plan that names it with other case or spaces still restricts the site. A profile id with a comma is never accepted, because Orchard Core splits the setting on commas.
- **Upgrading:** a plan that has no feature profile, or names one that no longer exists, can't be bought until one is chosen; a job already recorded with a missing profile fails with `FeatureProfileNotFound` on Site provisioning and can be retried once a profile with that id exists again. A site paid for before its plan named a profile takes the one the published plan names now: choose it on the plan's tenant onboarding and publish, and the site is created within the hour or as soon as you retry. Until then the job waits, is never abandoned, and keeps the administrator's password. The same goes for a paid site refused for any other rule before anything was set up: a prefix or host that isn't allowed, a recipe that isn't available or isn't the plan's, or a feature profile other than the plan's. Only a setup that ran and failed is abandoned after five attempts.

The recipe is the plan's: the setup recipe recorded on the checkout when the plan was bought, never one named by the buyer or carried on the job.

A site sold this way carries a `Tenant` entitlement naming it, so the site runs for as long as the subscription is current and is **disabled** when it is not. Disabled, never deleted: a disabled tenant stops serving immediately but keeps every byte of the customer's data, so somebody who pays a late invoice gets their site back exactly as it was.

- When that disables a site, the subscriber is told by e-mail (`SoldSiteSuspendedNotice`, e-mail kind `subscription-site-suspended`, with `SiteName` and `SiteUrl` besides the values of the [notices](#notices-to-the-subscriber)), with the link to pay when a payment is overdue. It is sent after the change is saved. **My sites** shows the site as **Suspended** with a way to its subscription.
- The page where a subscriber pays shows the site and, once it runs, **Open your site** (`SoldSiteLinkDisplayDriver`). Another feature adds to that page with a display driver of `SubscriptionAgreement` for the display type `Customer`.
- In a parent tenant, the page at the address of a suspended site leads its buyer there after they sign in (`SubscriptionSiteOwnerPageProvider`). See [Unavailable addresses](tenant-hierarchy.md#unavailable-addresses). A store in the Default tenant has no such page: the address of a suspended site is answered as Orchard Core answers any address nobody has.
- Only a site the subscription itself disabled comes back with it (it is marked `SuspendedBySubscription` in the tenant's settings). A site an operator disabled under **Tenants** stays disabled whatever the subscriber does. When the subscription finds its site running with the mark (an operator switched it back on by hand), the mark is cleared. The mark holds the version the tenant's settings got when billing disabled the site; Orchard Core gives the settings a new version on every change, so billing switches the site back on only while nobody has changed the tenant since. The mark is saved together with the disable, so the site still comes back when saving the rest of the request (the subscription's new status) fails after the site was disabled. A site an operator switched on and later disabled again, or edited while it was disabled, stays disabled until the operator enables it, and the log says so when its subscription is current. Sites disabled before the upgrade to 3.0.0 carry no mark, and nothing tells one billing disabled from one an operator did, so they all stay off, also after the customer pays, until the operator enables them under **Tenants**.
- The entitlement names the job that created the site and the site's tenant id, so after a site is removed and its name sold again, the old subscription can't reach the new site.
- A subscription canceled at period end is expired by the lifecycle sweep once the paid period ends, which disables the site. Canceling a suspended (paused) subscription, or one still waiting for its first payment, ends access at once, and canceling a past-due one at period end keeps it only until its grace window ends. The sweep reads the lapsed subscriptions a hundred at a time, up to a thousand per run. One whose paid period ended more than seven days before the sweep found it, such as the backlog from before the sweep looked for canceled subscriptions and finished fixed terms, is expired without the **Subscription Expired** workflow event (its lifecycle source is `lapsed-backlog`), so an "expired" e-mail doesn't reach everyone who ever canceled or finished a fixed term.
- When the tenant can't be saved, the error is logged and the site is loaded again as it is stored, so the subscription's next change disables or enables it. Before, the store took the site for changed, and nothing tried again.

### Selling child tenants from a parent tenant

In a [parent tenant](tenant-hierarchy.md) the sites that are sold are its child tenants, so the platform's policy decides what a site may have, and the sections above about addresses, databases and passwords don't apply. The feature no longer depends on `OrchardCore.Tenants`, which only the Default tenant can enable. A store in the Default tenant that wants the **Tenants** pages, where staff disable a site or remove a leftover one, now enables that feature itself. A store that had it keeps it.

`SoldChildTenants` is the one place that talks to the hierarchy, through `IChildTenantProvisioner`:

| | In the Default tenant | In a parent tenant |
| --- | --- | --- |
| New-site step | `TenantProvisioningStepDisplayDriver`: site name, prefix or domains, and the administrator's user name and password | `ChildTenantStepDisplayDriver`: site name, the address below the parent's domain, and who runs the site. It asks for no password. |
| Recipe and feature profile of the plan | Every setup recipe; a profile is required | The recipes and profiles of the parent's policy; a profile is optional, because the hierarchy blocks what reaches other sites in every child tenant |
| Creating the site | `TenantProvisioningService` runs Orchard Core's setup | `EnsureCreatedAsync` with the creation key `Checkout:{checkout session id}`, the owner `Subscription:{subscription id}` and the plan, then `EnsureAdministratorInvitedAsync` |
| A retry after the process stopped | The tenant names its job | The creation key finds the child tenant, and an invitation that was sent isn't sent again |
| Following the subscription | The tenant is disabled and enabled | `EnsureSuspendedAsync` and `EnsureResumedAsync` as the automation **Subscriptions**. A site that a person suspended stays suspended. |

- The address is checked with `IChildTenantProvisioner.CheckAsync` in the step, before the payment begins and when the site is created. A parent whose policy has no room for another child tenant refuses the sale with *No more sites can be bought right now*.
- When the site is created, the job's `TenantName` becomes the name of the child tenant, `RequestedName` keeps the address the buyer chose, and the lists show that one (`SiteName`).
- When the invitation can't be sent, the job is retried and its error says so. The site is there already: staff can send the invitation from the child tenant's **Site administrator** page, and use **Mark as created** once the job is abandoned.
- In any other tenant nothing is sold: a job waits for a person with an error that says the site must be made a parent tenant.
- Sites sold from the Default tenant before stay where they are, and keep being suspended and resumed by their subscription.

In both, the addresses of a purchase are held from the moment its payment begins (`ISoldSiteAddressHoldService`): a second buyer who chose the same one is refused before being charged. A hold ends after 30 minutes, or when the same checkout pays for another address. By then the job of a completed purchase holds the address.

The confirmation page of the checkout says when the site is made and who is invited (`SoldSiteConfirmation` shape).

### Terms the buyers of a site accept

**Subscriptions - Site Terms** has the people who buy a site accept texts such as the terms of service, the privacy notice and the data processing terms. The texts are documents of [Waivers](waivers.md), so they have versions, and an acceptance is a `WaiverSignature` of the buyer's user with its `AssentEvidence`.

`SiteTermsMetadata`, in the `Properties` of a `WaiverDocument`, makes it one of these texts:

| Value | Meaning |
| --- | --- |
| `AskBuyers` | People who buy a site accept the document |
| `ApprovedVersion` | The number of the version approved for live sales; empty when none is. A newer version isn't approved until somebody approves it |
| `ApprovedUtc`, `ApprovedByUserId` | When, and by whom |

`SoldSiteTerms` is the one service for them:

- **At checkout** (`SiteTermsStepDisplayDriver`), the new-site step shows each text with one box to tick. A buyer who accepted the current texts before isn't asked. The evidence is made at that moment, with the exact text, its SHA-256, the statement next to the box, the browser and the address, and is kept in the saved steps of the checkout. It becomes signatures when the purchase completes, which is when a new customer has an account. A guest has none, so their evidence stays on the checkout.
- **Before a payment begins**, `SiteTermsPaymentGate` refuses a text that changed since, and refuses a live payment while there are no texts or one isn't approved. A provider says its mode with `ICheckoutGatewayModeProvider`. One without a mode, such as Pay Later, follows the gateways of the site, and counts as live in a store without any.
- **A plan that sells a site can't be published** under the same condition while a gateway is in live mode (`SiteTermsPublishHandler`). A plan that was published before stays published, and its payments are refused.
- **Later**, a person who has a site and didn't accept a current text gets the claim `site_terms_due` when their session's claims are made, at sign-in and on Orchard Core's regular refresh. `SiteTermsFilter` then shows `/site-terms` once per browser session before a content page, and always before **My sites**. Paying, canceling and the rest of the site stay open. A new version saved without **Everyone signs the new version again** asks nobody.

Add the texts in a recipe with the `WaiverDocuments` step, `"SignatureMethods": "Click"`, `"AskOnlyWhereNeeded": true` and the metadata:

```json
{
  "name": "WaiverDocuments",
  "Documents": [
    {
      "Name": "Terms of service",
      "SignatureMethods": "Click",
      "AskOnlyWhereNeeded": true,
      "Versions": [{ "Number": 1, "Body": "<p>Write your terms here.</p>", "RequiresResign": true }],
      "Properties": { "SiteTermsMetadata": { "AskBuyers": true } }
    }
  ]
}
```

## Installment plans

**Subscriptions - Installment Plans** lets an administrator sell something on a payment plan from one admin screen, without the customer going through the storefront:

- a down payment taken by card (or Apple Pay / Google Pay) on the spot;
- a fixed number of equal payments after it, weekly, every two weeks, monthly or quarterly;
- each payment either charged to the kept card on its due date, with retries, or invoiced to the customer with a pay link.

A plan can also start without a down payment, be created by another module for a record of its own, or be chosen by the customer on a **Choose how to pay** step when they pay an outstanding balance. The feature lives in this module but does not need the **Subscriptions** feature or Products.

Every payment is an ordinary [transaction](transactions.md) and every charge goes through the [Checkout](checkout.md) engine. Configuration, the payment lifecycle, the double-charge safeguards and the extension points are described on their own page: [Installment Plans](installment-plans.md).

## Payment safety and multi-instance operation

Subscriptions inherits the hardening built into the [Payments](payments.md#payment-resiliency) framework:

- Deterministic **idempotency keys** on Stripe operations prevent duplicate charges and subscriptions on retries.
- **Distributed locks** serialize checkout finalization and webhook handling across instances.
- Anonymous checkout endpoints are **rate limited** (JSON `429`) to resist card-testing abuse.
- Stripe **webhooks are verified and de-duplicated** so at-least-once delivery never double-processes an event.

:::tip Multi-instance deployments
Enable the **Redis** features so distributed locks and cached checkout state are shared across every node. See the [Orchard Core Redis documentation](https://docs.orchardcore.net/en/latest/reference/modules/Redis/).
:::

### Rate limiting the checkout

Beyond the always-on throttle above, the sensitive front-end routes advertise **rate-limit groups** so administrators can attach their own policies through the optional Orchard Core [Rate Limiting](https://docs.orchardcore.net/en/latest/reference/modules/RateLimits/) feature. The metadata is inert until that feature is enabled and a matching policy is created, so it is always safe to have declared.

| Group name | Routes it covers |
| --- | --- |
| `checkout` | Starting a subscription and every checkout step. |
| `checkout-payment` | The payment endpoints that begin a payment and report its status. |

Both groups are owned by the [Checkout](checkout.md) module, because that is where a subscription purchase actually runs. To enable it, turn on the **Rate Limiting** feature, then under **Configuration** → **Rate Limiting** create a policy targeting either group. Requests exceeding the configured limit receive an HTTP `429`.

## Taxation

When the [Taxation](taxation.md) feature is enabled, subscriptions consume it as the authoritative tax engine — the Subscriptions module never calculates tax itself, and it keeps working normally when Taxation is disabled.

- **Checkout.** Tax is determined on the amount due now and captured on the invoice as a tax amount, detailed tax lines, and an immutable snapshot. Exclusive tax is folded into the up-front charge so the payment provider collects the exact taxed total; tax-inclusive pricing is honored without adding tax on top.
- **Recurring billing.** Each renewal is re-taxed with the rules in effect at billing time and captures its own immutable snapshot, so a rate change applies to future cycles while historical transactions never change. Because renewals are provider-driven, the charged amount is treated as tax-inclusive; configure recurring provider prices as tax-inclusive for consistent collection.
- **Address changes.** The customer's tax-relevant location is re-resolved at billing time, so moving between jurisdictions affects future cycles only.
- **Classification.** A subscription's tax category and classification come from the **Taxation** part on the subscribed content; they are persisted on the checkout invoice so renewals reuse them.

Refunds derive their tax from the original transaction snapshot via the taxation framework's refund calculator, never from current rules.

## Reports

When the [Reports](reports.md) feature is enabled, the Subscriptions module contributes admin reports under the **Reports** area (permission: *Manage subscriptions*):

| Report | Shows |
| --- | --- |
| Subscription revenue | Revenue, payment count, average payment, and tax collected, split by currency and bucketed by month. |
| Subscriptions dashboard | Active, new in period, expiring within 30 days, past due, and total distinct subscribers. |
| Expiring subscriptions | Agreements whose paid period ends within the horizon, soonest first. |
| New subscriptions trend | New agreements per month over the period. |
| Tax collected | Tax collected in the period, with a monthly breakdown. |
| Product performance | Revenue and tax grouped by the plan that was bought. |

Every money figure is read from the **payment ledger** and every subscriber figure from the **durable agreement**. A checkout session records what somebody was asked to pay; the ledger records what a provider confirmed was taken. Reporting the first as revenue would overstate income by every abandoned and failed checkout, which is the difference between a report an owner can file a return from and one they cannot.

Revenue is reported **per currency** and never summed across them, because a single total mixing currencies is a number that means nothing — and silently adding them hides that the site took money in a currency the owner did not expect.

## Report Builder data source

When **Data Pipelines Core** (`OrchardCore.DataPipelines.Core`) is enabled, which the Report Builder enables, the **Subscriptions** feature registers the **Subscriptions** data source (technical name `Subscriptions`). The Report Builder and Orchard Core data pipelines both read it. The **Subscriptions - Installment Plans** feature adds its own data sets to the same source, and registers the source when it is on without the Subscriptions feature; see [Installment Plans](installment-plans.md#report-builder-data-source).

| Data set | Registered by | Permission | Rows |
| --- | --- | --- | --- |
| `Subscriptions` | Subscriptions | Manage subscriptions | One per subscription agreement. |
| `SubscriptionLines` | Subscriptions | Manage subscriptions | One per line a subscription bills each cycle. |
| `InstallmentPlans` | Subscriptions - Installment Plans | Manage installment plans | One per installment plan. |
| `Installments` | Subscriptions - Installment Plans | Manage installment plans | One per payment of an installment plan. |

The permission is the one the built-in subscription reports and the **Agreements** screen use. Without it, or without a principal, a data set is not listed and gives no rows. The rows come newest first by when the subscription started. A date range on the start date, a join on the subscription, its owner, its plan or its checkout session, and a filter on the status, the payment provider or the currency narrow the read. The `Subscriptions` rows can be grouped and added up in the database by the fields the index holds, such as the status, the currency and the total per cycle; the report groups by the other fields, and the lines, itself.

A subscription has no customer record of its own: it belongs to a user, or to a guest. To join subscriptions to customers, join on the user.

### Subscriptions

Money is in the subscription's own currency, which the `Currency` field names.

| Field | Label | Notes |
| --- | --- | --- |
| `ItemId` | Subscription ID | Identifier. |
| `Title` | Title | Usually the plan bought. |
| `Status` | Status | `Active`, `Trialing`, `PastDue`, `Canceled`, `Expired`, `Paused` or `Incomplete`. |
| `ReferenceType` | Bought as | `Subscription` for a subscription plan. |
| `ReferenceId` | Plan ID | The subscription plan the subscription was bought from. Points at `Products/Products/ContentItemId`. |
| `ReferenceVersionId` | Plan version ID | The version of the plan the subscriber agreed to. |
| `CheckoutSessionId` | Checkout session ID | Points at `Checkout/CheckoutSessions/ItemId`. |
| `ProviderKey` | Payment provider | The key of the payment provider that bills the agreement. |
| `ProviderSubscriptionId` | Gateway reference | The agreement's identifier at the payment provider. |
| `GatewayMode` | Gateway mode | `Live` or `Testing`. |
| `LineCount` | Lines | |
| `OwnerId` | Owner ID | The user who owns the subscription; for a guest, the guest's own identifier, which matches no user. Points at the users data set, and at the customer who has that user account (`Customers.Customers`, on `UserId`). |
| `IsGuest` | Guest | |
| `GuestContactEmail` | Guest email | |
| `Currency` | Currency | |
| `Amount`, `TaxAmount`, `TotalAmount` | Amount per cycle, Tax per cycle, Total per cycle | In the subscription's currency. The total includes tax. |
| `BillingDuration`, `DurationType` | Billing every, Billing unit | The billing cycle, such as 1 Month. |
| `BillingCycleLimit` | Cycles agreed | Empty when the subscription bills until it is canceled. |
| `CyclesBilled` | Cycles billed | |
| `CreatedUtc` | Started | The data set's main date. |
| `CurrentPeriodStartUtc`, `CurrentPeriodEndUtc` | Period start, Paid through | |
| `NextBillingUtc` | Next billing | |
| `TrialEndsUtc`, `PastDueSinceUtc`, `GraceEndsUtc` | Trial ends, Past due since, Grace ends | |
| `CancelAtPeriodEnd`, `CanceledUtc`, `CancellationReason` | Cancels at period end, Canceled, Cancel reason | |
| `UpdatedUtc` | Last changed | |

The gateway's customer identifier, the history messages and what the entitlements carry are not exposed.

### SubscriptionLines

| Field | Label | Notes |
| --- | --- | --- |
| `SubscriptionId` | Subscription ID | Points at `Subscriptions/Subscriptions/ItemId`. A join on it narrows the read. |
| `SubscriptionTitle`, `SubscriptionStatus` | Subscription, Subscription status | From the subscription. |
| `Currency` | Currency | The subscription's currency. |
| `OwnerId` | Owner ID | Points at the users data set. |
| `SubscriptionCreatedUtc` | Subscription started | The data set's main date. |
| `LineId` | Line ID | The checkout line the line came from. |
| `Position` | Line number | |
| `Description` | Description | What the customer sees on an invoice. |
| `Quantity` | Quantity | |
| `UnitPrice`, `LineTotal` | Unit price, Line total | In the subscription's currency. |

## Reports to adapt

The **Reports: subscription reports to adapt** recipe (`SubscriptionsReportBuilderReports`) turns on the Report Builder and adds reports built from the `Subscriptions` data set, in the **Store** report group. They show what the built-in reports they match show, so you can open one in the builder, change it, and save it as your own. The person who runs the recipe owns them, and they read with that person's access.

| Report | Built from | Matches the built-in report |
| --- | --- | --- |
| New subscriptions | `Subscriptions` started in the last 12 months, grouped by month | New subscriptions trend |
| Expiring subscriptions | Active, trialing and past due `Subscriptions` whose paid period ends in the next 30 days, soonest first, with a calculated field for the days remaining | Expiring subscriptions |

The subscription revenue, tax collected and product performance reports read the payment ledger, not these data sets, and the subscriptions dashboard shows figures for the period and figures for now side by side, so they stay built-in only.

## Recipes and schema

Subscription plans are content items, so they are defined and imported through Orchard Core's built-in `ContentDefinition` and `Content` recipe steps — no subscription-specific recipe step is required.

When the **`CrestApps.OrchardCore.Recipes`** feature is enabled, JSON Schema is contributed for the module's content parts, giving editor validation and IntelliSense while authoring content-definition recipes:

- **`SubscriptionPart`** — its billing payload (`InitialAmount`, `BillingDuration`, `DurationType`, `BillingCycleLimit`, `SubscriptionDayDelay`, `Sort`, `PlaceholderPrice`, and the initial-amount description) and the `SubscriptionPartSettings.ContentTypes` option.
- **`SubscriptionSummaryPart`** — the dashboard-widget part. Its **Keep for (minutes)** option (30 by default, 0 for every visit) sets how long the widget keeps its figures before it counts the subscriptions again. For subscriptions by period, use the [report widgets](reports.md#dashboard-widgets).
- **`TenantOnboardingPart`** — its `RecipeName` and `FeatureProfile` payload, contributed only when the **Subscriptions - Sites** feature is also enabled.

## Installation

```bash
dotnet add package CrestApps.OrchardCore.Subscriptions
```

Then, in the **Orchard Core Admin Dashboard** under **Tools** → **Features**, enable **Subscriptions** (which brings in the [Checkout](checkout.md) framework) and at least one payment module — the **Stripe** module and/or the **[Pay Later](pay-later.md)** module. Configure Stripe under **Settings** → **Payments** → **Stripe**.

## Related modules

- [Checkout](checkout.md) — the provider-agnostic checkout framework Subscriptions builds on.
- [Pay Later](pay-later.md) — adds an offline pay-later option to the checkout.
- [Products](products.md) — supplies the priced content items that subscription plans are built on.
- [Payments](payments.md) — the provider-agnostic payment framework and hardened Stripe provider.
- [Taxation](taxation.md) — determines, snapshots, and refunds tax for subscription transactions when enabled.
- [Reports](reports.md) — surfaces the subscription revenue, tax, and product-performance reports.
