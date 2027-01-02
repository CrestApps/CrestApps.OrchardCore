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
- **The caller's rights.** Asked from a record's page, a kind reads only what the signed-in user can see and checks their permission inline before it reads anything (for example, a ticket kind uses the ticket's desk permissions and the user's ticket scope). There is no per-kind permission list: `RequestAISuggestions` lets a person ask, and the kind decides about which records. The AI tool of a kind declares `AISuggestionToolPolicy<TKind>` as its [access rule](./tools.md#who-may-call-a-tool): before every call it checks `RequestAISuggestions` and asks the kind's `CanSuggestAsync`, which makes the check the record's page makes, so only a signed-in person who may use the record can call it. The kind then reads only what that person can see, and keeps its own rules, such as a solved ticket for an article or a draft or rejected expense report for a receipt. A kind implements `CanSuggestAsync` with the same check its `SuggestAsync` makes. A ticket triage a workflow asks for runs as the site, through the ticket's desk.
- **A draft.** Nothing is applied, sent or published when a suggestion is made. Accepting it applies the (possibly edited) text through the owning module's own service, as the person who accepted it, with that person's permissions checked again. A suggestion is applied once: **Accept** and **Undo** take the suggestion's lock, read it again and check it may still move (pending or applied for Accept; accepted or applied for Undo) before anything is applied, and save inside the lock, so a second click or an Accept on a rejected suggestion changes nothing.
- **Auto-apply.** Only the ticket triage of a workflow can apply itself, and only what its desk allows: see [Ticket suggestions](#ticket-suggestions). The suggestion is then `AutoApplied`, noted on the ticket and can be undone.
- **Kept.** Each suggestion records its kind, record, user, model, prompt template, confidence, the text, the parsed result, the records it used (`Sources`), and who decided it and when.
- **Audited.** With Orchard Core's Audit Trail on, each decision (accepted, rejected, undone or applied on its own) is an **AI suggestions** Audit Trail event, as the person who decided, without the suggestion's text.
- **Limited per user.** Asking for a suggestion is in the per-user rate-limit group `ai-suggestions-suggest`: 30 requests in ten minutes. AI Suggestions depends on Orchard Core's Rate Limits, so the limit is always on. The `suggest*` AI tools allow each user 30 suggestions in ten minutes of their own, counted apart from the page's. With AI Suggestions on, the desk assistant answers a ticket only through suggestions. A failing model gives a message and stores nothing.
- **Templates.** Every prompt is an AI template (`Templates/Prompts/*.md` of the owning module), rendered with the record's data. Prompts are never string literals.
- **The model.** `IAISuggestionModel` (`DeploymentAISuggestionModel`) uses the site's utility AI deployment, else its default one. Each call is metered under the `Suggestions` usage purpose. A kind whose record has a model of its own passes it as `AISuggestionRequest.Model`: a ticket's suggestions are answered by its desk's AI assistant and metered under the `Tickets` category.

## Kinds

| Kind | Module | Record | Accepting it |
| --- | --- | --- | --- |
| `TicketTriage` | Tickets | Ticket | Sets the category, priority and desk. |
| `TicketSummary` | Tickets | Ticket | Adds the summary as an internal note. |
| `TicketResolution` | Tickets | Ticket | Adds the steps as an internal note; the related solved tickets and articles shown are only those the user can see. |
| `TicketDraftReply` | Tickets | Ticket | Puts the edited reply in the reply box; the agent sends it. |
| `TimeEntries` | Time Tracker | A day of the user's own time | Logs the accepted entries for the user; time on a record whose module keeps time (`AddTimeEntryRecordSource`, such as tickets and project tasks) is logged as that module's own, so it is charged and billed like time logged on the record. An entry is logged only where the user could log it by hand (each `ITimeEntryRecordAccess` rule is asked: a ticket that is closed, that they may not reply to or whose desk records no time, or a task they may not log on, or a project they neither manage nor are on the team of, is left out), as is an entry whose work stage can no longer be chosen, and they are told what was left out. Someone whose time an external time clock keeps logs none. When nothing can be logged, the suggestion stays open. Sources are `ITimeActivitySource`s (timeline activity when Timeline is on); an `ITimeActivityTextRule` keeps the text about a record from the model, as Tickets does for a desk without an AI assistant. |
| `ReceiptExtraction` | Expenses | An expense report | Adds an expense with the fields read from the receipt. Needs a vision-capable deployment. |
| `ArticleFromTicket` | Knowledge Base | A solved ticket | Creates a draft knowledge article linked to the ticket. |
| `ProjectPlan` | Projects | An estimate | Creates a draft project with the suggested phases and tasks. |
| `ProfessionalServicesInsightExplanation` | Professional Services Analytics | An [insight card](../modules/professional-services-analytics.md#insight-cards) | Puts the explanation and next step on the card, drafted from the reasons the user sees. |

Each kind is also an AI tool (`suggest{Kind}`) when the AI Agent feature is on, carried by the **AI suggestions agent** (`ai-suggestions-agent`), so an assistant can ask for one; the answer still waits on the record's page. The module that owns a kind registers its tool (`AddCoreAITool<AISuggestionTool<TKind>>`) and adds it to the agent with `services.AddAISuggestionsAgentTools(toolName)` in a startup that requires AI Suggestions and the AI Agent feature, so AI Suggestions names no module and the agent carries only the tools of the modules that are on. See [AI suggestion tools](./tools.md#ai-suggestion-tools).

## Ticket suggestions

The [AI assistant of the ticket's desk](../modules/tickets/ai.md#with-ai-suggestions-on) answers every suggestion about a ticket, with the desk's AI profile. A desk without an assistant has no ticket suggestions, and its tickets are not sent to a model, not even as a source of another suggestion. The desk's **AI assistant** card says what the **Triage ticket with AI** workflow task sets on its own; the rest waits for an agent.

## Extending

Add a kind with `services.AddAISuggestionKind<TKind>()`, deriving from `AISuggestionKindBase`. Implement `CanSuggestAsync` and `SuggestAsync` (check the user's rights, gather the record, return a request naming the template and how to read the answer), `AcceptAsync` (apply through your module's service as the user) and, if it can apply itself, `UndoAsync`. Render the `AISuggestionsPanel` shape with `SubjectKind` and `SubjectId` (and a `Title`, if the panel should have another name) on the record's page; it offers the kinds whose `CanSuggestAsync` allows the user. Return an `AIModelAnswer` with an `Error` from your own `IAISuggestionModel` when it can't answer, to tell the user why. A kind that reads a ticket, in any module, asks `ITicketAIModelProvider` (Tickets.Core) for its model and reads nothing when there is none. `IAISuggestionObserver` hears every created, decided, auto-applied and undone suggestion.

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
| `RequestAISuggestions` | Ask for a suggestion about a record they may see and change. Security critical, since each request calls the AI model. The Professional Services recipe gives it to its staff roles, but not to Security Administrator or the portal roles. |
| `ViewAllAISuggestions` | See every suggestion under **Artificial intelligence** → **Suggestions**. Others see their own. |
| `ManageAISuggestions` | Decide or undo any suggestion. |

## Evaluation

Each kind has an evaluation test that runs the evaluation set in `tests/fixtures/psa/analytics/ai-evaluation/` against a deterministic fake model and compares the scores with a recorded baseline. No test calls a live model.
