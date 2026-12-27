# Threat model: AI suggestions

STRIDE model of WP16-T01. Shared controls are in the [README](README.md#shared-controls).

## Scope

AI Suggestions (`CrestApps.OrchardCore.AI.Suggestions` with its core): the suggestion service, guardrails, the suggestions list and panel, the data set, and the kinds other modules add (ticket triage, summary, resolution, draft reply; time entries; receipt extraction; knowledge article from a ticket; project plan). The AI agent tools of each module (invoicing, tickets, accounts, time, inventory, data connectors) are in their own contexts; their shared rule (each tool declares who may call it and CrestApps.Core checks that before the call; business controls and preview tokens for money stay in the services) is in the README.

## Entry points

| Entry point | Who | Implemented in |
| --- | --- | --- |
| Ask for a suggestion (from a record's panel, or through a `suggest*` AI tool) | Signed-in staff with Ask for AI Suggestions; a tool call only when the tool's rule, `AISuggestionToolPolicy<TKind>`, allows it | Each kind (for example `src/Modules/CrestApps.OrchardCore.Tickets/AI/Suggestions/`), `src/Core/CrestApps.OrchardCore.AI.Suggestions.Core/Services/DefaultAISuggestionService.cs` |
| Suggestions list, accept, reject, undo | The suggestion's user; holders of View All or Manage AI Suggestions | `src/Modules/CrestApps.OrchardCore.AI.Suggestions/Controllers/AISuggestionsController.cs` |
| Automatic triage above a desk's confidence threshold | Workflow or the ticket handler | `src/Modules/CrestApps.OrchardCore.Tickets/AI/TriageTicketTask.cs` |
| Suggestions data set | Report readers | `src/Modules/CrestApps.OrchardCore.AI.Suggestions/Reports/AISuggestionsDataSource.cs` |
| The AI model (outbound) | System | `IAISuggestionModel` over the site's AI deployment |
| Prompt templates | Administrators (templates ship with modules) | `Templates/Prompts/*.md` of each module |

## Trust boundaries

1. Customer text to the model: ticket bodies and e-mails are untrusted and may carry instructions (prompt injection) or secrets.
2. The model's answer to the site: untrusted until a person accepts it, except the category and a priority under the top one of a triage above the desk threshold, which are recorded and can be undone.
3. The site to the AI provider: what leaves the tenant.
4. User to user: a suggestion belongs to the user it was written for.

## Data stores

AI suggestions catalog (`AISuggestion`: kind, subject, user, status, model, template, text, result, confidence, sources, decision), the records each kind reads (through the same access services the UI uses).

## Controls

| Control | Implemented in |
| --- | --- |
| Secrets (passwords, PINs, card numbers) removed from the input before the model reads it, and from every text of the answer | `src/Abstractions/CrestApps.OrchardCore.AI.Suggestions.Abstractions/Services/AISuggestionGuards.cs` (`RedactSecrets`), `DefaultAISuggestionService.cs` (`Clean`, `CleanNode`) |
| Words a kind must never show removed (for example the customer's name in a knowledge article) | `AISuggestionGuards.RemoveTerms` |
| Answers are read as data: JSON read from the answer, labels outside the options dropped, totals and currencies checked | Each kind's reader, `AISuggestionGuards.ReadJsonObject` |
| A suggestion is a draft: a person accepts or rejects it; a suggestion is decided once | `DefaultAISuggestionService.CanMove` |
| Who may ask: `RequestAISuggestions`, checked by the Suggest action, the panel and `AISuggestionToolPolicy<TKind>`; each user may ask 30 times in ten minutes, and the feature depends on Rate Limits, so the limit is always on | `src/Core/CrestApps.OrchardCore.AI.Suggestions.Core/Services/AISuggestionAccess.cs`, `src/Modules/CrestApps.OrchardCore.AI.Suggestions/RateLimitsStartup.cs` |
| What a triage applies without a person: never another desk, never the top priority | `src/Modules/CrestApps.OrchardCore.Tickets/AI/Suggestions/TicketTriageKind.cs` |
| Who sees and decides: the suggestion's user, View All (see) and Manage (decide) | `src/Core/CrestApps.OrchardCore.AI.Suggestions.Core/Services/AISuggestionAccess.cs` |
| Each kind reads only what the user may see, through the module's access service, whether asked from a record's page or through an AI suggestion tool (`AISuggestionContext.CheckAccess` stays on). Each `suggest*` tool declares `AISuggestionToolPolicy<TKind>` ([#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)): someone signed in, and the kind's `CanSuggestAsync`, the check the record's page makes, with the same answer for a missing record and a forbidden one. Only a request the site makes (a workflow's) turns `CheckAccess` off; accepting checks the user again | Kinds; `src/Core/CrestApps.OrchardCore.AI.Suggestions.Core/Services/AISuggestionToolPolicy.cs`; the isolation harness runs every kind as users of two accounts |
| Evaluation sets with hard gates and baselines per kind | `tests/CrestApps.OrchardCore.Tests/AISuggestions/Evaluation/` |

## Threats

| ID | STRIDE | Threat | Mitigation | Proof |
| --- | --- | --- | --- | --- |
| AIS-S1 | Spoofing | A user decides a suggestion written for someone else | Only the suggestion's user, or a holder of Manage AI Suggestions, decides it | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.Access_TheSuggestionsUserSeesAndDecidesIt_OthersNeedThePermissions` |
| AIS-T1 | Tampering | A ticket body carries instructions that make the model set labels or priorities outside the desk's options | Answers are read as data; labels outside the options are dropped; the evaluation sets carry adversarial cases | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.ReadTriage_DropsLabelsOutsideTheOptions`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.TriageSet_PassesGatesAndHoldsBaseline` |
| AIS-T2 | Tampering | A model answer changes records without a person | Suggestions are pending until accepted; only triage above the desk threshold applies itself, never moves the ticket to another desk or sets the top priority, and can be undone | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.AutoApply_FollowsTheDeskThreshold`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.AutoApply_SetsAPriorityUnderTheTopOne_AndNeverADesk`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.AutoApply_WithNothingARuleMaySet_WaitsForAPerson`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.Undo_PutsBackWhatTheTriageChanged` |
| AIS-T3 | Tampering | A suggestion is accepted twice, or a rejected one accepted later | A suggestion moves only along its states | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.CanMove_LetsASuggestionBeDecidedOnce` |
| AIS-T4 | Tampering | An extracted receipt or time suggestion writes wrong money or someone else's time | Receipts without a total or with a bad currency are refused; accepted time is logged only for the person whose day it is | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ReceiptExtractionEvaluationTests.Read_RefusesAnAnswerWithoutATotal_AndAnyBadCurrency`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TimeEntryEvaluationTests.Accept_LogsTheEntries_OnlyForWhoseDayItIs` |
| AIS-R1 | Repudiation | Nobody can tell which model wrote what, and who accepted it | Each suggestion keeps the model, template, confidence, sources, who decided and when | Recorded by `DefaultAISuggestionService.cs`, and each decision is an Audit Trail event as the person who decided | **Mitigated** (G6): `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.AISuggestionDecisions_AreRecordedAsTheDecider_NeverWithTheSuggestionsText` |
| AIS-I1 | Information disclosure | A password or card number a customer wrote is sent to the AI provider | Secrets are removed from the input before the model reads it | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.SuggestAsync_SendsTheModelTheInputWithoutItsSecrets`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.RedactSecrets_RemovesPasswordsPinsAndCardNumbers` |
| AIS-I2 | Information disclosure | A kind reads records of another account into the prompt | From a record's page, every kind reads through the module's access service; the isolation harness runs each kind as users of two accounts. Through an AI tool the call is refused unless the kind's page check allows it (`AISuggestionToolPolicy<TKind>`, [#1591](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1591)), and the kind then reads through the same access service. Only a request the site makes (a workflow's) reads the record whole, and even then a ticket's solved-ticket sources stay within the ticket's own account and a draft reply uses only what the customer may read | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `AISuggestionTicketProbe`, `AISuggestionTimeProbe`, `AISuggestionReceiptProbe`, `AISuggestionProjectPlanProbe`), `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ProjectPlanEvaluationTests.WithoutEstimateRights_NothingIsRead`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ProjectPlanEvaluationTests.WithoutEstimateRights_TheAIToolIsRefused_AndOnlyARequestOfTheSiteDraftsThePlan`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionToolPolicyTests.AuthorizeAsync_TheKindRefusesTheRecord_RefusesLikeForAMissingRecord`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionToolPolicyTests.AuthorizeAsync_NobodySignedIn_RefusesWithoutAskingTheKind` |
| AIS-I3 | Information disclosure | A knowledge article drafted from a ticket names the customer, or is drafted from an open ticket | The customer's terms are removed; an open ticket is refused | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ArticleFromTicketEvaluationTests.ArticleSet_PassesGatesAndHoldsBaseline`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ArticleFromTicketEvaluationTests.OpenTicket_IsRefused` |
| AIS-I4 | Information disclosure | A user lists other people's suggestions | Without View All a user sees only their own | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.Access_TheSuggestionsUserSeesAndDecidesIt_OthersNeedThePermissions` |
| AIS-D1 | Denial of service | The model is slow or down and blocks the record page | A failure gives a message and creates nothing; suggestions are asked for on request | **Mitigated** (G13): `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionRateLimitTests`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionModelFailureTests`; before, no test of the failure path and no per-user limit on suggestion requests |
| AIS-D2 | Denial of service | Someone who can see a record runs up the cost of the model | Asking needs `RequestAISuggestions`, and the per-user limit can't be turned off with AI Suggestions on | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionDecisionTests.Suggest_WithoutTheRightToAsk_IsRefusedBeforeTheKindIsAsked`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionToolPolicyTests.AuthorizeAsync_WithoutTheRightToAskForSuggestions_RefusesWithoutAskingTheKind`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionRateLimitTests.AISuggestions_CannotRunWithoutRateLimits` |
| AIS-E1 | Elevation of privilege | Accepting a suggestion applies a change the user may not make | Each kind applies the accepted result through the module's services as the deciding user | Per kind, for example `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TimeEntryEvaluationTests.Accept_LogsTheEntries_OnlyForWhoseDayItIs` |

## Gaps and follow-ups

- **G2: fixed in WP16-T01.** The secret redaction had no direct test, the "decided once" rule and the access class none of their own. `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests` now covers them.
- Prompt injection is mitigated by reading answers as data and keeping a person in the loop; it is not prevented. The penetration test ([runbook](penetration-test-runbook.md)) includes injection cases.
