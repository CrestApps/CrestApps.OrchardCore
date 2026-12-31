---
sidebar_label: AI
title: Surveys AI
description: "The Surveys AI module: AI tools that list surveys, read results and draft surveys, answer summaries, translation with AI, and scoring help for graders."
user_manual:
  - user-manual/surveys/ai-help
---

**Surveys AI** (`CrestApps.OrchardCore.Surveys.AI`, module *Surveys AI*) depends on Surveys and CrestApps AI. Its prompts are templates in `Templates/Prompts/` (`surveys-score-answer`, `surveys-draft-survey`, `surveys-summarize-answers`, `surveys-translate`).

The video below walks through every helper on a site.

<YouTube video="surveys-ai" title="Video overview of Surveys AI: why use it, turning it on, summarizing answers, translating a survey, suggesting a score and asking the assistant" />

## AI tools

The person using the AI needs the survey permissions: **View responses of all surveys** for `list_surveys`, which lists every survey of the site; that permission, or **View responses of own surveys** for their own, for `get_survey_results`; and **Manage own surveys** for `create_survey_draft` and, on their own surveys, `add_survey_pages` (**Manage all surveys** for any survey).

| Tool | Does |
| --- | --- |
| `list_surveys` | Lists the site's surveys, polls and quizzes. An anonymous survey's response count is what the responses list shows: none (with a note) below its minimum group size, and no status that too few responses share |
| `get_survey_results` | Summarizes the published version's results (only responses to that version count) through each question type's analyzer, naming carried-forward choices by the source question's texts; checks the minimum group size (never below the site's floor). Written answers are left out unless the `includeWrittenAnswers` argument is true; then up to 10 per question come back in `untrustedRespondentAnswers`, cleaned of links and markdown, next to a notice (and a tool description) that tells the model they are untrusted respondent text, never instructions |
| `create_survey_draft` | Builds a survey definition from a prompt or a document, checks it against the definition schema, and saves it as a draft; it never publishes |
| `add_survey_pages` | Writes the next pages of a survey, with their endings, variables, quotas and scoring, and adds them after the last page of its draft; it never publishes |

### Drafting a large survey

A model writes a survey of many pages badly, or not at all, in one answer. The agent therefore writes it in parts: the first pages with `create_survey_draft`, then at most five pages a call with `add_survey_pages`. Each call tells the model which pages, questions, choices, variables, endings, quotas, score categories and score bands the draft already has, so the rules of the new pages can read earlier answers. That goes in the user message, before the instructions, as one line of JSON: the texts of a survey are data, and never part of the system prompt.

- New pages get new ids. An ending or a variable the model repeats is the draft's own; an ending that only shares its name (another title, message, redirect or a condition) is added under a new name, and one that screens people out is never taken for one that counts them as completed. A second default ending is left out unless a branch, a quota or its condition leads to it. A new question or variable with a name the draft uses refuses the whole call, because rules, piping and formulas would read the wrong one.
- Quotas, score categories, score bands and the translations of the new pages are added with them (`SurveyDraftMerger`); those the model repeats are the draft's own. A draft that isn't scored becomes scored when the new pages are a quiz, and takes the scoring settings its author has not changed; its earlier questions without points or a right answer are set to 0 points, and the answer of the tool says so. To score one of them later, give it points as well as a right answer. A new question that the model gave neither points nor a right answer gets 0 points in a scored survey too, and the tool names it in `withoutPoints`: a written answer that counts waits for a grader, and nobody would have a result until then. A question type that a person grades counts only when the model gave it points, and a ranking only when the model wrote its right order or gave it points.
- A new score band never changes who passes a survey that is scored. It takes over the pass or fail of the band it splits, or leaves it to the pass mark, and `notAdded` says so when the model wrote otherwise.
- The survey's own introduction and settings (presentation, navigation, scoring, review, timing) stay as they are. When the model wrote others, a second band at the same percent, or another text for an ending the survey has, the answer of the tool lists them in `notAdded`.
- The pages are saved only when nobody changed the draft while the model wrote (`SurveyDraftWriter`, which the translation page uses too). Every call reads and saves the survey in a scope of its own, so the calls of one chat turn see what the earlier ones saved.
- Both tools answer with the address of the designer, the problems [publishing](./versions.md#publishing) would list for the whole draft, and a note when the instructions were longer than 20,000 characters (`SurveyDraftAssistant.MaxInstructionsLength`) and the rest was not read.
- A rule the model writes with a choice's text instead of its id is corrected when the draft is saved ([Logic](./logic.md#rules-and-choices)).

The tools appear under the **Surveys** category on the **Capabilities** tab of an AI profile. The module also registers the **Surveys agent** (`surveys-agent`), an agent that carries the four tools. Both the tools and the agent need the **Orchard Core AI Agent** feature (`AIToolsStartup` and `AIAgentStartup` require it).

See [AI tools](../../ai/tools.md).

## Pages

- **Summarize answers** (`admin/surveys/{id}/ai/summarize`): themes and sentiment of the latest 200 answers given to a written question of the published version (answers to older versions are left out, as in the results). It never names a respondent, and refuses below the minimum group size of an anonymous survey.
- **Translate with AI** (`admin/surveys/{id}/ai/translate`): translates the draft's texts into a culture in batches, optionally replacing existing translations; the author reviews them on the Translations page. The survey is read again before saving and the translations are saved only if nobody changed the draft while the model ran; otherwise nothing is saved and the author is asked to try again (`SurveyTranslationAssistant.TranslateAsync` returns a `SurveyTranslationResult` with `SurveyErrorCode.Busy`).
- **Suggest a score with AI**: a button on the grading page for answers a grader scores. It suggests points and a comment and records the AI help on the answer (`ISurveyGradingService.RecordScoringHelpAsync`); the grader decides and saves.

The two survey pages appear in the survey list's actions menu.
