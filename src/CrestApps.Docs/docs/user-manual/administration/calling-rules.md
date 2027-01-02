---
sidebar_label: Calling and texting rules
title: Calling and texting rules
description: See why a call or text was refused, check a number or a campaign before you contact anybody, and keep the rules reviewed.
technical_manual:
  - omnichannel/outbound-rules
---

Before a call or text leaves, the site checks whether the person may be contacted: at this hour where they are, with what they agreed to, and with what they stopped. The answer is kept, so you can show later why somebody was or wasn't called.

| | |
| --- | --- |
| **Menu** | **Interaction center** → **Outbound rules** → **Check a number**, **Decisions** or **Rules**; **Settings** → **Outbound rules** |
| **Permission** | View the decisions about outbound calls and texts; Manage the rules for outbound calls and texts; Override a refused outbound call |
| **Feature** | Outbound Rules, turned on by the features that call or text |

<AskYourAdmin />

## When a call or text is refused

Agents see the reason on their phone or beside the message, such as "It's outside the hours in which the person can be contacted." There are two kinds:

- **Later.** Nothing is wrong with the contact, only with the moment. The reason says from when it is possible, and the dialer calls by itself then.
- **Refused.** The person can't be contacted this way. They asked to stop, are on a do-not-call list, or didn't agree to automatic calls.

### Call anyway

Some refusals of a call you dial yourself can be set aside by a person with the permission, for example the hour when the customer just asked you to call now.

1. In the soft phone, select **Call anyway** under the reason.
2. Write why. The reason is kept with your name.
3. Confirm.

It counts for this one call. Stops, do-not-call lists and emergency numbers can't be set aside by anybody.

## Check a number

Use it when a customer asks why nobody called, or before you plan something.

1. Go to **Interaction center** → **Outbound rules** → **Check a number**.
2. Enter the number, and choose the way of contact and what it is for.
3. Select **Check**.

You see whether the number can be contacted now, or when it can first, each rule's answer, and what has to be said in the call. Nobody is called.

## Check a campaign

In **Load activities**, the menu of a load has **Check the calling rules**, and so has the menu of a broadcast that is saved as a draft. The check goes through all contacts in the background and shows how many can be contacted now, later or not at all, what keeps them back, and at which hours the others can first be reached. Nobody is called or texted.

Do it before the first day of a campaign. If most contacts are refused for a missing consent, more agents won't help.

## Find a decision

**Interaction center** → **Outbound rules** → **Decisions** lists every call and text that was made or refused, the newest first. Search by phone number, or filter by decision, way of contact and time. A decision shows each rule's answer, the evidence, the number shown, what the carrier said and who set a refusal aside.

## Say what a contact is for

Selling has the strictest rules, so everything that doesn't say what it is for counts as selling. Campaigns, broadcasts and texts from workflows have the field **What the calls and texts are for**. Choose something else only when it is true: an appointment reminder that also offers a discount is selling.

## Keep the rules reviewed

The rules come with the product. Each names the law it was read from. None of them is legal advice, so a lawyer should look at the ones you need. **Until somebody confirmed the rules of a place, no automatic call or text sells anything there.** Calls that agents dial follow the rules without a review.

1. Go to **Interaction center** → **Outbound rules** → **Rules**, and filter by a place where you have customers.
2. Select **Print**, and give the pages to your lawyer. Each rule is in plain words, with its sources and the questions that are open.
3. When they agree, select **Confirm a review**, and enter who reviewed it, where the answer is kept, and until when it counts.

Start with **United States** and **Canada**: those rules count in every state or province. The admin shows a notice 30 days before a review ends. An update of the site that changes a rule ends its review, because what was reviewed is no longer what runs.

## Be stricter than the law

**Settings** → **Outbound rules** has your own limits. They can only make the rules stricter.

- **Calling hours**: a [business hours schedule](../business-hours.md), on the person's clock.
- **Most contacts to one number**: for example 3 in 24 hours, calls and texts together.
- **Most abandoned calls**: the share of answered calls without a free agent at which the dialer stops.
- **A stop by text also ends calls**: one stop ends everything.
- **Other numbers that may be shown**: main lines at another carrier. The site knows its own numbers. A number that isn't on either list isn't shown, because showing somebody else's number can break the law.

## Troubleshooting

| What you see | What to do |
| --- | --- |
| A campaign doesn't dial and its contacts say "Nobody confirmed the outbound rules for the person's place yet." | Confirm a review for the place and for its country |
| "Something the outbound rules need can't be read right now." | A list or registry doesn't answer. Open the [do-not-call lists](do-not-call-lists.md) and look at the connection |
| "It isn't known where the person is" | Add an address or a time zone to the contact |
| "The number shown to the person isn't one of yours." | Add it as a channel endpoint, or to **Other numbers that may be shown** |
| "The number the text is sent from isn't registered for texts." | The brand and campaign of the number aren't registered with the carriers. See [channel endpoints](../channel-endpoints.md) |
