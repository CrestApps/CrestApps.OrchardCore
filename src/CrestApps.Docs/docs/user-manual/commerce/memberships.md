---
sidebar_label: Memberships
title: Memberships
description: "Sell memberships that open content to members, for one person or a whole household: visit packs and drop-in passes used at a front-desk check-in with member cards, renewal reminders, renewed by buying again, and ended by a refund, a cancellation or its end date."
technical_manual:
  - modules/memberships
---

Sell a membership: buying it makes the buyer a member, and what's for members opens to them, such as articles, guides or downloads only members see.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Memberships**, **Commerce** → **Member check-in** |
| **Permission** | Manage memberships; Check members in, for front-desk staff |
| **Feature** | Memberships, with Content Access Control to keep content for members |

<AskYourAdmin />

This video shows how to sell a membership, keep content for members, what a member sees, and how memberships end:

<YouTube video="memberships" title="Narrated video overview of memberships" />

To try it, run the **Memberships sample** recipe under **Configuration** → **Recipes**. It adds a Member role, a members' article, and an Annual Membership at $49.

## Sell a membership

<YouTube video="memberships" title="Video of selling a membership" start={73} end={107} />

1. Under **Access control** → **Roles**, add a role for members, such as **Member**.
2. Add the **Membership** part to a product's content type. On the product, under **Membership**, tick the roles members are in.
3. Enter how many **Days a membership lasts**, such as 365, or 0 for one that doesn't end.
4. Optionally, set the rest:
   - **People it covers**: 1 for one person, or more for a family or household. The buyer counts as one.
   - **Visits**: how many visits each one bought gives, such as 10 for a visit pack or 1 for a drop-in pass. Leave 0 when visits aren't counted.
   - **Renewal reminder**: how many days before the end date the buyer is reminded to renew, or 0 for no reminder.

A visit pack doesn't need roles: it can just count visits.

<YouTube video="memberships" title="Video of buying a membership and what a member sees" start={138} end={177} />

Buying it makes the buyer a member at once. Buying it again while still a member adds the days to when it ends. Buyers sign in to buy a membership, since it's for their account. They see theirs under **Memberships** in their account.

The list on **Commerce** → **Memberships** filters by status: **Active**, **Expired** or **Ended early**, and shows every membership by default.

## People and member cards

Every person on a membership gets a member card: a 10-character number and a QR code. Under **Memberships** in their account, the buyer chooses **Cards and people** to see every card, on their phone or printed, and to add people by name until the membership is full, or take someone off. Someone they take off can't use their card any more.

Under **Commerce** → **Memberships**, open a membership to see its people and cards, the visits left and its latest check-ins. Here you can add a person by name, by choosing the user, contact or customer they are, or both. A person who is a user also gets the membership's roles, and sees it under **Memberships** in their own account with their own card.

## Check members in

Under **Commerce** → **Member check-in**, scan the QR code on the member's card or phone, or type the number. Spaces, dashes and lower case don't matter. The page says whether they're welcome:

- **Welcome, *name***: one visit was used, when the membership counts visits, and the visit is recorded.
- ***Name* already checked in today**: no visit is used a second time the same day.
- ***Name* has no visits left**, ***name*'s membership has ended**, or **No membership has this card**: they can't come in on it.

To give front-desk staff only this page, give their role the **Check members in** permission.

## Renewal reminders

When **Renewal reminder** is set and the **Notifications** feature is on, the buyer gets a notification that many days before the membership ends, with a link to renew. Buying it again sets a new end date and reminds again before that one.

## Keep content for members

<YouTube video="memberships" title="Video of keeping content for members with the Role Picker" start={107} end={138} />

With **Content access control** on, add the **Role Picker** part to a content type, and in its settings tick that it restricts who sees the content. On each item, choose the roles that can see it, such as Member. Anyone else who opens it is asked to sign in, or told they don't have access. Administrators see everything.

## When a membership ends

<YouTube video="memberships" title="Video of managing and ending memberships" start={177} end={214} />

A membership ends:

- On its end date.
- When its order is canceled.
- When its order is refunded in full.
- When you choose **End now** under **Commerce** → **Memberships**, which refunds nothing and ends it at once, as **Ended early**. Under **Commerce** → **Memberships** you can search by member and filter by **Active**, **Expired** or **Ended early**.

A member's session keeps the roles it had when they signed in, so a member who has just bought (or lost) a membership may need to sign in again before the roles apply.

When it ends, the buyer and everyone it covers are taken out of the roles it gave them, unless another membership still gives them those roles. Anyone who was in a role before buying stays in it. Their cards stop working at check-in.
