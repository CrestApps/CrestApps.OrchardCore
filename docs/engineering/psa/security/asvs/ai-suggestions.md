# ASVS 5.0 L2: AI Suggestions

WP16-T02. Module: `CrestApps.OrchardCore.AI.Suggestions` and the suggestion kinds of Tickets, Time Tracker, Expenses, Knowledge Base and Projects. Threat model: [AI suggestions](../threat-model-ai-suggestions.md). How to read: [README](README.md).

ASVS 5.0 has no chapter for model output. The rows below map the nearest requirements: model answers are untrusted input (V1, V2), suggestions are records with owners (V8), and what reaches the provider is data leaving the tenant (V14).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-1.3.3` Untrusted text sanitized before use | Proven: answers are read as data; labels outside the options are dropped | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.ReadTriage_DropsLabelsOutsideTheOptions` |
| `v5.0.0-2.2.1` Model answers checked against business rules | Proven | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ReceiptExtractionEvaluationTests.Read_RefusesAnAnswerWithoutATotal_AndAnyBadCurrency`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ArticleFromTicketEvaluationTests.OpenTicket_IsRefused` |
| `v5.0.0-2.3.1` Steps in order (decided once) | Proven | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.CanMove_LetsASuggestionBeDecidedOnce` |
| `v5.0.0-2.3.2` Limits (automatic triage only above the desk threshold, undoable) | Proven | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.AutoApply_FollowsTheDeskThreshold`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.Undo_PutsBackWhatTheTriageChanged` |
| `v5.0.0-8.2.1` Who decides | Proven | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.Access_TheSuggestionsUserSeesAndDecidesIt_OthersNeedThePermissions` |
| `v5.0.0-8.2.2` What a kind reads | Proven from a record's page; the AI tools read the record whole by design ([#1590](https://github.com/CrestApps/CrestApps.OrchardCore/pull/1590)) | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probes `AISuggestionTicketProbe`, `AISuggestionTimeProbe`, `AISuggestionReceiptProbe`, `AISuggestionProjectPlanProbe`), `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ProjectPlanEvaluationTests.WithoutEstimateRights_NothingIsRead`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ProjectPlanEvaluationTests.WithoutEstimateRights_TheAIToolStillDraftsThePlan`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketSummaryEvaluationTests.ACallerWhoMayNotSeeTheTicket_IsRefusedOnThePage_ButTheAIToolSummarizesIt` |
| `v5.0.0-8.2.2` Accepting writes only what the user may write | Proven | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TimeEntryEvaluationTests.Accept_LogsTheEntries_OnlyForWhoseDayItIs` |
| `v5.0.0-14.2.3` Sensitive data not sent to third parties | Proven: secrets removed before the model reads the input; customer terms removed from drafted articles | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.SuggestAsync_SendsTheModelTheInputWithoutItsSecrets`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.RedactSecrets_RemovesPasswordsPinsAndCardNumbers`, `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionGuardsTests.RedactSecrets_KeepsWordsAndNumbersThatAreNotSecrets` |
| Quality gates per kind | Proven | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.TicketTriageEvaluationTests.TriageSet_PassesGatesAndHoldsBaseline`, `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ArticleFromTicketEvaluationTests.ArticleSet_PassesGatesAndHoldsBaseline` |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Suggestion decisions in the Audit Trail | Proven: accepted, rejected, undone and applied on its own, as the person who decided, without the suggestion's text (gap G6) | `CrestApps.OrchardCore.Tests.AuditTrail.PsaAuditTrailEventsTests.AISuggestionDecisions_AreRecordedAsTheDecider_NeverWithTheSuggestionsText` |
| `v5.0.0-2.4.1`, `v5.0.0-15.2.2` Suggestion requests limited per user | Proven: with Rate Limits on, each signed-in user may ask for 30 suggestions in ten minutes, whatever address they share (gap G13) | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionRateLimitTests` |
| `v5.0.0-16.5.2` Model failure path | Proven: a failing model gives a message and stores nothing (gap G13) | `CrestApps.OrchardCore.Tests.AISuggestions.AISuggestionModelFailureTests.AModelThatFails_GivesAMessage_AndStoresNothing` |

## Unproven

None.
