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
| **Menu** | The **AI suggestions** panel on a ticket, an expense report or an estimate; **Artificial intelligence** → **Suggestions** for the list |
| **Permission** | Ask for AI suggestions, and the permissions of the record itself (you can only ask about what you can see and change, on its page and in a chat); View all AI suggestions to see everyone's |

<AskYourAdmin />

## Ask for a suggestion

1. Open the record: a ticket, an expense report or an estimate.
2. In the **AI suggestions** panel, click what you need:
   - On a ticket: **Ticket triage**, **Ticket summary**, **Suggested resolution**, **Draft reply**, and on a solved ticket **Article from this ticket**.
   - On an expense report: **Expense from a receipt**, then choose the receipt.
   - On an estimate: **Project plan from this estimate**.
3. The suggestion opens as a draft with the model's confidence. Edit the text if you need to.
4. Click **Accept** to apply it, or **Reject** it (you can say why in **Why you reject it**).

Accepting does what the suggestion is for: a triage sets the category, priority and desk; a summary or resolution is added as an internal note; a draft reply goes into the reply box for you to send; an expense is added to the report; an article or a project is created as a draft for you to finish.

To have your time entries suggested for a day, ask the AI assistant (for example, "suggest my time entries for today"). It drafts them from the work you did that day, without the time you already logged.

## Automatic triage

A desk can let the AI triage its new tickets on its own. In the desk's editor, tick **Apply an AI triage on its own when the model is sure enough** and set **Confidence it needs, in percent**. A workflow with the **Suggest Ticket Triage** task asks for the triage. When the model is at least that sure, the ticket's category and priority are set without a person. The rule never moves a ticket to another desk or gives it the top priority: the note on the ticket says what it left for you. What it set is noted on the ticket and listed under **Artificial intelligence** → **Suggestions** as **Applied by a rule**, where **Undo** reverts it. Otherwise it waits for an agent to accept it.

## The list

**Artificial intelligence** → **Suggestions** lists your suggestions (everyone's with View all AI suggestions), with the record, the state, the model and its confidence. Filter it by kind or state, and open one to see the text and the records it used.
