---
sidebar_label: AI Suggestions
title: AI Suggestions
description: "Ask the AI model for a draft about the record you are on (a ticket triage, summary, resolution or reply, your time entries, an expense from a receipt, a knowledge article, a project plan), check it, then accept or reject it."
technical_manual:
  - ai/suggestions
---

An **AI suggestion** is a draft the AI model writes about the record you are looking at. Nothing changes until you accept it, and you can edit it first.

| | |
| --- | --- |
| **Menu** | The **AI assistant** panel on a ticket; the **AI suggestions** panel on an expense report or an estimate; **Artificial intelligence** → **Suggestions** for the list |
| **Permission** | Ask for AI suggestions, and the permissions of the record itself, on its page and in a chat (you can only ask about what you can see and change); View all AI suggestions to see everyone's |

<AskYourAdmin />

## Ask for a suggestion

1. Open the record: a ticket, an expense report or an estimate.
2. In the **AI suggestions** panel (**AI assistant** on a ticket), click what you need:
   - On a ticket: **Ticket triage**, **Ticket summary**, **Suggested resolution**, **Draft reply**, and on a solved ticket **Article from this ticket**.
   - On an expense report: **Expense from a receipt**, then choose the receipt.
   - On an estimate: **Project plan from this estimate**.
3. The suggestion opens as a draft with the model's confidence. Edit the text if you need to.
4. Click **Accept** to apply it, or **Reject** it (you can say why in **Why you reject it**).

Accepting does what the suggestion is for: a triage sets the category, priority and desk; a summary or resolution is added as an internal note; a draft reply goes into the reply box for you to send; an expense is added to the report; an article or a project is created as a draft for you to finish.

To have your time entries suggested for a day, ask the AI assistant (for example, "suggest my time entries for today"). It drafts them from the work you did that day, without the time you already logged. Accepting them logs only what you could log yourself: an entry for a ticket that has closed since, for example, is left out and you are told why. If another time clock keeps your time, such as your payroll system's, nothing is logged here.

## Automatic triage

A workflow with the **Triage ticket with AI** task triages tickets on its own, such as every new one. The desk's **AI assistant** card says what the triage may set: see [AI assistant](../service-desk/ai-assistant.md#with-ai-suggestions). The triage is noted on the ticket. When it was applied, it is listed under **Artificial intelligence** → **Suggestions** as **Applied by a rule**, where **Undo** puts back what it changed. Otherwise it waits there, and on the ticket, for an agent to accept it.

## The list

**Artificial intelligence** → **Suggestions** lists your suggestions (everyone's with View all AI suggestions), with the record, the state, the model and its confidence. Filter it by kind or state, and open one to see the text and the records it used.
