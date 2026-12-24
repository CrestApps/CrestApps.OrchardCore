---
sidebar_label: Mailing Lists
title: Mailing Lists
description: "Collect newsletter subscribers on your site: create a mailing list, choose how a sign-up is confirmed, write the e-mails people get, and see who unsubscribed."
technical_manual:
  - modules/mailing-lists
---

A mailing list collects the e-mail addresses of people who want your news, such as a weekly newsletter. People join from a sign-up form on your site. You decide, for each list, whether people must confirm their address first. With Checkout on, you can also give each new address a welcome coupon.

| | |
| --- | --- |
| **Menu** | **Mailing Lists** → **Lists** |
| **Permission** | View the members of mailing lists (to see the lists), Manage mailing lists (to add and change lists) |
| **Feature** | Mailing Lists |

<AskYourAdmin />

<YouTube video="mailing-lists" title="Video of creating a mailing list and reading the Mailing Lists page" />

The site keeps every list and every person on it, with the proof of what they agreed to. A list can live on your site or at an outside e-mail marketing service, such as [Mailchimp](mailchimp.md). Mailing lists don't write or send newsletters themselves: you send them from your e-mail marketing service, or from a [Marketing campaign](../commerce/marketing.md) or an Email Messaging Channel broadcast that goes to a list (see [Send to a list](#send-to-a-list)).

## Pages about mailing lists

| Page | What it covers |
| --- | --- |
| [Members](members.md) | Who is on a list, a person's page, adding a person, unsubscribing and erasing |
| [Sign-up Form](signup-form.md) | The form visitors use to join a list |
| [Welcome Coupon](welcome-coupon.md) | A one-time discount code for each new address |
| [Mailchimp](mailchimp.md) | Keeping a list in a Mailchimp audience |
| [E-mail Preferences Page](email-preferences.md) | The page the unsubscribe link in every e-mail opens |

The sections below also cover [workflows](#workflows), [reports and deployment](#reports-and-deployment) and [sending to a list](#send-to-a-list).

## Create a list

<YouTube video="mailing-lists" title="Video of creating a mailing list" start={78} end={213} />

1. On **Mailing lists** → **Lists**, click **Add mailing list**.
2. Fill in the **General** card. Give the list a **Name** people see, such as *Weekly news*, and a **Technical name**, such as *weekly-news*.
3. In the **Confirmation** card, choose how a sign-up is confirmed (see [How a sign-up is confirmed](#how-a-sign-up-is-confirmed)).
4. In the **Provider** card, choose **Where the list lives**. Keep **This site** unless you use an outside service.
5. Fill in the **Welcome coupon** card if you want to give new people a discount code. The card shows only when the **Mailing List Welcome Coupon** feature (in the **Checkout for Mailing Lists** module, which needs Checkout) is on. See [Welcome Coupon](welcome-coupon.md).
6. Click **Save**. The message *The mailing list has been created.* confirms it.

To put the list on a page, add a [sign-up form](signup-form.md).

### General

| Field | What it does |
| --- | --- |
| **Name** | The name people see on the sign-up form, in the e-mails and on the e-mail preferences page, such as *Weekly news*. |
| **Technical name** | A unique name for recipes and workflows: letters, digits, dashes and underscores, starting with a letter. |
| **Description** | What the list sends and how often, such as *Our news and offers, every Friday*. It shows under the name. |
| **Consent text** | What people agree to when they sign up, shown on the sign-up form. Each person keeps the text they agreed to as proof of consent. |
| **Offer the list to people** | When this is off, the sign-up form doesn't offer the list, the sign-up form and workflows can't add people to it, and it can't be chosen for a Marketing campaign. You can still add and import people yourself, and people can still unsubscribe. |
| **Show on the e-mail preferences page** | Offers the list to everyone on the [e-mail preferences page](email-preferences.md), so a person can join it there. People on the list always see it there. |
| **Send a welcome e-mail** | Sends a welcome e-mail when a person is subscribed. A welcome offer, such as a welcome coupon, is always e-mailed, even when this is off. |

### Confirmation

| Field | What it does |
| --- | --- |
| **Confirm sign-ups** | **Double opt-in: the site e-mails a confirmation link**, **Single opt-in: people are subscribed at once**, or **The provider sends its own confirmation e-mail**. |
| **Confirmation link works for (days)** | Between 1 and 30 days (7 when you create a list). After that, the link's page offers to send a new link. |
| **Skip the confirmation for signed-in users with a confirmed e-mail** | A signed-in user who signs up with the confirmed e-mail of their account is subscribed and verified at once, without a confirmation e-mail. |

### Provider

| Field | What it does |
| --- | --- |
| **Where the list lives** | **This site**, or an outside service such as **Mailchimp** when its feature is on. The site always keeps every person and the proof of their consent. An outside service gets each change and sends its own changes back. |

When you choose **Mailchimp** and save, a **Mailchimp** card shows. See [Mailchimp](mailchimp.md).

## How a sign-up is confirmed

<YouTube video="mailing-lists" title="Video of how a sign-up is confirmed" start={141} end={192} />

<YouTube video="mailing-lists-sign-up-form" title="Video of the confirmation page of a sign-up" start={193} end={232} />

| Confirm sign-ups | What happens when a person signs up |
| --- | --- |
| **Double opt-in: the site e-mails a confirmation link** | The person is **Pending** and gets an e-mail with a link. The link opens a page with a **Confirm** button. Once they click it, they are **Subscribed**. This proves the person owns the address, and it is expected in many countries. |
| **Single opt-in: people are subscribed at once** | The person is **Subscribed** at once. But if the address unsubscribed from all marketing before, it gets a confirmation e-mail first, so nobody can sign up another person who said stop. |
| **The provider sends its own confirmation e-mail** | The person is **Pending**, and the outside service (such as Mailchimp) sends its own confirmation e-mail. When the person confirms there, the service tells the site, and they are **Subscribed**. A service that can't confirm addresses falls back to the site's confirmation e-mail. |

More things to know:

- The page the confirmation link opens (**Confirm your subscription**, or **Confirm your e-mail address** for a subscriber claiming a welcome offer) changes nothing until the person clicks **Confirm**. E-mail security scanners that open every link don't subscribe anyone.
- If the link expired, or a newer link was sent, the page says so and offers **Send me a new link**.
- One address gets at most 3 confirmation e-mails per list in 15 minutes.
- The sign-up form shows the same message whether or not the address was already on the list, so nobody can find out who is subscribed.
- An address that bounced (**Cleaned**) must confirm again, whatever the list says.
- Sign-ups never confirmed are deleted after 30 days.
- When a person confirms, they also say yes to your marketing again. If they are a store customer, their **Send me news and offers** box is ticked.

## The e-mails people get

| E-mail | When |
| --- | --- |
| **Confirm a Sign-Up** | A sign-up must be confirmed. It has a **Confirm my subscription** button. If a welcome offer, such as the welcome coupon, is given at sign-up, it is in it. |
| **Welcome** | A person is subscribed and the list sends a welcome e-mail, or a welcome offer was given. |
| **Confirm the Address of a Subscriber** | A person is subscribed on a list without confirmation, and a welcome offer, such as the welcome coupon, waits until they confirm their address. It has a **Confirm and get my gift** button. |

Every e-mail ends with a link to unsubscribe or change their e-mail preferences.

### Write your own e-mails

You can replace the e-mails the site writes with your own.

| | |
| --- | --- |
| **Menu** | **Settings** → **Mailing Lists** |
| **Permission** | Manage the mailing lists settings |
| **Feature** | Mailing Lists |

<AskYourAdmin />

<YouTube video="mailing-lists-emails-and-consent-settings" title="Video of the mailing list e-mail layout and templates" start={149} end={218} />

1. On **Settings** → **Mailing lists**, find the **E-mail layout** card, and one card for each e-mail: **Confirm a Sign-Up**, **Welcome** and **Confirm the Address of a Subscriber**.
2. Optionally, fill in the **Layout**: HTML around every mailing list e-mail, such as your logo and address, with `{{ Content }}` where the e-mail goes.
3. For each e-mail you want to change, tick **Use my template**, then write the **Subject** and the **Body**.
4. Click **Save**.

In a template you can write these values:

| Write | To show |
| --- | --- |
| `{{ Content }}` and `{{ Subject }}` | The e-mail as the site would send it, and its subject. |
| `{{ List.Name }}` and `{{ List.Description }}` | The list's name and description. |
| `{{ Member.Name }}` and `{{ Member.Email }}` | The person's name, when they gave it, and their address. |
| `{{ Links.Verify }}` | The confirmation or claim link. |
| `{{ Links.Unsubscribe }}` | The unsubscribe link. Keep it in every template. |
| `{{ Values.WelcomeCode }}`, `{{ Values.WelcomeCodeUrl }}` and `{{ Values.WelcomeCodeExpires }}` | The [welcome coupon](welcome-coupon.md): its code, the link that applies it at checkout, and when it ends, in your site's time zone. Only when the e-mail carries one. Other features add their own values the same way. |
| `{{ Blocks }}` | The cards other features add, such as **Your welcome offer**. The e-mail as the site builds it (`{{ Content }}`) already shows them. |

If a template can't be used, the site says why when you save. An e-mail whose template fails is sent as the site built it.

## Choose how the proof of consent keeps addresses

<YouTube video="mailing-lists-emails-and-consent-settings" title="Video of the Proof of Consent card" start={101} end={149} />

| | |
| --- | --- |
| **Menu** | **Settings** → **Mailing Lists** |
| **Permission** | Manage the mailing lists settings |
| **Feature** | Mailing Lists |

<AskYourAdmin />

On **Settings** → **Mailing lists**, the **Proof of consent** card, in its field **Keep the address of a sign-up**, says how the site keeps the internet address a person signed up and confirmed from:

| Choice | What it keeps |
| --- | --- |
| **Hashed (recommended)** | Only a hash made with a random key of your site. It can confirm that a given address is the one recorded, but can't show the address. |
| **Encrypted** | The address, encrypted with your site's keys. It shows on the person's page and in the proof of consent. |
| **Plain text** | The address as it is. |
| **Disabled** | No address. |

Encrypted and Plain text are stronger proof if a mail provider asks for it. A change applies to new sign-ups at once, and to the people already on your lists in the background; an address already hashed stays hashed.

## When people unsubscribe

Every mailing list e-mail has an unsubscribe link. It opens the [e-mail preferences page](email-preferences.md), where the person can leave the list, or stop all your marketing e-mail.

A person is also unsubscribed from every list when they:

- click **Stop all marketing e-mail** on the e-mail preferences page;
- unsubscribe through the link in an older Marketing campaign e-mail;
- untick **Send me news and offers** in their store account, or you untick **Accepts marketing** on their customer record.

A person who stopped all marketing can still join a list again later. They then confirm their address first.

On a list kept at an outside service, people can also unsubscribe there. The service tells the site.

## Send to a list

A [Marketing campaign](../commerce/marketing.md) can go to the members of a list: in the campaign's **General** card, choose **The members of a mailing list** in **Send to**, then the **Mailing list**. Only lists with **Offer the list to people** on can be chosen. With the Email Messaging Channel on, a broadcast can go to a list too.

<YouTube video="mailing-lists-workflows-and-campaigns" title="Video of sending a campaign to a list" start={210} end={272} />

## Workflows

With Workflows on, the workflow editor's **Activities** list has a **Mailing lists** category. Two tasks put people on and take them off lists, and three events start a workflow when a member changes.

<YouTube video="mailing-lists-workflows-and-campaigns" title="Video of the mailing list workflow tasks and events" start={75} end={210} />

| Activity | What it does |
| --- | --- |
| **Subscribe to Mailing List** (task) | Signs an address up as the list says. It takes the **Mailing list** (its technical name), the **E-mail**, an optional **Name** and a **Sign-up place**; each can use Liquid, such as `{{ Request.Form.email }}` for a form. On a double opt-in list the person still gets a confirmation e-mail and stays pending until they confirm. The outcomes are **Done**, and **Failed** for a list that was not found or a sign-up the list refused. The person shows **Workflow** under **Joined through**, and the workflow's name is kept as the place they agreed. |
| **Unsubscribe from Mailing List** (task) | Unsubscribes an address from one list, or from every list when **Mailing list** is empty. The outcomes are **Done**, and **Failed** when no address was given or the named list was not found. |
| **Mailing list member subscribed**, **Verified** and **Unsubscribed** (events) | Start a workflow when a member of a list becomes subscribed, proves they own the address, or is unsubscribed or cleaned. The workflow gets the list, and the member's e-mail, name, status and source. |

A workflow that signs people up must ask first: put the list's consent text beside a box on your form, and run the task only when the box is ticked.

## Reports and deployment

With the Report Builder on, build a report on the data source **Mailing lists** and its data set **Mailing list members**: group the members by list and status, or by where they signed up. Reading it needs **View the members of mailing lists**. See the [Report Builder](../report-builder/index.md).

<YouTube video="mailing-lists-import-and-reports" title="Video of reporting on mailing list members and moving lists to another site" start={191} end={285} />

With Deployment on, a deployment plan has two steps for the move to another site: **Mailing lists** exports every list with its settings, without its members, and **Mailing list members** exports the members with the evidence of their consent. Members are personal data: add the second step to a plan only when you move them to a site you trust.

## Delete a list

On **Mailing lists** → **Lists**, click **Delete** in the list's actions, then confirm. The people on it are kept until you erase them, so a list deleted by mistake can be restored from a recipe without losing the proof of consent.

## Troubleshooting

<YouTube video="mailing-lists-emails-and-consent-settings" title="Video of the base URL that mailing list e-mails need" start={78} end={101} />

| Problem | What to do |
| --- | --- |
| Nobody gets the e-mails | Your site's e-mail must be set up. Ask your administrator. |
| No confirmation or welcome e-mail goes out | Your site needs its base URL (**Settings** → **General**). The Mailing Lists pages show a warning until it is set. |
| The list shows **Provider not available** | The outside service's feature is off. Sign-ups still work, and the changes wait on your site until the feature is on again; then they go to the service. Ask your administrator to turn the feature on under **Tools** → **Features**. |
| The list shows **not synced** | Some changes didn't reach the outside service. See [Members](members.md#people-marked-not-synced). |
| The list isn't on the sign-up form | Check that **Offer the list to people** is on, and that the form offers the list. |
