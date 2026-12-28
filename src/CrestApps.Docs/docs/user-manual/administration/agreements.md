---
sidebar_label: Agreements
title: Agreements with accounts
description: "Keep support agreements with accounts: their period, covered hours, tickets and visits, and the hours used and left."
technical_manual:
  - modules/agreements
---

An agreement is what you agreed with an account: a support contract with ten hours a month, a block of forty prepaid hours, a maintenance contract with a visit every six months, or all of these at once.

| You need | |
| --- | --- |
| **Feature** | Agreements (it turns on Accounts); Tickets for support agreements, Work Orders' Service Agreements for visits, Time Tracker for counting ticket time, Notifications for the warnings |
| **Permission** | **Manage agreements with accounts** to add and change them; **View agreements with accounts and their hours** to see them |
| **Menu** | **Content** → **Agreements** → **Agreements**, and **Types** (with **Manage agreement types**) |

<AskYourAdmin />

<YouTube video="agreements" title="Video overview of agreements: the list, adding an agreement, covered hours, the account page, copying and deleting, reports and warnings" />

## Add an agreement

<YouTube video="agreements" title="Video of adding an agreement and its covered hours" start={96} end={180} />

1. Go to **Content** → **Agreements** and select **Add agreement**, or select **New agreement** on the account's page.
2. Enter a name, choose the account, the days it starts and ends (leave the end empty when it runs until canceled), the notice you want before the end and the time zone its days and months are counted in, which starts as the site's. Choose its kind, and enter its **Currency** (such as USD) when it has recurring lines, prices or another amount of money: it is required then.
3. Under **Entitlements**, add what the agreement gives (see [What an agreement gives](#what-an-agreement-gives)) and what each entry of time is rounded up to (none, 6, 15 or 30 minutes). An agreement made before entitlements shows **Covered hours** instead: a block of hours or an allowance each month.
4. Under **Coverage**, add a rule for the work it covers: choose the desks and ticket types, or tick **Add this rule even with nothing filled in** to cover all work (see [What an agreement covers](#what-an-agreement-covers)). An agreement without rules covers no tickets. Under **Tickets**, choose the service level of its tickets. On a site updated from an earlier version, **Tickets** shows **Covers the account's tickets** with the desks and ticket types instead, until its agreements have been given rules.
5. Under **Visits**, add the recurring visits it covers, if any (see [Work Orders](../field-service/work-orders.md#recurring-visits-with-a-service-agreement)).
6. Select **Save**. A new agreement is a draft.
7. On the **Lifecycle** card of the saved agreement, select **Activate** (or **Send for signature**, then **Mark as signed**). Only an **Active** agreement is used for new work.

The **General** card shows the status but doesn't change it: the buttons of the **Lifecycle** card do, and offer only the moves the agreement's status allows (**Suspend** and **Resume**, **Cancel agreement**). An agreement expires on its own after its end, or is renewed.

An agreement can have no time zone, for example when it was imported without one. Its **Time zone** then says **Not set (its days are counted in UTC)**, and stays that way until you choose one. A copy of it gets the site's.

Only a draft agreement can be deleted; cancel one that was in force instead. **Copy as a draft** starts a new draft agreement with the terms of an existing one: what it gives, covers and bills, and its milestones, all still to be billed. The copy keeps none of the original's history: no purchases or top-ups, no signature and no place among the original's renewals.

## Hours used and left

The agreement's page shows how its hours stand in the current period: used, left, and anything past what it covers, which is billable (work goes on). What counts:

- The billable time logged on the tickets that work under it: time in the desk's ticket stage, not in its stage for time not billed, and not on a ticket whose billing type is not billable or no charge. Time counts against the agreement the ticket worked under when the time was logged: if you move a ticket to another agreement, the time logged before stays on the first one.
- The billable labor of the work orders done under it.

Each entry is rounded up as the agreement says. The account's page lists its agreements with the hours used, and a ticket's page shows its agreement with the hours left.

## Tickets and their agreement

<YouTube video="service-desk-time-agreements-and-work-orders" title="Video of an agreement covering the tickets of an account and its hours used" start={206} end={302} />

A new ticket of the account on a desk and of a type the agreement covers works under it: the ticket's **Planning** card shows its **Agreement** and **Billing type** (the hours used and left are on a card of their own, **Agreement**), and the agreement's service level runs the ticket before the account's own. An agent can choose another of the account's agreements, or none; the change is in the ticket's **History**. When the agreement is renewed, the ticket keeps it, and the time logged from the renewal's first day counts against the renewal.

## Reports

<YouTube video="agreements" title="Video of the Agreement Usage and Agreement Burn-down reports" start={246} end={289} />

Under **Reports** → **Billing and usage**, with **View agreements with accounts and their hours**:

| Report | Shows |
| --- | --- |
| **Agreement usage** | For each active agreement with covered hours: its period, the hours covered, used and left, the overage, the share used, and when the hours ran out or are expected to run out at the pace so far; then where the hours went (tickets, work orders) |
| **Agreement Burn-Down** | A chart of the hours left each day of the period against an even pace; choose an agreement to see its days |

Both show where each agreement stands on the last day you choose (today at the latest), in the period that holds that day. Choose one agreement in **Agreement** to see only it. **Account health**, under **Reports** → **Executive**, puts each account's tickets, service levels, satisfaction and agreement hours side by side (see [Service desk reports](../service-desk/reports.md)).

## Warnings

<YouTube video="agreements" title="Video of the warnings, permissions and deployment step of agreements" start={289} end={334} />

The account's manager (the owner on its account team) gets a notification when an agreement has used 80% and then all of its hours, once each month for an allowance, when it is about to end, and when its renewal fails. Agreements past their end date become expired.

## Agreement types

An agreement type is a template, such as "Managed services, per device". Open **Content > Agreements > Types** and choose **Add agreement type**. Give it a name and a kind, how many months an agreement made from it runs, its currency, how time is rounded, and what it gives (its entitlements). To start an agreement from a type, choose **Add agreement** on the type's row. The new agreement copies the type; changing the type later doesn't change it.

The kinds are recurring service, block of hours, retainer, per incident, time and materials, fixed price and umbrella. An umbrella agreement covers only work no other agreement of the account covers.

## What an agreement gives

The **Entitlements**, **Coverage**, **Recurring lines** and milestone cards each list what the agreement already has as one line, with an **Edit** button that opens its fields. To add one, choose the card's **Add entitlement**, **Add rule**, **Add recurring line** or **Add milestone** button; a new one opens below with its fields, and you can add several before you save. The trash button on a line removes it when you save: time charged and usage counted under it stay on the agreement, and invoices already made keep it. A new line left empty is not kept. If the page comes back with an error, the line that has it stays open.

The **Entitlements** card lists what the agreement gives:

- **Hours**: hours of work, for the whole agreement (a block) or each month, quarter or year.
- **Money**: an amount drawn by what is billed under the agreement, such as a retainer. It is offered once a feature that bills agreements is on.
- **Incidents**: a number of tickets solved under the agreement. A ticket solved again counts once, when it was first solved.
- **Unlimited**: any amount of work, with nothing to count down.

For each one, choose what happens to an unused amount at the end of a period: it expires, it carries into the next period, or it carries up to a share of the allowance. Carried amounts can expire after a number of periods. Carried amounts are used first, oldest first, then the period's allowance, then purchases; what is left over is billable overage.

**Counts from** is the day the entitlement starts to count. Leave it empty to count from the agreement's start; one you add to an active agreement counts from the current month, quarter or year.

Three days after a period ends it is closed: how much it gave and used is kept, and changing the agreement later doesn't change it. Raising an allowance changes the current period and the ones to come. Removing or replacing an entitlement closes its current period, with what was used of it. If the usage can't be read at that moment, the change is refused: try again later. Time logged for a period that is already closed counts in the current one, and the entry says so. After a renewal, time logged for the old agreement's last period counts in the renewal's first one. For an agreement that ended without a renewal, it is kept as a late adjustment, for up to 90 days after the end. The card says until which day; work logged after that isn't recorded. An agreement that is suspended when it reaches its end is settled the same way and stays suspended.

Work that was counted already isn't counted twice: not a work order completed again in a later month, not time that a break added later splits in two, and not time that someone deletes and logs again on the same ticket for the same day. Only what is more than was counted is added. When you log time again, enter when it **Started**, with the original day: left empty, the time is logged as today's and counts again.

Time that is deleted or shortened after its period closed stays counted, and stays on the invoice when the period was billed. If the client shouldn't pay for it, give them a credit note. Logging other work later, on another day or by someone else, doesn't make up for it: that work counts in full.

For hours, **Overage rate** is the price of an hour past what a period gives. Zero makes those hours free; empty means that no price is agreed. Agreements keeps it with the agreement; [Agreement Billing](agreement-billing.md) bills it.

To buy more, fill in **Add a purchase** with an amount and the days it can be used. To top up automatically, tick **Top up automatically** and set the share used that triggers it, the amount, and how many months it stays valid. Its price is offered once a feature that bills agreements is on; without one, a top-up adds the hours without a charge. A top-up is bought at most once per period. A top-up whose price can't be charged adds nothing; an automatic one is not tried again that period, and the account manager is told.

An agreement made before entitlements keeps its **Covered hours** card until you set its hours to **None**; then the Entitlements card appears.

## What an agreement covers

The **Coverage** card lists rules. A rule covers (or leaves out) work that matches every list it fills in: desks, ticket types, categories, record kinds, work roles, time stages, sites, or work started inside or outside a business hours schedule. Each list is chosen by name from what the site has (the sites are the account's locations), and a rule can name the **Rate card** its work is billed at; a list the site has nothing for isn't shown. A rule with nothing filled in covers all work; tick **Add this rule even with nothing filled in** to add one.

When several agreements cover the same work, the one whose matching rule names the most kinds of criteria wins. Umbrella agreements always come last. Then the earliest start wins, then the account's default agreement (tick **The account's default agreement**), then the lowest number. Work a matching leave-out rule excludes goes to the next agreement, or to none.

Agreements made before coverage rules keep covering tickets by their ticket terms until rules are written for them. From then on only the rules count: an agreement without rules covers no tickets. When a site update rewrites agreements this way, administrators get a notification only if agreements were changed or need a look; nothing is sent when there was nothing to do.

## Recurring lines

People who may see agreement money see the **Recurring lines** card, the amounts of milestones, overage rates and top-up prices. Others don't see them, and saving an agreement keeps them as they are. The card lists what is billed each month, quarter or year (with Products on, choose the product with **Choose a product**), its quantity (fixed, or the number of contacts of the account on the billing day), its unit price and cost, whether it is billed at the start or the end of the period, and whether a part period is billed whole or by its share of days.

Agreements keeps the recurring lines with the agreement and copies them, with their prices raised by the uplift, when it is renewed. [Agreement Billing](agreement-billing.md) invoices them.

An agreement with recurring lines, milestones, an amount of money, an overage rate, a top-up price or a price per visit needs a **Currency**, on the **General** card. An agreement saved without one before it was required still opens and saves, and the card says that its currency is missing. It is asked for when you add or change a price, send the agreement for signature or activate it. Once an agreement has prices, only people who may see agreement money can change its currency; for others the field is read-only.

## Life cycle and renewals

The **Lifecycle** card shows where the agreement stands and the moves it allows: **Activate**, **Send for signature**, **Mark as signed**, **Suspend**, **Resume** and **Cancel agreement**. **Renew** (with the permission to renew agreements) makes a new version that starts the day after this one ends, with the recurring lines' prices raised by the uplift. **Cancel agreement** also cancels a renewal that hasn't started yet, and says so before it does; a renewal that already started is a contract of its own, to cancel by itself. If you cancel only a renewal that hasn't started, you can renew the agreement again. If the agreement renews on its own, canceling its renewal turns that off, so the renewal isn't made again. The confirmation says so before you cancel, and an amendment of the agreement keeps it. To have it renew on its own after all, tick **Renew on its own at its end** again and save. An expired agreement you give a later end is active again. Renewed before its end, this one stays active until its last day and becomes Renewed the day after, so the customer is always covered; renewed after its end, it becomes Renewed at once. An agreement is renewed once, and its end can't be changed after that. A renewal runs as long as the agreement did (a year renews to a year) unless you set its months (1 to 120), and repeats the recurring lines that still run. Tick **Renew on its own at its end** to renew it automatically, or, with [Proposals](../commerce/proposals.md) on, **Renew by a proposal the client signs** to have them sign each new term. Milestones and fixed-price agreements are offered once a feature that bills agreements is on; a milestone becomes billable on its day or, with Projects on, when the project milestone chosen under **Or when achieved** is done. Amendments made to the agreement are listed with their reason and changes; saving a change of the terms of an active agreement adds one by itself. A change of what another feature keeps on the agreement is told in its words; if it has none, the amendment says "Other terms changed."

When you change an agreement that is in force, the card keeps an amendment of it. Under **What you change now**, give a **Reason**, and the day the change takes effect under **In effect from**: today when you leave it empty, or an earlier day, which needs a reason. A later day isn't possible: make the change on that day, or put it in the renewal. With [Agreement Billing](agreement-billing.md) on, a change that takes effect earlier is billed for the days since.

If someone else changes the agreement while you have it open, your save is refused so theirs isn't lost. The page keeps what you typed: open the agreement in another tab to see their change, and make yours again there.

## The customer portal

Customers who are members of an account see its agreements at **/account/agreements** on the site, once signed in: each agreement's number, name, status and period, and, when they open one, how much of each entitlement is used and left in the current period. They never see drafts, prices, costs or the time entries. A customer sees only the agreements of the accounts they are a member of (Accounts' **Account Members** feature).
