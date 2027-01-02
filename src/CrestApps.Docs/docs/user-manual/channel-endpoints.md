---
sidebar_label: Omnichannel Addresses
sidebar_position: 15
title: Omnichannel Addresses
description: "List your phone numbers, choose whether each handles calls, texts or both, pick the SMS provider and the agents who use it."
technical_manual:
  - omnichannel/management
  - omnichannel/messaging-workspace
  - contact-center/voice-routing
---

An **omnichannel address** is an address the business owns, such as a phone number. Each address is listed once, with a checkbox for each thing it is used for: **Voice calls**, **Text messages (SMS)**, or both. Addresses are what agents dial out from, what automatic SMS loads and the Messaging workspace send from, what automated inbound subjects answer on, and where incoming calls and texts are matched.

| | |
| --- | --- |
| **Menu** | **Interaction center** → **Management** → **Omnichannel addresses** |
| **Permission** | Manage omnichannel addresses |
| **Feature** | Omnichannel Channel Endpoints, which turns on with Omnichannel Management, Omnichannel Messaging Workspace or Contact Center Voice. **Voice calls** comes with Contact Center Voice, which the voice features turn on; **Text messages (SMS)** comes with SMS Messaging Channel. |

<AskYourAdmin />

<YouTube video="omnichannel-addresses" title="Video overview of omnichannel addresses: adding a number for texts and calls, and the agents who use it" />

## Add an address

<YouTube video="omnichannel-addresses" title="Video of the address list and adding a phone number used for text messages" start={44} end={122} />

1. Open **Interaction center** → **Management** → **Omnichannel addresses** and click **Add address**.
2. Under **What kind of address?**, pick the kind, such as **Phone number** or **Email address**. Only kinds that something on your site can use are offered. If none is, the page asks for a feature that uses addresses, such as Contact Center Voice or SMS Messaging Channel.
3. Enter a **Name** people will recognize and the **Phone number** in international format, such as `+17025550100`.
4. Under **Used for**, tick **Voice calls**, **Text messages (SMS)**, or both. The settings for each appear while it is ticked:
   - **Text messages**: the SMS **Provider** that owns the number, and the **Agents who text from this number**. New conversations these agents start in the messaging workspace are sent from it. Each agent texts from one number. Which entry point answers its texts is set on the entry point.
   - **Voice calls**: the **Agents who dial from this number**. Each agent dials from one number. Which entry point answers its calls is set on the entry point.

   Agents on no number's list use the default numbers chosen under **Settings** → **Contact center** → [**Default numbers**](contact-center-settings.md#default-numbers).
5. For a number that texts, choose its **Registration with the carriers**. Carriers in the United States block automated texts from a number without a registered brand and campaign, so those aren't sent from it. A Telnyx number is checked at Telnyx, whatever you choose.
6. Add an optional **Description** and click **Save**.

An **Email address** has an **Email** box under **Used for**. Its **Email** card sets how the address sends (**Sender name**, **Signature**, **Send through**, **Default subject**) and how its mail arrives (**Receive mail by**). See [Email channel](../omnichannel/email.md#add-an-email-address).

<YouTube video="messaging-email-setup" title="Video of adding an email address" start={184} end={253} />

To add a number set up like an existing one, open the existing address's **Actions** menu and choose **Clone**. The form opens with its kind, what it is used for, its description and its SMS provider. Enter the new number and a name, pick its agents, and click **Save**. The number and the agents who dial or text from it are not copied, because each agent dials and texts from one number.

<YouTube video="omnichannel-addresses" title="Video of cloning a number" start={122} end={149} />

A number is listed once. To use a number for calls and texts, tick both on the same address rather than adding it twice. The kind of address cannot be changed after it is created, and addresses cannot be deleted.

The address list shows each address's kind, what it is used for, its number and its SMS provider as badges under its name.

Numbers that were listed once per channel before addresses had capabilities were merged into one address when the site was upgraded, with the settings of both.

<YouTube video="omnichannel-addresses" title="Video of voice calls, the agents who dial and the caller ID precedence" start={149} end={188} />

## Buy a Telnyx number

The video goes through the Telnyx Numbers page: the list, buying a number, the caller name and releasing a number.

<YouTube video="telephony-telnyx-numbers" title="Video of the Telnyx Numbers page: the list, buying a number, the caller name and releasing" />

With Telnyx as the phone provider, **Settings** → **Communication** → **Telnyx numbers** lists the numbers on the Telnyx account. **Buy a number** searches the numbers for sale by country, area code, city, state or digits, and whether they can text; **Buy** orders one on the voice connection in the Telnyx settings and adds it here as a phone address. On the list, type a **Caller name** and **Set** to change the name the number shows on the phones it calls (the box takes 15 characters; letters, digits and spaces are kept and any other character is dropped; carriers take a few days to show it), and **Release** gives a number back to Telnyx. Buying and keeping numbers is billed by Telnyx.

On a site whose Telnyx account has no numbers, or whose API key is missing or wrong, the list says **Nothing here!** and a red message at the top says that Telnyx did not list the numbers and to check the API key in the Telnyx settings. Check that message first when the list is empty. A search that finds nothing says **Nothing found.**

The same is in the [AI API](../ai/conversations-api.md) under `api/ai/v1/carrier-numbers`: search (`GET available`), buy (`POST orders`), list, release and set the caller name.

### Numbers carriers flag as spam

<YouTube video="telephony-telnyx-numbers" title="Video of what to do when carriers flag a number as spam" start={208} end={238} />

When a carrier's call analytics label a number as spam, its calls are refused with SIP 608, and a person who blocked it as unwanted refuses them with SIP 607. Each refusal of a call placed from one of your numbers is counted, and the Telnyx numbers list shows a **spam rejections** badge on a number refused in the last 30 days, with the count. The API's number list has the same count as `spamRejections`, and `lastSpamRejectionUtc`. A number with rejections reaches fewer people with every call: register it with the carriers' call analytics, or buy another number and stop calling from it.

## Inbound routing for calls

Calls to a number are routed by the [inbound entry point](entry-points-and-ivr.md) that picks it under **Numbers**. The entry point decides the queue or agent, the opening hours, the phone menu and voicemail.

## Inbound routing for texts

Texts to a number are routed by the [text entry point](entry-points-and-ivr.md#text-entry-points) that picks it under **Numbers**. The entry point decides the queue or agent, how a queue hands the conversations out, the opening hours and the auto-replies. See [Messaging workspace](messaging.md).
