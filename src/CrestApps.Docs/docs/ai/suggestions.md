---
sidebar_label: AI Suggestions
title: AI Suggestions
description: "Drafts and labels an AI model writes for one record as the signed-in user (ticket triage, summary, suggested resolution, draft reply, time entries, receipt fields, a knowledge article, a project plan), kept with the model, prompt and confidence until a person accepts or rejects them."
user_manual:
  - user-manual/ai/suggestions
---

| | |
| --- | --- |
| **Feature Name** | AI Suggestions |
| **Feature ID** | `CrestApps.OrchardCore.AI.Suggestions` |
| **Depends on** | AI, AI Prompting, Rate Limits, Resources (its admin list filters) |

AI Suggestions is the building block for one AI answer about one record that a person then accepts or rejects. It owns the `AISuggestion` record, the **Artificial intelligence** → **Suggestions** list, the panel shown on a record's page and the rules every suggestion follows. Modules add the **kinds**: what is asked, how the answer is read and what accepting it does.

## Rules

- **Who may ask.** Every request calls a model, so asking for a suggestion needs `RequestAISuggestions`, on a record's page and through an AI tool. Without it the panel shows the suggestions the person already has and no buttons. A workflow asks as the site.
- **The caller's rights.** Asked from a record's page, a kind reads only what the signed-in user can see and checks their permission inline before it reads anything (for example, a ticket kind uses the ticket's desk permissions and the user's ticket scope). There is no per-kind permission list: `RequestAISuggestions` lets a person ask, and the kind decides about which records. The AI tool of a kind declares `AISuggestionToolPolicy<TKind>` as its [access rule](./tools.md#who-may-call-a-tool): before every call it checks `RequestAISuggestions` and asks the kind's `CanSuggestAsync`, which makes the check the record's page makes, so only a signed-in person who may use the record can call it. The kind then reads only what that person can see, and keeps its own rules, such as a solved ticket for an article or a draft or rejected expense report for a receipt. A kind implements `CanSuggestAsync` with the same check its `SuggestAsync` makes. A suggestion asked for by a workflow runs as the site and is limited to what the kind allows the site to do.
- **A draft.** Nothing is applied, sent or published when a suggestion is made. Accepting it applies the (possibly edited) text through the owning module's own service, as the person who accepted it, with that person's permissions checked again. A suggestion is applied once: **Accept** and **Undo** take the suggestion's lock, read it again and check it may still move (pending or applied for Accept; accepted or applied for Undo) before anything is applied, and save inside the lock, so a second click or an Accept on a rejected suggestion changes nothing.
- **Auto-apply.** Only ticket triage can apply itself, and only when its desk turns it on and the model's confidence is at least the desk's threshold. A ticket's text comes from outside, so what it can change without a person is limited: the category, and a priority under the top one. A suggested move to another desk or the top priority is left out and named in the note on the ticket, and when nothing else is left the whole triage waits for a person. The suggestion is then `AutoApplied`, noted on the ticket and can be undone.
- **Kept.** Each suggestion records its kind, record, user, model, prompt template, confidence, the text, the parsed result, the records it used (`Sources`), and who decided it and when.
- **Audited.** With Orchard Core's Audit Trail on, each decision (accepted, rejected, undone or applied on its own) is an **AI suggestions** Audit Trail event, as the person who decided, without the suggestion's text.
- **Limited per user.** Asking for a suggestion is in the per-user rate-limit group `ai-suggestions-suggest`: 30 requests in ten minutes. AI Suggestions depends on Orchard Core's Rate Limits, so the limit is always on. A failing model gives a message and stores nothing.
- **Templates.** Every prompt is an AI template (`Templates/Prompts/*.md` of the owning module), rendered with the record's data. Prompts are never string literals.
- **The model.** `IAISuggestionModel` (`DeploymentAISuggestionModel`) uses the site's utility AI deployment, else its default one. Each call is metered under the `Suggestions` usage purpose.

## Kinds

| Kind | Module | Record | Accepting it |
| --- | --- | --- | --- |
| `TicketTriage` | Tickets | Ticket | Sets the category, priority and desk. |
| `TicketSummary` | Tickets | Ticket | Adds the summary as an internal note. |
| `TicketResolution` | Tickets | Ticket | Adds the steps as an internal note; the related solved tickets and articles shown are only those the user can see. |
| `TicketDraftReply` | Tickets | Ticket | Puts the edited reply in the reply box; the agent sends it. |
| `TimeEntries` | Time Tracker | A day of the user's own time | Logs the accepted entries for the user. Sources are `ITimeActivitySource`s (timeline activity when Timeline is on). |
| `ReceiptExtraction` | Expenses | An expense report | Adds an expense with the fields read from the receipt. Needs a vision-capable deployment. |
| `ArticleFromTicket` | Knowledge Base | A solved ticket | Creates a draft knowledge article linked to the ticket. |
| `ProjectPlan` | Projects | An estimate | Creates a draft project with the suggested phases and tasks. |
| `PsaInsightExplanation` | PSA Analytics | An [insight card](../modules/psa-analytics.md#insight-cards) | Puts the explanation and next step on the card, drafted from the reasons the user sees. |

Each kind is also an AI tool (`suggest{Kind}`) when the AI Agent feature is on, carried by the **AI suggestions agent** (`ai-suggestions-agent`), so an assistant can ask for one; the answer still waits on the record's page. The module that owns a kind registers its tool (`AddCoreAITool<AISuggestionTool<TKind>>`) and adds it to the agent with `services.AddAISuggestionsAgentTools(toolName)` in a startup that requires AI Suggestions and the AI Agent feature, so AI Suggestions names no module and the agent carries only the tools of the modules that are on. See [AI suggestion tools](./tools.md#ai-suggestion-tools).

## Ticket triage per desk

Each desk has **Apply an AI triage on its own when the model is sure enough** and **Confidence it needs, in percent** (50 to 100) on its editor. The **Suggest Ticket Triage** workflow task asks for a triage; above the threshold it sets the category and a priority under the top one, and leaves another desk or the top priority to an agent; otherwise the whole triage waits for an agent.

## Extending

Add a kind with `services.AddAISuggestionKind<TKind>()`, deriving from `AISuggestionKindBase`. Implement `SuggestAsync` (check the user's rights, gather the record, return a request naming the template and how to read the answer), `AcceptAsync` (apply through your module's service as the user) and, if it can apply itself, `UndoAsync`. Render the `AISuggestionsPanel` shape with `SubjectKind` and `SubjectId` on the record's page. `IAISuggestionObserver` hears every created, decided, auto-applied and undone suggestion.

## Data portability and automation

| Item | Name |
| --- | --- |
| Recipe step | `AISuggestions` |
| Deployment step | AI Suggestions |
| Workflow events | AI Suggestion Created, Accepted, Rejected, Auto-Applied, Undone |
| Workflow task | Reject AI Suggestion |
| Report data source | AI Suggestions (data set `AISuggestions`: kind, record, state, accepted, confidence, model, user, decided by and when) |

## Permissions

| Permission | Grants |
| --- | --- |
| `RequestAISuggestions` | Ask for a suggestion about a record they may see and change. Security critical, since each request calls the AI model. The PSA recipe gives it to its staff roles, but not to Security Administrator or the portal roles. |
| `ViewAllAISuggestions` | See every suggestion under **Artificial intelligence** → **Suggestions**. Others see their own. |
| `ManageAISuggestions` | Decide or undo any suggestion. |

## Evaluation

Each kind has an evaluation test that runs the evaluation set in `tests/fixtures/psa/analytics/ai-evaluation/` against a deterministic fake model and compares the scores with a recorded baseline. No test calls a live model.
