---
sidebar_label: AI help
title: AI Help for Surveys
description: "Summarize written answers, translate a survey, suggest scores to graders, and ask an AI assistant about surveys."
technical_manual:
  - modules/surveys/ai
---

Surveys AI helps you read answers, translate surveys and grade. A person always checks the result.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then the survey's menu; **Surveys** → **Grading** |
| **Permission** | Manage own surveys, or Manage all surveys; Grade survey responses (or Grade responses of own surveys) for scoring help |
| **Feature** | Surveys AI |

<AskYourAdmin />

The video below shows all four helpers: turning AI help on, summarizing answers, translating, suggesting a score and asking the assistant.

<YouTube video="surveys-ai" title="Video overview of Surveys AI: why use it, turning it on, summarizing answers, translating a survey, suggesting a score and asking the assistant" />

## Summarize answers

1. In the survey's menu, select **Summarize answers with AI**.
2. Pick the **Written question** and select **Summarize**.

The summary reads the latest 200 answers to that question and never names a respondent. When an anonymous survey has too few answers to keep people from being singled out, the page refuses. Check the summary against the answers before you share it.

<YouTube video="surveys-ai" title="Video of summarizing the answers to a written question" start={117} end={159} />

## Translate with AI

In the survey's menu, select **Translate with AI**, pick the language in **Translate into**, and select **Translate**. Tick **Replace existing translations** to translate every text again. Review the result on the **Translations** page (in the survey's side menu), then publish. If someone else changes the survey while it is being translated, nothing is saved; select **Translate** again.

<YouTube video="surveys-ai" title="Video of translating a survey with AI and reviewing the translations" start={159} end={208} />

## Suggest a score

On a grading page, select **Suggest a score with AI** next to an answer. The points and comment are filled in, and the box **I used AI help to grade this answer** is ticked; change the points and comment as you see fit, then save.

<YouTube video="surveys-ai" title="Video of asking AI to suggest a score for a written answer" start={208} end={247} />

## Ask the assistant

When your site has an AI assistant with the survey tools, you can ask it to list your surveys, sum up a survey's results, or draft a new survey for you to review. Results cover the published version. An anonymous survey shows no response count until it has enough responses to keep people from being singled out. A drafted survey is never published by the assistant.

The assistant needs the **Orchard Core AI Agent** feature on and an AI profile that has the survey tools (`list_surveys`, `get_survey_results` and `create_survey_draft`) ticked in the **Surveys** category of its **Capabilities** tab, or the **Surveys agent** chosen there. Ask your administrator to set this up.

<YouTube video="surveys-ai" title="Video of asking the assistant to draft a survey" start={247} end={309} />
