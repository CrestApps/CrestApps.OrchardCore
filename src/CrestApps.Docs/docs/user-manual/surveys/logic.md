---
sidebar_label: Logic
title: Survey Logic
description: "Show pages, questions and choices only when earlier answers call for them, jump to a later page, end the survey, and use pools and random order."
technical_manual:
  - modules/surveys/logic
---

Logic shows each respondent only what applies to them.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then **Design** |
| **Permission** | Manage own surveys, or Manage all surveys |
| **Feature** | Surveys |

<AskYourAdmin />

<YouTube video="surveys-logic" title="Video overview of survey logic: showing questions, choices and pages by rule, formulas, required and read-only rules, branches and the Logic Overview" />

<YouTube video="surveys-variables-quotas-and-pools" title="Video overview of survey variables, quotas, random question order and question pools" />

## Show a question only when it applies

<YouTube video="surveys-logic" title="Video of showing a question only when a rule holds" start={91} end={166} />

1. In the question editor, under **Logic**, set **Shows** to **Only when** (or **Unless**).
2. Select **Add condition**, choose an earlier question, a comparison (such as **is**, **is one of**, **is greater than** or **is answered**) and a value.
3. Choose **All of these** or **Any of these**. **Add group** nests a group of conditions.
4. Save the question.

A rule may read only questions on the same page or earlier pages. When an earlier answer changes so that a question hides, its answer is removed.

**Required when** decides when an answer is required. **Can be answered when** decides when the question can be answered; otherwise it shows read-only. A choice has **Show this choice only when**, and a page has **When the page shows**. A question, a page and a branch can also have a formula (**And this formula holds**), such as `[age] >= 18`, checked on the server.

## Jump to a later page or an ending

<YouTube video="surveys-logic" title="Video of branches that jump to a later page or an ending" start={250} end={293} />

In the page editor, under **Branches**, select **Add branch**, set the rule (and, if you need one, a formula) and **Go to** a later page or an ending. When respondents leave the page, the first branch whose rule holds is used.

## Endings

<YouTube video="surveys-settings-and-endings" title="Video of the endings of a survey" start={229} end={289} />

In **Survey settings** → **Endings**, each ending has a **Title**, a **Code**, a **Message**, an optional **Redirect to**, an **Outcome** (**Completed** or **Screened out**) and **Use this ending when**. **Add ending** adds another. A **Screened out** ending is for people the survey does not look for: send them to it with a branch on the page that asks. After the last page, the first ending whose rule holds is used, else the **Default ending**: the round button in front of an ending marks it.

## Variables and quotas

<YouTube video="surveys-variables-quotas-and-pools" title="Video of survey variables" start={78} end={144} />

<YouTube video="surveys-variables-quotas-and-pools" title="Video of quotas that close part of a survey" start={144} end={195} />

In **Survey settings**, the **Variables** tab holds values a survey keeps besides its answers, such as a hidden value or a calculated one, and the **Quotas** tab limits how many responses of a kind the survey takes.

## Pools and random order

<YouTube video="surveys-variables-quotas-and-pools" title="Video of the random order of the questions of a page" start={195} end={219} />

<YouTube video="surveys-variables-quotas-and-pools" title="Video of question pools" start={219} end={262} />

A page's **Question order** can be **Shuffled (pinned questions keep their place)**. A pool (**Add pool**) shows each respondent a number of its questions (**Questions drawn**), at random, and can draw from a [question bank](./question-banks.md). **Present evenly** shows the least-shown questions first. Each respondent keeps the same draw when they come back.

## Logic overview

<YouTube video="surveys-logic" title="Video of the Logic Overview" start={293} end={329} />

Select **Logic** in the survey's menu to open **Logic overview**, which reads the rules of the draft in plain words, with the **Problems to fix before publishing**. It also says how respondents reach each ending, and names an ending nobody reaches.
