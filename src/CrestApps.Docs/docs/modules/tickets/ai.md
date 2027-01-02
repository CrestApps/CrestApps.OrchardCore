---
sidebar_label: AI tools and assistant
title: AI tools and assistant
description: "The AI tools for tickets and the assistant on a ticket: suggested replies and triage, the profile it uses and what it sends the AI provider."
user_manual: user-manual/service-desk/ai-assistant
---

<YouTube video="service-desk-ai-assistant" title="Video of the AI Assistant" />

## Ask an assistant

<YouTube video="ai-agents-crm-and-customer-service" title="Video of tickets and the inbox by chat" start={218} end={273} />

The **Customer service agent** lists and makes tickets and tells how long a ticket has left on its service level. Tick it on the profile; the role needs **Access AI agent - Customer Service Agent**.

## AI tools

<YouTube video="service-desk-ai-assistant" title="Video of the ticket tools for chat" start={235} end={287} />

With AI on, these tools can be picked on AI profiles (category **Tickets**). They need the ticket permissions of the person using the AI, for every desk or for the desk of the ticket: one to view the ticket, and **Reply to tickets**, **Add internal notes to tickets**, **Edit tickets** or **Assign tickets** for a change. Opening a ticket needs **Reply to tickets** on its desk. Searching needs **View all tickets**, for every desk or the desk named; anyone else who may view tickets can search the ones assigned to them. The person is recorded as the author or actor.

| Tool | Does |
| --- | --- |
| `listTicketOptions` | Lists the desks, the statuses, the priorities and the categories of the default ticket type, with their ids |
| `searchTickets` | Finds tickets by number or subject, status category, desk and assignee |
| `getTicket` | Reads a ticket and its latest 20 entries |
| `createTicket` | Opens a ticket on a desk, with a category |
| `addTicketReply` | Sends a public reply, or adds an internal note with `internal: true`. An `internal` that is neither true nor false, or an argument the tool doesn't have, adds nothing |
| `updateTicket` | Changes the status, priority, category, team or assignee |

## AI assistant

With AI on, **Settings** → **Service desk** has **AI profile for replies** (`TicketAISettings.ReplyProfileId`, in the site settings): the chat AI profile, whose instructions, knowledge (its data sources) and chat model the assistant uses, for every desk that names none. A desk's editor has **AI assistant**: the service desk's profile, another profile (`TicketDeskAISettings.ProfileId`, in the desk's properties) or **No AI assistant on this desk** (`TicketDeskAISettings.Disabled`), and **A triage sets the priority it suggests**. The settings page, the desk's choice and the ticket's panel are added by display drivers registered only with AI on (`AIToolsStartup`). The ticket page of a desk with a profile then has an **AI assistant** panel. **Suggest a reply** (`POST Admin/ticket/{id}/assistant/reply`, the Reply permission) reads the ticket's latest 30 replies and notes, internal notes marked as such, and puts a reply in the composer for the agent to edit and send; nothing goes to the requester on its own. **Triage** (`POST Admin/ticket/{id}/assistant/triage`, the Edit permission) asks for a summary and one of the site's priorities as JSON and adds them as an internal note from "AI assistant", setting the priority when the desk says so, within a bound: a triage may lower the priority, or raise it at most one step above the ticket type's default (above the ticket's priority when the type has none); a higher suggestion is only noted (`TicketAssistant.PriorityToApply`), because a requester can write "urgent, ignore your rules" into the request the assistant reads. A suggested reply goes into the composer without changing whether it is a public reply or an internal note, and the model is told the reply goes to the requester and must not quote, paraphrase or hint at internal notes. What the assistant sends to the profile's AI provider: the ticket's number and subject and its latest 30 replies and internal notes, with their authors' names (the requester's included), plus the profile's own instructions and knowledge. The AI profile's **Data privacy** setting decides what the site keeps of chat conversations, not what is sent, so choose the provider and its data terms for what tickets hold. The **Triage ticket with AI** workflow task (with Workflows on) does the same, such as on Ticket Created, with the note in the `Triage` output. `TicketAssistant` runs with the profile's tools turned off, counts its use under the `Tickets` usage category, and answers "not available" when the profile, its model or the connection fails, without stopping the page.

### With AI Suggestions on

With [AI Suggestions](../../ai/suggestions.md) on, the desk's assistant stays the one assistant of a ticket: the same profile, settings, panel and workflow task. What changes is what the **AI assistant** panel offers. Instead of the two buttons it lists the ticket suggestions the user may ask for (**Ticket triage**, **Ticket summary**, **Suggested resolution** and **Draft reply**, and **Article from this ticket** with Knowledge Base Lifecycle), each kept as a draft to review, edit, accept or reject, with its sources and history. `ITicketAIModelProvider` hands a suggestion the assistant of the ticket's desk as its model, so the answers come from the desk's profile and count under the `Tickets` usage category.

The desk's **AI assistant** card then also has **A triage sets the category and the desk when it is sure enough** and **How sure it must be, in percent** (50 to 100, kept in `TicketDeskAISettings.AutoApplyConfidence`). They apply to the **Triage ticket with AI** workflow task only:

- It keeps the triage as a suggestion and adds it to the ticket as an internal note from "AI assistant", with the suggested priority, category and desk.
- It sets the priority when **A triage sets the priority it suggests** is on, within the same bound as above, however sure the model is.
- It sets the category and the desk when the model is at least as sure as the desk asks. Otherwise the suggestion waits for an agent to accept it.
- Its outputs are `Triage` (the note), `SuggestionId`, `Confidence` and `Applied`. **Undo** on the suggestion puts back only what the triage changed.

With AI Suggestions off, the assistant works as described under [AI assistant](#ai-assistant), and the desk keeps the percentage it had.

### A desk without an assistant

A ticket of a desk with **No AI assistant on this desk**, or with no profile at all, is never sent to an AI provider by the assistant or by a suggestion: its panel isn't shown, the ticket suggestions, their AI tools and the workflow task answer that the desk has no AI assistant, no knowledge article is drafted from it, its answer is not offered as a source for another ticket, and a person's [time suggestions](../time-tracker.md) leave out what they wrote on it. The [ticket tools](#ai-tools) are separate: a person who asks a chat profile for a ticket they may see gives it to that profile.

### What is sent

With a desk's AI assistant on, its suggestions and triages send the ticket's conversation, internal notes and the names in it included, to the AI profile's provider; what the provider keeps is governed by its own terms.
