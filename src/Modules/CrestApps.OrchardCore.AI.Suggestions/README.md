# AI Suggestions

One AI answer about one record that a person accepts or rejects: a ticket triage, summary, suggested resolution or draft
reply, the day's time entries, an expense read from a receipt, a knowledge article from a solved ticket, a project plan
from an estimate. Each suggestion is made for the signed-in user and, asked from a record's page, reads only what they
can see. Asking needs the `RequestAISuggestions` permission and is limited per user (the feature depends on Orchard
Core's Rate Limits). The AI tools make the same check before every call and read the same. It is kept with the
model, the prompt template and the confidence until it is decided. Only a ticket triage a workflow asks for can apply
itself, as far as its desk allows, and that is recorded and can be undone. The AI assistant of the ticket's desk answers
the suggestions about a ticket.

| Feature | ID |
| --- | --- |
| AI Suggestions | `CrestApps.OrchardCore.AI.Suggestions` |

- **Menus:** **Artificial Intelligence > Suggestions**; the **AI Suggestions** panel on an expense report and an
  estimate, and the **AI assistant** panel on a ticket.
- **Records:** `AISuggestion` in the `AISuggestions` collection.
- **Kinds:** added by Tickets, Time Tracker, Expenses, Knowledge Base and Projects with `AddAISuggestionKind<T>()`;
  prompts are templates in each module's `Templates/Prompts`.
- **Extension points:** `AISuggestionKindBase`, `IAISuggestionService`, `IAISuggestionModel`, `IAISuggestionObserver`,
  `AISuggestionTool<TKind>` with `AddAISuggestionsAgentTools(...)`, which each module calls to add its tools to the
  AI Suggestions Agent.
- **Integrations:** AI usage metering (purpose `Suggestions`), recipes, deployments, workflows and the AI Suggestions
  report data source.

See the Technical Manual page **AI Suggestions** and the User Manual page **AI Suggestions**.
