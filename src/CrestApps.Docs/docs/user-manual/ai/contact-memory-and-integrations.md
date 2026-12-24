---
sidebar_label: Contact Memory and Integrations
title: Contact Memory and Integrations
description: Let the AI remember each contact across calls, texts and chats, send signed webhooks to other systems, and connect calendars and CRMs with workflows.
technical_manual:
  - ai/contact-memory-and-integrations
---

The AI can remember each customer from one conversation to the next, on every channel. Workflows send what happened to your other systems, signed so they can trust it, and connect the AI to your calendar and your CRM.

| | |
| --- | --- |
| **Menu** | **Artificial Intelligence** → **Profiles**, **Design** → **Workflows**, **Settings** → **Webhooks**, and your contacts |
| **Permission** | Manage AI profiles, Manage workflows, and edit contacts |
| **Feature** | AI Chat for the two profile options, and Omnichannel Management for contacts. AI Webhooks for webhook subscriptions. Workflows for the webhooks and integrations. |

<AskYourAdmin />

<YouTube video="ai-contact-memory-and-integrations" title="Video overview of contact memory and integrations" />

The video covers why the AI needs to remember each contact, how the note, the profile options, the workflow tasks and the webhook subscriptions fit together, and each task below.

## Contact memory

<YouTube video="ai-contact-memory-and-integrations" title="Video of turning on contact memory" start={95} end={147} />

Each contact can have a short note, up to 2,000 characters, of what the AI remembers about them: preferences, facts that are still true, and anything still open, such as a refund they are waiting for. The note is shared by every AI profile and every channel, so a customer who texted last week is remembered when they call.

Turn it on for each AI profile, on the **Data processing and metrics** tab:

| Option | What it does |
| --- | --- |
| **Use contact memory** | When a call or a text is with a known contact, the AI starts with what it remembers about them. |
| **Save to contact memory** | When a conversation with a known contact ends, the note is rewritten from it. Resolved matters are dropped and new ones added. |

The note is rewritten when the conversation is closed: a phone call's as soon as the call ends, and a text or chat conversation's after the profile's **Session inactivity timeout (minutes)** (30 minutes by default). The post-session analysis and the **AI Chat Session Closed** workflow event run at the same moment. Website chats with anonymous visitors have no contact, so they neither read nor write memory.

Memory works the same for leads: a call or text with a lead reads and writes the lead's note. When the lead is converted, its note moves to the contact it became, or is added to the note of the contact it was merged into.

<YouTube video="ai-contact-memory-and-integrations" title="Video of seeing and correcting a note" start={147} end={190} />

To see or correct a note, open the contact. **What the AI remembers** shows the note: edit it, or empty it to make the AI forget.

To build a note from a contact's past conversations, for example after turning memory on, tick **Rebuild from past conversations** on the contact and save. The note is written again from the contact's past AI calls, texts and chats, oldest first, as if each had just ended (at most the 50 oldest). It runs after the save, so reload the contact a moment later to see it.

<YouTube video="ai-contact-memory-and-integrations" title="Video of choosing what is remembered" start={190} end={215} />

What the AI keeps in a note follows built-in instructions. To change them, for example to keep only open orders or to write the note in another language, go to **Settings** → **Artificial intelligence** and write your own **Memory instructions** under **Contact memory**. Leave them empty to go back to the built-in ones. The note is kept to 2,000 characters either way.

:::note[Payment details and secrets]
The note is written by the utility model, which is told never to keep card numbers, passwords or other secrets. Still, check the notes of profiles that handle sensitive matters, and leave **Save to contact memory** off where it is not needed.
:::

### Update memory from a workflow

<YouTube video="ai-contact-memory-and-integrations" title="Video of updating memory from a workflow" start={215} end={253} />

The **Update Contact Memory** task (under **AI conversations**) rewrites a contact's note from a finished conversation, whatever the profile's own setting. Use it when only some conversations should be remembered, for example after an **If/Else** on the disposition. **Conversation** defaults to the session the event was raised for, and **Contact** to the contact the call or text was with.

## Send signed webhooks

<YouTube video="ai-contact-memory-and-integrations" title="Video of sending a signed webhook" start={253} end={307} />

The **Send Signed Webhook** task (under **HTTP**) posts JSON to another system, signed with a secret you share with that system, so it can check that the request came from your site and is not an old one sent again.

| Field | What to write |
| --- | --- |
| **URL** | The address to post to. |
| **Event name** | A name the receiver uses to tell your webhooks apart, such as `conversation.evaluated`. |
| **Body** | The JSON to send, as Liquid. The default sends everything the workflow started with. |
| **Signing secret** | A long random string, given to the receiver too. It is kept encrypted and never shown again; leave it empty to keep it. |
| **Attempts** | How many times to try when the receiver times out, is busy or fails, a few seconds apart. |

Each request carries these headers, the same as the commerce webhooks:

| Header | Holds |
| --- | --- |
| `X-Webhook-Id` | A unique ID for the delivery, the same on every attempt. |
| `X-Webhook-Event` | The event name. |
| `X-Webhook-Timestamp` | When it was signed, in seconds since 1970. |
| `X-Webhook-Signature` | `v1=` followed by the HMAC-SHA256, in lowercase hex, of the timestamp, a dot and the body, keyed with the secret. |

The receiver computes the same signature and compares, and refuses a timestamp more than a few minutes old.

The task goes on by **Delivered** or **Failed**. What happened is in `Workflow.Output.Webhook`: its `StatusCode`, `Attempts` and `Error`.

For example, start a workflow with **AI Conversation Evaluated**, tick **Only conversations that failed**, and add **Send Signed Webhook** with **Event name** `conversation.failed_qa` to tell your QA tool.

## Webhook subscriptions

<YouTube video="ai-contact-memory-and-integrations" title="Video of webhook subscriptions" start={307} end={352} />

With the **AI Webhooks** feature on, AI events are offered to the webhooks under **Settings** → **Webhooks**, next to the commerce events, and are sent to another system without a workflow.

This video adds a webhook, picks the AI events, reads the deliveries and then changes, moves and removes webhooks.

<YouTube video="ai-webhooks" title="Video of AI Webhooks: adding a webhook, the AI events, the deliveries and managing them" />

Click **Add webhook**, enter the **Name** and the **URL** (HTTPS), leave the **On** switch on, and choose the events to send: tick **Every event, those added later too**, or tick the events you want under **AI**. Save, and the webhook's page shows the **Signing secret** to copy into the receiver. Webhooks you had added under **Artificial intelligence** → **Webhooks** were moved there, with the same secret.

The form shows these events:

<YouTube video="ai-webhooks" title="Video of the AI events a webhook can send" start={134} end={184} />

| Event on the form | Event in the body | Sent when |
| --- | --- | --- |
| AI conversation started | `conversation.started` | An AI conversation starts, on any channel. |
| AI conversation ended | `conversation.ended` | An AI conversation ends. |
| AI conversation analyzed | `conversation.analyzed` | A conversation's analysis finishes, with its extracted fields and results. |
| AI call handed to a person or transferred | `conversation.transferred` | An AI call is handed to a person or transferred to a number. |
| AI conversation scored | `conversation.evaluated` | A conversation is scored, by a QA cohort, a test or a workflow. |
| AI alert triggered | `alert.triggered` | An AI alert rule crosses its threshold. |
| AI alert resolved | `alert.resolved` | An AI alert rule is back within its threshold. |

The body is JSON: `{ "id": "...", "event": "conversation.ended", "createdUtc": "...", "data": { ... } }`, signed with the same headers as the **Send Signed Webhook** task above. Events are sent once the conversation's work is saved, so a slow receiver never holds up a conversation.

Click **Deliveries** to see what was sent: each event, the receiver's answer and the number of attempts. Use **Filter by status** to show only the ones that failed.

<YouTube video="ai-webhooks" title="Video of the deliveries of a webhook: status, attempts, send again and the test event" start={184} end={244} />

A delivery that isn't answered with a 2xx status is tried again after 1, 5 and 30 minutes, then 2, 6, 12 and 24 hours; an address on the site's own network is refused at once, and the page says so. **Send again** sends a delivery once more, and **Send a test event** sends `webhook.ping` to check the receiver.

To change a webhook, click **Edit**: you can switch it **Off** without deleting it, change the events, and click **New secret** when the receiver must get a new signing secret (the old one stops working at once). **Delete** removes the webhook and its deliveries. A role needs the **Manage webhooks** permission to do any of this.

To move webhooks to another site, add the **Webhook subscriptions** step to a deployment plan under **Tools** → **Deployments**. An AI profile can also manage webhooks in a chat: on its **Capabilities** tab, give it the **Webhooks agent** and the **Webhooks** tools.

## Calendars

<YouTube video="ai-contact-memory-and-integrations" title="Video of connecting calendars and CRMs with workflows" start={352} end={397} />

Workflows connect the AI to a booking service that has an API, such as Cal.com, Calendly or your own system:

1. Create a workflow that starts with **AI Tool Called**, with an **HTTP Request** to the service's *available times* API, using `{{ Workflow.Input.Arguments.date }}`, and **Set Output** with the times it returns.
2. Create a second one that books a time from `{{ Workflow.Input.Arguments.time }}` and the customer's details.
3. Create a **Workflow** tool instance for each (see [Automate AI conversations](conversation-workflows.md)), described as *Finds free appointment times on a date* and *Books an appointment at a time the customer chose*, and add both to the AI profile.

Keep the service's API key in the HTTP Request's headers. Built-in connections to Google Calendar and Microsoft 365 are not available yet.

## CRMs

The same way, workflows keep a CRM such as HubSpot or Salesforce up to date:

- **Look a caller up before the AI answers**: in an **AI Conversation Starting** workflow, an **HTTP Request** to the CRM's search API with `{{ Workflow.Input.CustomerAddress }}`, then **Set Conversation Variables** with what it returns.
- **Let the AI update a record**: a **Workflow** tool instance whose workflow calls the CRM's update API.
- **Log the conversation**: an **AI Chat Session Post-Processed** workflow with an **HTTP Request** that creates a CRM activity with the summary and the transcript.
- **Start an AI call from the CRM**: the CRM's own automation calls the [AI API](../../ai/conversations-api.md) (`POST /api/ai/v1/calls`) with an API key, or an **HTTP Request Event** workflow that runs **Create AI Activity**. You make the key under **Artificial intelligence** → **API keys** (see [API Keys](api-keys.md)): a server key, with the calls area ticked and a role that may create activities. This part of the video makes that key.

<YouTube video="ai-api-keys" title="Video of making a server key for a CRM that starts AI calls" start={81} end={166} />

Built-in CRM connectors, with field mappings and scheduled imports, are not available yet.
