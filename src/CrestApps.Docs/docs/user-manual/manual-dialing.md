---
sidebar_label: Manual Dialing and Compliance
sidebar_position: 41.5
title: Manual Dialing and Compliance
description: What happens when an agent dials a number by hand from the soft phone, which calls are blocked, and why.
technical_manual:
  - omnichannel/outbound-rules
  - contact-center/agents-queues-dialer
  - telephony/index
---

A call an agent dials by hand, from the soft phone keypad or by clicking a phone number, is not part of a campaign: there is no dialer profile, no retry rule and no abandonment cap. It is still checked before it is placed, by the same [calling rules](administration/calling-rules.md) as a campaign's calls.

| | |
| --- | --- |
| **Where** | The soft phone keypad, and the call button next to a phone number on a contact |
| **Feature** | Telephony, which turns on Outbound Rules |
| **Set up by** | A manager, under **Settings** → **Outbound rules** |

<AskYourAdmin />

## What is checked

<YouTube video="do-not-call-lists" title="Video of where the do-not-call lists are checked: imports, the dialer and calls dialed by hand" start={57} end={102} />

| Check | What it does |
| --- | --- |
| **Stops** | The call is refused when the person asked not to be called. |
| **Do-not-call lists** | A sales call is refused when the number is on your own list or on a national or state [do-not-call registry](administration/do-not-call-lists.md). |
| **Hours** | The call waits when it is too early or too late where the person is, or on a day the law closes. Your own hours can be shorter. |
| **How often** | The call waits when the person was contacted too often lately, where the law or your site has a limit. |
| **The number you show** | It has to be one of your numbers. |
| **A number that cannot be read** | A number that cannot be turned into a full international number cannot be checked, so the call is refused. Type the number with its country code. |
| **Extensions** | A call to a colleague's [extension](extensions.md) is never checked: it stays inside your own phone system. |
| **Emergency numbers** | Emergency numbers can never be dialed, and cannot be added to the allowed short codes. |

<YouTube video="telephony-calls" title="Video describing the numbers the phone refuses: emergency, premium-rate and short numbers" start={67} end={94} />

Short numbers, such as a carrier service number, are refused unless they are listed under **Allowed short codes** in [Phone and SMS provider setup](telephony-settings.md#choose-the-default-provider-and-soft-phone-options).

<YouTube video="telephony-soft-phone-administration" title="Video of the Soft Phone tab and its Allowed short codes" start={38} end={102} />

A call counts as a sales call until a manager says otherwise: **Settings** → **Outbound rules** → **Calls and texts by a person** has **What the calls and texts are for**. Change it only when your agents never sell on the phone.

## What the agent sees

The soft phone does not place the call and shows the reason, for example *The person asked not to be contacted this way.*, *The number is on a national do-not-call registry.* or *It's outside the hours in which the person can be contacted.*, and from when the call is possible.

Every call is recorded with the decision about it. See [Find a decision](administration/calling-rules.md#find-a-decision).

## If a call you need is refused

- **The person asked to stop:** do not call. If the customer asked to be called again, update the contact's communication preferences first.
- **On a list:** the number is refused for everyone. Ask the person who manages the lists whether it should be there.
- **Outside the hours:** call when the phone says it is possible. If the customer just asked you to call now and you have the permission, select **Call anyway** and write the reason. Your name and the reason are kept with the call.
