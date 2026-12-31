---
sidebar_label: Logic
title: Survey Logic
description: "Visibility, required and enabled rules, branching, endings, piping, formulas, variables and randomization, all decided on the server."
user_manual:
  - user-manual/surveys/logic
---

Logic uses the shared [Conditions](../content-fields.md) model (`ConditionRule`, with nested groups and the full operator list) and Orchard Core's data pipeline formula language. The server decides on every page post; the browser only spares a round trip.

<YouTube video="surveys-logic" title="Video overview of survey logic: showing questions, choices and pages by rule, formulas, required and read-only rules, branches and the Logic Overview" />

<YouTube video="surveys-variables-quotas-and-pools" title="Video overview of survey variables, quotas, random question order and question pools" />

## Visibility

Pages, questions and choices carry a `SurveyVisibility`: `Always`, `ShowWhen` or `HideWhen` with a rule, plus an optional `Formula` that must also hold (evaluated on the server only).

Condition sources:

| Source | Reads |
| --- | --- |
| `{questionId}` | The answer to a question |
| `{questionId}.{rowId}` | One row of a matrix or similar |
| `var:{name}` | A variable |
| `score`, `score:{categoryId}` | The response's score, or a category's. It is set when the response completes, before the ending is chosen, so ending rules read this response's score. While the response is in progress (also after a reopen, which clears the earlier result) it is empty, so page, question and branch rules on it don't see a score |
| `context:{key}` | A value a consumer provides through `ISurveyConditionSourceProvider` |
| `collector` | The collector the response came through |
| `culture` | The response's culture |

A question on a hidden page is hidden, and a hidden question answers nothing, so a chain of rules closes when an early answer changes (`ConditionalVisibility.GetHidden`). After every page post, the answers of questions that are now hidden are removed from the response.

`RequiredWhen` decides whether an answer is required; `EnabledWhen` decides whether the question can be answered (otherwise it shows read-only).

A comparison (greater than, less than, at least, at most, between) reads numbers as plain invariant numbers, on the server as in the browser: an optional leading sign, digits and a decimal point, with spaces around allowed. `1,000`, `2,5` and `5-` are not numbers, so a condition comparing them as numbers doesn't hold.

Publishing refuses a rule that reads a question on a later page, a cycle of rules, a source that does not exist, or a choice that does not exist. A page, question, choice or branch formula is held to the same order (`invalid-formula-source`): it may read only questions on earlier pages (on its own page too, except a page's own visibility), never its own question. A calculated variable or calculated question counts as late as the latest question its formula reads, for rules and formulas alike. Otherwise an answer given later could change whether an earlier page counted after the respondent checked an answer there. A finished response reads `NOW()` and `TODAY()` at its completion time, in the site's time zone, so a regrade and the review count the questions its completion counted.

### Rules and choices

The answer to a choice question holds the ids of the picked choices, never their texts, so a condition on it must name an id. When a definition is saved or published, a value that is the text or the export value of exactly one choice of its question becomes that choice's id, and `Contains` or `NotContains` with a whole choice becomes `Is` or `IsNot`, or `IsOneOf` or `IsNoneOf` with several (`SurveyRuleChoices`). A value that names two choices, such as a `1` that is the text of one choice and the export value of another, is left as it is. Only the types whose answers are choices (`UsesChoices`) are read this way: a yes/no question stores `true` or `false`, also when its definition has a list of choices. This matters for definitions written by hand or by an AI model; the designer always writes ids.

Publishing refuses a rule with a value that names no choice or two of them (`unknown-rule-choice`), and warns (`rule-choice-operator`) about a comparison of text or size, such as "starts with" or "is greater than", on a choice question.

### In the browser

The runner script (`survey-runner.js`) evaluates plain rules of the current page with the shared JS evaluator (`crestapps-conditions`). When a rule on the page uses a formula, a calculated variable or piping, or reads an answer of another page, it posts the page's answers to `/s/r/{responseId}/evaluate` and shows what the server returns. A question or choice the browser cannot decide by itself keeps what the server last said about it. Rules read the answer of a question that a rule hides as withheld, and read a question that is hidden only because no choice is carried forward to it as unanswered, so a question such as "Why did you pick none?" can still show; the page tells the two apart by `data-survey-withheld` on the question. A slider counts as answered only once the respondent sets it, as on the server, and a choice rule hides ranking items too. In a preview with **Show hidden questions**, the script leaves every question and choice shown.

The designer edits the rule of a choice and of an ending only. A formula or an "unless" mode a choice or an ending got from a recipe or an import is kept when the question or the survey settings are saved, and the editor shows it. The page editor and each branch have a formula field next to their rule.

## Branching and endings

When a page is completed, its `Branches` are evaluated in order; the first that holds goes to a **later** page or to an ending. Without a branch, the next visible page in the plan follows. Skipped pages leave the page path and their answers are dropped, and only then is the target page looked at: when a rule hides it without those answers, the next page that shows follows. A branch to an ending skips every page after it. Going back (when the survey and the page allow it) saves the page without checking it.

After the last page, the response is scored and then the first ending whose condition holds is used, else the default ending, so an ending on `score` reads this response's score. A branch that goes to an ending names it directly. An ending that has no condition, is not the default and is no branch's or quota's target is never reached; publishing warns about it (`ending-unreachable`). An ending with the outcome **Screened out** ends the response as screened out. Ending messages are restricted Liquid with sanitized HTML; a redirect goes only to the site or a host listed in the site settings, and never when it holds a control character such as a tab or a line break (browsers drop them, so `/<tab>/evil.example` would leave the site; `LocalUrls`, the rule of ASP.NET Core's `Url.IsLocalUrl`).

An ending message renders in this order (`LiquidSurveyEndingRenderer`):

1. The message the author wrote is rendered as restricted Liquid (`RestrictedLiquid`, the same building block as the invitation templates: the standard filters plus `date`, `format_date`, `local`, `utc` and `t`, a step limit, and no functions), with `Survey` (`Name`, `Title`), `Response` (`Number`, `Status`, `Percent`, `Passed`), `Answers` (each answer by question name, through the type's `FormatAnswer`) and `Score`. Every value Liquid writes is HTML-encoded, with `{` and `}` encoded too.
2. `{name}` references are piped in, HTML-encoded with their braces encoded.
3. The result is sanitized.

Anyone who may edit a draft writes the message, so it never runs with Orchard Core's full Liquid surface (content by id, saved queries, the site settings). A message (or a translation of it) that uses another filter, or doesn't parse, is an error of the definition (`ending-liquid`); an ending published like that before shows without its Liquid tags, never as template code. A respondent's text never reaches the Liquid parser: an answer such as `{{ Site.SiteName }}` shows as written. An ending message that holds Liquid is not sanitized when it is saved (the sanitizer would encode its operators); its output is.

## Piping

`{name}` in titles, descriptions, choice texts, ending messages and redirect URLs shows an earlier answer (through the type's `FormatAnswer`), HTML-encoded with `{` and `}` encoded too, so a piped answer never reads as a reference or as Liquid (URL-encoded in redirect URLs). Also `{name.row}`, `{var:name}`, `{score}`, `{score:category}` and `{percent}`; the last three have a value only once the response is complete (while answering, also after a reopen, they are empty), and in an ending or the respondent's review they show only when the review at that moment shows the respondent the score, in the review only once every question is graded ([Review policy](./scoring-and-grading.md#review-policy)); staff reviews show them. Names and rows match without regard to case, as publishing keeps names unique. An unknown name shows nothing; publishing checks that names (and the row of `{name.row}`) exist and come earlier, in the original texts and in every translation of them.

## Formulas and variables

Formulas use Orchard Core's formula language (see the Data Pipelines formula reference). A formula reads `[name]` for a question or a variable (names are unique across both), `[name.row]`, `[score]` and `[score:category]`. Survey formulas also have these functions, which pipeline editors do not list:

| Function | Returns |
| --- | --- |
| `SELECTED([question], value)` | Whether a choice is chosen; for carried-forward choices, the value is the source question's export value |
| `COUNTSELECTED([question])` | How many choices are chosen |
| `ANSWERED([question])` | Whether the question has an answer |
| `SCORE('question name')` | The question's score |
| `AGE([date])` | Whole years since a date, on the site's calendar (`NOW()` and `TODAY()` are the site's date and time too, never UTC) |

A module adds functions for survey formulas with an `ISurveyExpressionFunctionProvider` in `Surveys.Core`. Compiled formulas are cached per version. Calculated variables are computed after every page post in dependency order; a cycle is a publish error. A failing formula logs a warning and reads as missing; it never fails the respondent's page.

Hidden variables take their value, in this order, from the consumer that starts the response, the link's query string (only variables marked **From the link**), the collector's values, then the default.

## Randomization

When a response starts, its plan is drawn with a seed and kept on the response, so refresh, back and resume show the same thing:

- page order (shuffled pages keep the first and last in place; a survey with a branch to a page keeps its designed page order, because a branch skips the pages between it and its target, and publishing warns about it with `shuffle-with-branches`);
- per page, the pool draws, then the question shuffle (pinned questions keep their place);
- per question, the choice order (pinned, other and clearing choices keep their place);
- one question per screen when **Questions per screen** is 1.

Draws use a small deterministic generator (`SurveyRandom`, xoshiro128**), so a seed gives the same plan on every runtime.
