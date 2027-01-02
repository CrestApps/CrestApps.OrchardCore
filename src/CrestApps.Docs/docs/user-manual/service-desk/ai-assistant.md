---
sidebar_label: AI Assistant
title: Let the AI Assistant Help
description: "Let an AI profile suggest replies and triage tickets on a desk, with what it may change and what it sends to the AI service."
technical_manual:
  - modules/tickets/ai
---

With AI turned on, an AI profile can draft replies for your agents and triage new tickets.

| | |
| --- | --- |
| **Menu** | **Settings** → **Service Desk**; **Service Desk** → **Desks**, for each desk |
| **Permission** | Manage ticket settings to choose the profile; **Reply to tickets** for **Suggest a reply**; **Edit tickets** for **Triage** |
| **Feature** | Tickets, with AI |

<AskYourAdmin />

The video chooses the profile, suggests a reply, triages a ticket, builds a workflow that triages every ticket and gives a chat assistant the ticket tools.

<YouTube video="service-desk-ai-assistant" title="Video of the AI Assistant" />

## Set it up

1. Go to **Settings** → **Service desk** and choose the **AI profile for replies**: a chat AI profile with the instructions and knowledge your agents should answer from. See [AI profiles](../ai/profiles.md).
2. Every desk uses it, unless you edit a desk and choose another profile under **AI assistant**, or **No AI assistant on this desk**.
3. On the desk, tick **A triage sets the priority it suggests** to have a triage change the priority too.

<YouTube video="service-desk-ai-assistant" title="Video of choosing the profile" start={72} end={135} />

## Use it on a ticket

Tickets on a desk with a profile show an **AI assistant** card in the right column:

- **Suggest a reply** writes a reply into the reply box from the conversation. Read it, change it, then send it; nothing is sent until you do, and it stays a public reply or an internal note as you had chosen.
- **Triage** adds an internal note with a short summary and a suggested priority. When the desk lets it, it may lower the priority, or raise it at most one step above the ticket type's default; anything higher is only noted for an agent, so a requester can't talk their way to the top.
<YouTube video="service-desk-ai-assistant" title="Video of suggesting a reply" start={135} end={184} />

- **Suggest a reply** writes a reply into the reply box from the conversation. Read it, change it, then send it; nothing is sent until you do, and it stays a public reply or an internal note as you had chosen.
- **Triage** adds an internal note, written by **AI assistant**, with a short summary and a suggested priority.

<YouTube video="service-desk-ai-assistant" title="Video of triaging a ticket" start={184} end={235} />

When the desk lets it, a triage may lower the priority, or raise it at most one step above the ticket type's default. Anything higher is only noted, and the note's last line then starts with **Not set**: an agent decides, so a requester can't talk their way to the top.

When the profile, its model or the connection fails, the card says the assistant isn't available, and the rest of the page works as usual.

## What it sends

<YouTube video="service-desk-ai-assistant" title="Video of what the assistant sends" start={287} end={317} />

The assistant sends the ticket's number and subject and its latest 30 replies and internal notes, names included, to the AI service of the profile you chose. Pick a service whose data terms fit what your tickets hold. [Protected information](./protected-information.md) is never sent.

## Triage every new ticket

To triage every new ticket, add the **Triage ticket with AI** task to a workflow that starts with **Ticket Created**: open **Design** → **Workflows**, create a workflow, add the event **Ticket Created** (leave its desks and types empty to start for every desk) and the task **Triage ticket with AI**, and connect the event's **Done** to the task. The task is in the category **Tickets**, and shows only when Workflows and an AI feature are on. See [Workflows](../workflows.md).

## Ticket tools for chat

Tickets also come as tools for any chat AI profile, apart from the assistant on a ticket. Edit the profile under **Artificial Intelligence** → **Profiles**, open the tab **Capabilities**, and tick tools in the category **Tickets**: **List ticket options**, **Search tickets** and **Get ticket** read; **Create ticket**, **Add ticket reply**, **Update ticket**, **Prepare ticket replies** with **Send ticket replies**, **Merge tickets**, **Link ticket** and **Log ticket time** write, so give them only to a profile whose users should change tickets. They need the Orchard Core AI Agent feature, and act with the permissions of the person chatting. See [the technical guide](../../modules/tickets/ai.md).

You can then ask, for example:

- "Which support tickets miss their target before 1 pm?" lists them, soonest first, with the time of each.
- "Move T-58 to the Field service desk and plan two hours for tomorrow at 9." You need to be allowed to edit tickets on both desks.
- "T-58 asks the same as T-50. Merge them." The assistant shows what it is about to do and waits for your approval, because a merge can't be undone.
- "Tell everyone with an open ticket about the printers that a technician comes at 2 pm." The assistant shows every reply with its ticket and who reads it, and asks you once. A ticket somebody answers or changes before you say yes is left out, and it tells you which.
- "Log 45 minutes on T-50." The time goes to your own time record.
- "What does T-61 ask me to approve?", then "Approve it", when you are one of its approvers. You don't need access to the desk.

Logging time needs Time Tracker, and approvals need Ticket Approvals.
