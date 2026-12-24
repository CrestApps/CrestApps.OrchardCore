---
sidebar_label: Question banks
title: Question Banks
description: "Keep reusable questions in banks, import them from a spreadsheet or QTI, and draw them into surveys and quizzes."
technical_manual:
  - modules/surveys/versions
---

A question bank holds questions you reuse. A pool on a survey page can draw questions from a bank by tag and difficulty.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Question banks** |
| **Permission** | Manage question banks (View question banks to read them) |
| **Feature** | Surveys; QTI Question Import for QTI files |

<AskYourAdmin />

<YouTube video="surveys-question-banks" title="Video overview of question banks in the admin" />

## Create a bank and add questions

1. Go to **Surveys** → **Question banks** and select **Add question bank**. Enter a **Title**, a **Technical name**, a **Description** and **Tags**, then **Save**.
2. Open the bank and select **Add question**. Choose the type, write the question in the same editor as the designer, and set its **Tags**, **Difficulty** (1 to 5) and **Retired**.
3. Select **Save**. Each save makes a new revision; the **Question bank** card shows its number and when it was last modified.

<YouTube video="surveys-question-banks" title="Video of creating a question bank and adding questions" start={89} end={187} />

Narrow the list with **All types**, **All tags**, **Any difficulty** and **Active questions** (or **Retired questions**, **All questions**). Tick questions in the list, then choose **Retire**, **Restore**, **Move to another bank** (**Move selected questions to** names the bank) or **Delete**. A retired question is no longer drawn; published surveys keep the questions they drew.

## Import questions

1. In the bank, select **Import**.
2. Choose the **Format** (**CSV file**, **Excel workbook**, or **QTI package or item**) and the **File**. A spreadsheet (CSV or Excel, up to 10 MB) has the columns Id, Type, Question, Choices, Correct, Points, Tags, Difficulty and Feedback. Numbers use a dot as the decimal separator (`3.5`) and no thousands separator.
3. Select **Check the file** to see what can be imported, how many questions it would add and update, and which choices or rows would take the place of earlier ones because their text changed. Then select **Import**. A question whose Id is already in the bank is updated and keeps its code. After **Check the file** the page empties the file box, so choose the file again before **Import**.

<YouTube video="surveys-question-banks" title="Video of importing questions from a spreadsheet" start={238} end={292} />

For QTI files from other learning and testing tools, see [Import QTI questions](./qti-import.md).

## Draw from a bank

<YouTube video="surveys-variables-quotas-and-pools" title="Video of drawing the questions of a pool from a question bank" start={262} end={288} />

In the designer, open a page and, in the **Question pools** card, select **Add pool**. Give it a **Pool name** and set **Draw**, the number of questions each respondent gets. **Shuffle** mixes their order, and **Present evenly** draws the questions shown least often first. Then pick the **Bank** and narrow it with **Tags** and **Difficulty**; **Most questions** caps how many bank questions the pool takes in. Select **Save page**. A question written in the survey can join a pool too: pick the pool under **Question pool** in its editor. Tags match without regard to case. The questions are copied into the survey when you publish. When a bank question changes, publish the survey again to use the change.

<YouTube video="surveys-question-banks" title="Video of drawing questions from a bank into a survey" start={342} end={402} />
