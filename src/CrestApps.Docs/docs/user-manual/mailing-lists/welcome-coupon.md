---
sidebar_label: Welcome Coupon
title: Give New Subscribers a Welcome Coupon
description: "Give each new address on a mailing list a one-time discount code from one of your coupons, at sign-up or once the address is confirmed, sent by e-mail or by your e-mail marketing service."
technical_manual:
  - modules/mailing-lists
---

A mailing list can thank each new subscriber with a discount code, such as *15% off your first order*. Each address gets its own code, once per list, ever.

| | |
| --- | --- |
| **Menu** | **Mailing Lists** → **Lists**, then **Edit** on a list |
| **Permission** | Manage mailing lists |
| **Feature** | Mailing List Welcome Coupon, in the **Checkout for Mailing Lists** module. It needs Checkout and Mailing Lists, and turning it on turns them on too. |

<AskYourAdmin />

<YouTube video="mailing-lists-welcome-coupon" title="Video of the welcome coupon of a mailing list" />

The welcome coupon belongs to Checkout, where your coupons live. With only Mailing Lists on, or only Checkout, no coupon option shows anywhere: turn on **Mailing List Welcome Coupon** under **Tools** → **Features** to get the **Welcome coupon** card on each list.

## Before you start: the coupon

The codes are made from one of your [coupons](../commerce/coupons.md), and work like it: the same discount, dates, products and limits.

1. Create a coupon with the discount, such as 15% off. It must be a coupon with a code the buyer types, not an automatic discount.
2. Tick **Only the generated codes work**, so the coupon's own code can't be shared.

## Turn on the welcome coupon

<YouTube video="mailing-lists-welcome-coupon" title="Video of turning on the welcome coupon of a list" start={92} end={145} />

1. On **Mailing lists** → **Lists**, click **Edit** on the list.
2. In the **Welcome coupon** card, tick **Give each new address a welcome coupon**.
3. Fill in the fields below.
4. Click **Save**.

| Field | What it does |
| --- | --- |
| **Coupon** | The coupon the codes are made from. Only coupons with a code (not automatic discounts) are listed. |
| **Code prefix** | The text each code starts with, such as *WELCOME-*: up to 12 letters, digits and dashes. |
| **Valid for (days)** | How long a code works after it is given, such as 30. Leave it empty to follow the coupon's end. A code never works after the coupon's end. |
| **Issue the code** | **Once the address is verified** (the safer choice), or **At sign-up**. |
| **Delivered by** | **The site e-mails the code**, or **The list's provider sends it from the member's profile** (for a list at an outside service such as Mailchimp, whose own welcome e-mail sends it). You can choose it only once the list's **Mailchimp** card maps **Welcome code** to a merge field; otherwise the code would never reach anyone. If the mapping is removed later, the site e-mails the code instead. |

## What a person gets

<YouTube video="mailing-lists-welcome-coupon" title="Video of what a subscriber gets" start={145} end={196} />

It depends on the list's **Confirm sign-ups** setting and on **Issue the code**:

| Confirm sign-ups | Issue the code | What the person gets |
| --- | --- | --- |
| Single opt-in | At sign-up | The welcome e-mail with the code, at once. |
| Single opt-in | Once the address is verified | The **Confirm the Address of a Subscriber** e-mail. Its button opens a page with **Confirm**. Once they click it, the code shows on the page and comes in the welcome e-mail. |
| Double opt-in | At sign-up | The code is already in the confirmation e-mail. Once they click **Confirm**, it also shows on the page and comes in the welcome e-mail. |
| Double opt-in | Once the address is verified | Once they click **Confirm**, the code shows on the page and comes in the welcome e-mail. |
| The provider confirms | Either | The code is made when the outside service says the person confirmed. The site e-mails it, unless you chose **The list's provider sends it from the member's profile**: then the code is written to the person's profile at the service right away. |

More things to know:

- A code shows on a web page only after the person confirmed their address.
- A signed-in user who signs up with the confirmed e-mail of their account gets the code by e-mail at once. The sign-up form doesn't show it.
- The welcome coupon is always e-mailed, even when the list's **Send a welcome e-mail** is off.
- People you add yourself or import never get a code, even when they confirm later. People who joined through the outside service's own form (or whom its admins added) don't get one either, as for an import; see [Mailchimp](mailchimp.md#things-to-know).

## One code per address, ever

Each address gets one code per list, ever. Unsubscribing and signing up again gives no second code. Neither does another spelling of the same mailbox, such as *john.smith+news@contoso.com* for *john.smith@contoso.com*, or a Gmail address written with or without its dots.

People you add yourself with **Add member**, that you import, or that a recipe brings in, never get a code, and neither do people who join at the outside service (a Mailchimp form, or added by a Mailchimp admin). People who join through a workflow do.

## See the codes

On the coupon's page, **Download them (CSV)** gives every code made from it. A welcome code shows the e-mail address it is for, when it ends, and the person it was given to.

A person's page under the list's [members](members.md) shows **Welcome code** and **Welcome code end** when they got a code.
