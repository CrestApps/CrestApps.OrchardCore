---
sidebar_label: E-mail Preferences Page
title: The E-mail Preferences Page
description: "What people see when they click the unsubscribe link in a mailing list or campaign e-mail: leave one list, or stop all your marketing e-mail, while the e-mails they asked for still come."
technical_manual:
  - modules/consent
---

Every mailing list e-mail and every Marketing campaign e-mail ends with an unsubscribe link. The link opens your site's e-mail preferences page, where the person decides what to stop. This page explains what they see, so you can answer their questions.

| | |
| --- | --- |
| **Page** | The unsubscribe link at the end of a mailing list or campaign e-mail |
| **Permission** | None: the link itself lets the person in, without an account |
| **Feature** | E-mail Preferences (turned on by Mailing Lists, Marketing and the Email Messaging Channel) |

<AskYourAdmin />

<YouTube video="email-preferences-page" title="Video of the e-mail preferences page: leaving a list, choosing lists, and stopping all marketing e-mail" />

## What the person sees

<YouTube video="email-preferences-page" title="Video of leaving a list and choosing lists on the e-mail preferences page" start={75} end={158} />


Opening the page changes nothing. The person must click a button, so an e-mail security scanner that opens every link unsubscribes nobody.

| The link came from | The page asks | Buttons |
| --- | --- | --- |
| A mailing list e-mail | *Unsubscribe from Weekly News?* | **Unsubscribe** leaves that list. **Stop all marketing e-mail** leaves every list and stops all your marketing. |
| A Marketing campaign e-mail | *Unsubscribe from all marketing e-mail?* | **Unsubscribe** stops all your marketing. |
| A list that was deleted since | *Unsubscribe from our marketing e-mail?* | **Stop all marketing e-mail**. |
| A messaging broadcast, or an e-mail your automation sent first | *Unsubscribe from our e-mail?* | **Unsubscribe** stops all your e-mail to the address, and ticks **Do not email** on every contact that holds it. |

After leaving one list, the page offers **Stop all marketing e-mail** too.

Below the buttons, **Your subscriptions** lists every mailing list the address is on, and the lists you offer to everyone (**Show on the e-mail preferences page**), each with a switch. The person turns lists on or off and clicks **Save preferences**. Turning a list off leaves the others as they are. Turning one on signs them up, and a list that asks people to confirm sends its confirmation e-mail first.

After **Save preferences** the page says what happened: *Your preferences are saved.*, then, for a list that asks people to confirm, *We sent an e-mail to ...: confirm it to get ... again.*, and, for a list that could not be turned on, that it can't be turned on for the address. Under the switch of a list that waits for its confirmation, the hint reads *Waiting for you to confirm by the e-mail we sent.*

When the person stops all marketing, the page tells them that e-mails they asked for, such as order and account notices, still come.

## What "Stop All Marketing E-mail" does

<YouTube video="email-preferences-page" title="Video of stopping all marketing e-mail" start={158} end={219} />

- The person leaves every mailing list, also lists kept at an outside service such as Mailchimp.
- No Marketing campaign goes to the address.
- If they are a store customer, their box is unticked: **Send me news and offers** on the customer's own account page, **Accepts marketing** on the customer's record in the admin.
- The site keeps the request for the address, even when the person is not a customer or a contact, and even after you erase their data for a privacy request.
- Order notices, replies to their questions and other e-mails they asked for still come. A CRM contact's **Do not email** box is not ticked.

A person who stopped all marketing can still join a list again later, with the [sign-up form](signup-form.md). They confirm their address first, and confirming says yes to your marketing again.

## One-click unsubscribe in mail apps

The page also accepts the one-click unsubscribe that mail apps such as Gmail send. Campaigns and broadcasts sent from an e-mail address that uses its own SMTP server ask the mail app to show its unsubscribe button, and that button does what the link does. Other e-mails your site sends can't ask for the button, so people use the link at the end of the e-mail. Campaigns sent by an outside service such as Mailchimp carry that service's own unsubscribe link, and the service tells your site when someone uses it.

## When the link doesn't work

<YouTube video="email-preferences-page" title="Video of a link that does not work any more" start={219} end={243} />

A link works for about 400 days. An old or damaged link shows *This link doesn't work any more.* and asks the person to use the link in a newer e-mail.

The links need your site's base URL (**Settings** → **General**). Without it, mailing list e-mails and Marketing campaigns don't go out.

## Moving opt-outs to another site

The site keeps the request to stop marketing for each address. With Deployment on, a deployment plan has a step **Address opt-outs** (category **Communication**) that exports all of them, so a site you move to can honor them from the first day. The opt-outs hold e-mail addresses and phone numbers: add the step only for a site you trust.
