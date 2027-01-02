---
sidebar_label: Extending
title: Extending Surveys
description: "Extend Surveys with question types, access rules, observers, grading scopes, import formats, conditions, templates and validation."
user_manual:
  - user-manual/surveys/index
---

Surveys never names its consumers. A module plugs in with these registrations from `Surveys.Abstractions` (`SurveysServiceCollectionExtensions`):

| Registration | Contract | For |
| --- | --- | --- |
| `AddSurveyControl<T>(name, configure)` | `ISurveyControlHandler` | A question type ([Question types](./controls.md)) |
| `AddSurveyControlScorer<T>()` | `ISurveyControlScorer` | Scoring a question type |
| `AddSurveyControlAnalyzer<T>()` | `ISurveyControlAnalyzer` | Summarizing a question type in results |
| `AddSurveyControlPreset(name, baseControl, configure)` | | A preset of a type, such as NPS |
| `AddSurveyAccessRule<T>()` | `ISurveyAccessRule` | Deciding whether a response may start, resume or complete |
| `AddSurveyResponseObserver<T>()` | `ISurveyResponseObserver` | Hearing response events |
| `AddSurveyObserver<T>()` | `ISurveyObserver` | Hearing survey events (published, closed, status changed, deleted) |
| `AddSurveyGradingScope<T>()` | `ISurveyGradingScope` | Letting users grade some surveys without the global permission |
| `AddSurveyAccessProvider<T>()` | `ISurveyAccessProvider` | Granting operations on some surveys without global permissions; implement `ListGrantsAsync` to list the owners and surveys you grant at once, or pages that list surveys ask `GrantsAsync` about every survey |
| `AddSurveyImportFormat<T>()` | `ISurveyImportFormat` | Reading question bank files |
| `AddSurveyConditionSourceProvider<T>()` | `ISurveyConditionSourceProvider` | Values for `context:{key}` condition sources |
| `AddSurveyResponseFieldProvider<T>()` | `ISurveyResponseFieldProvider` | Fields of the `SurveyResponses` data set |
| `AddSurveyTemplateProvider<T>()` | `ISurveyTemplateProvider` | Survey templates |
| `AddSurveyDefinitionValidationContributor<T>()` | `ISurveyDefinitionValidationContributor` | Publish checks |
| `AddSurveyContextKind(kind, displayName)` | | A record kind responses may belong to, for filters |
| `AddSurveyContextOwnershipCheck<T>()` | `ISurveyContextOwnershipCheck` | Telling whether a caller owns a record of a context kind; the API accepts a context only with one ([API](./api.md#what-the-api-does-not-trust)) |
| `AddSurveyResponseReader<T>()` | `ISurveyResponseReader` | Letting someone other than the respondent read the answers of a completed response ([below](#letting-someone-else-read-a-response)) |
| `AddSurveyOwnerLinkProvider<T>()` | `ISurveyOwnerLinkProvider` | The link and name of a record that owns surveys (`Survey.Owner`, such as a course), shown as a "Back to" link in the survey's admin pages |

These helpers live in `Surveys.Core`, next to the contracts they register:

| Registration | Contract | For |
| --- | --- | --- |
| `AddSurveyEndingRenderer<T>()` | `ISurveyEndingRenderer` | Rendering ending messages; the last registered renderer renders every ending, so registering one after the Surveys feature replaces the built-in Liquid renderer |
| `AddSurveyInvitationRecipientPolicy<T>()` | `ISurveyInvitationRecipientPolicy` | Refusing an e-mail invitation just before it is sent (opt-outs, consent); a refused invitation is marked opted out ([Collecting](./collecting.md#opt-outs-and-unsubscribes)) |

## Owned surveys and endings

An `ISurveyOwnerLinkProvider` answers `GetLinkAsync(owner)` with a `SurveyOwnerLink` (`Text` and a local `Url`) for the owner kinds it knows, and `null` for the others; the first link found is shown as **Back to `{Text}`** on the survey's admin pages. Learning registers one for courses. An `ISurveyEndingRenderer` turns an ending's message into HTML in `RenderAsync(survey, definition, response, ending)`; the built-in renderer runs the author's Liquid and pipes answers afterwards, and its output is sanitized.

To add something to the ending page, such as courses that fit the answers, register a display driver for `SurveyEndingContext` (the survey, its version and the completed response).

## Letting someone else read a response

Only the respondent opens the review page of a response. An `ISurveyResponseReader` lets another person read the answers at `/s/r/{response id}/answers`: `ReadAsync` returns a `SurveyResponseReading` (what the answers are, and a link back) or `null`. They see the answers only: no score, feedback or correct answers. An anonymous survey, a test and an unfinished response are never shown, whatever a reader says, and anyone else gets a *not found* page. Training evaluation uses it to show learners what their manager answered.

## Starting responses for your records

Call `ISurveyResponseService.StartAsync` with a `StartResponseRequest`: the survey (or a collector token), the respondent identity, a `Context` (`RecordRef`, such as `Ticket:{id}`), variables and properties. A start that finds the respondent's response whose time ran out ends it and hands it back, so its ending shows; set `StartNewWhenTimeRanOut` only when the respondent explicitly asked for a new response (a quiz's **Attempt again**, never a "continue" action), and a new one starts when the rules allow it; when none could start whatever the respondent typed (no response left, the respondent no longer allowed, the survey closed: the rules judge first with `CheckOnly`, so the password isn't tried), the ended response is handed back. Server code is trusted with the context and the variables it passes; the API is not ([API](./api.md#what-the-api-does-not-trust)). Responses stay pinned to their version; the context and properties travel to observers, workflows, webhooks and data sets. `ISurveyLinkService` makes public and personal links.

## Responses from another system

`ISurveyResponseImporter` writes a response that was given somewhere else, as it was: its number, dates, answers, score and result. The `SurveyResponses` recipe step and the [move from Moodle](../learning-moodle.md) use it.

- The response carries `ImportedFrom` (the other system) and `ImportedUtc`. No observer hears of it, and nothing is scored: **Score versions again** and a changed scoring key leave it as it is.
- `CountsTowardLimits` says whether it counts for the respondent's number of attempts here.
- An anonymous survey keeps its rules: an anonymous response is written without a person, a place or a number.
- When the questions are not those of the survey any more, `Transcript` keeps each question and answer as text, with the points and the grader's comment. Staff and, under the review settings of the survey, the respondent can read it. Results and analyses leave it out.

## Observers

Every `ISurveyResponseObserver` method does nothing by default: `StartedAsync`, `PageCompletedAsync`, `CompletingAsync` (before the save; observers may add properties), `CompletedAsync`, `ScreenedOutAsync`, `AbandonedAsync`, `NeedsGradingAsync`, `GradedAsync`, `ScoreChangedAsync`, `VoidedAsync`, `DeletedAsync`, `ReopenedAsync` and `OverrideGrantedAsync`. The methods ending in *-ed* run after the change is saved. The `SurveyResponseEventContext` says who caused the event (`ActorId`, empty for the respondent; `CausedByWorkflow`), whether it is part of the response's completion (`AtCompletion`: the grade an auto-graded response gets when it is submitted is the respondent's, not a later grade by staff), and whether a delete comes from the survey's retention (`ForRetention`), so an observer can keep a result the response gave.

## Access rules

An `ISurveyAccessRule` has a `Name`, an `Order` (the built-in rules use 100 to 1000, see [Collecting](./collecting.md#access-rules)), `CheckStartAsync`, `CheckResumeAsync` (when a respondent returns to a response in progress; allows by default) and `CheckCompleteAsync` (allows by default). Return `SurveyAccessDecision.Allow` or `SurveyAccessDecision.Deny(code)`.

## Reading responses

`ISurveyResponseQueries` finds a response by id, pages responses by survey, user, context, status, grading, version and collector, and counts a survey's responses. `ISurveyVersionCache` reads versions, `ISurveyAnswerAggregates` reads aggregates, and `ISurveyManager` creates and changes surveys (including `ListByOwnerAsync` for surveys a record owns).
