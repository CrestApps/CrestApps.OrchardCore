---
sidebar_label: Quizzes
title: Build a Quiz
description: "Score responses with points, right answers, partial credit and penalties, set a pass mark, a time limit and attempts, and choose what respondents see."
technical_manual:
  - modules/surveys/scoring-and-grading
---

A quiz is a survey whose answers earn points.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys**, then **Design** |
| **Permission** | Manage own surveys, or Manage all surveys |
| **Feature** | Surveys |

<AskYourAdmin />

<YouTube video="surveys-quizzes" title="Video overview of building a quiz in the admin" />

## Turn on scoring

1. Create the survey from the **Quiz** template, or open **Survey settings** → **Scoring** and tick **Score responses**.
2. Set the **Pass mark**, the **Default points**, and **Take points away for wrong choices** if you want penalties.
3. Choose when **Answers are checked**: **At the end**, or **One at a time, then locked**.
4. Save the draft.

<YouTube video="surveys-quizzes" title="Video of turning on scoring in a quiz" start={83} end={138} />

With **One at a time, then locked**, a respondent can't change an answer once they check it. They also can't change another answer in a way that would hide a checked answer or skip its page: for example, going back and picking the other track of a quiz after checking answers on the first one. The page then says "You can't change this answer now" on the answer they changed, and nothing is saved until they put it back. This stops a respondent from checking answers on one track and then finishing another to add both.

Your own logic can still hide a checked answer without the respondent doing anything, for example a rule on the date or time. That answer keeps counting toward the score, because the respondent already saw it graded. Its points count toward the most points too, so the percent stays right, and the review and the grading page show it. An answer that was not checked and is hidden later does not count.

The score counts only the pages the respondent went through: a page a branch skipped adds nothing to the most points. The score is worked out when the respondent finishes, before the ending is chosen, so an ending that shows for a score reads the score of this response.

## Set the right answers

<YouTube video="surveys-quizzes" title="Video of setting the right answers of a quiz" start={138} end={255} />

In each question's **Scoring** card, set the **Points** (empty for the default; 0 for none), and the right answer: tick the right choices or give each choice its own points, list the **Accepted answers** of a text question, or set the **Right number** and **Tolerance**. **Give part of the points for partly right answers** gives partial credit. Add feedback **When right**, **When wrong** and **For any answer**: the **Feedback** card of the question has a box for each, and each choice can have its own feedback.

<YouTube video="surveys-quiz-feedback-time-and-bands" title="Video of writing feedback for the answers of a quiz" start={88} end={127} />

A long text or file upload is scored by a person. Write **Guidance for graders**; respondents never see it. See [Grade responses](./grade-responses.md).

**Score categories** add up points by topic, and **Score bands** give a message by percent, such as *Excellent* from 90%. Name each category with a **Name** and a **Code** (**Add category**), pick the **Score category** in the question's **Scoring** card, and add each band with **Add band**: a percent, a **Label** and a **Message**.

<YouTube video="surveys-quiz-feedback-time-and-bands" title="Video of score categories and score bands" start={281} end={339} />

## What respondents see

In **What respondents see**, choose what shows **While answering**, **Right after**, **Later, while open** and **After the survey closes**: their **Score**, **Their answers**, **Right answers**, **Answer feedback** and **General feedback**. A response that waits for a grader shows no score until it is graded. **Totals of all responses** also lets respondents see how everyone did. With **One at a time, then locked**, each question has a **Check answer** button; the answer is marked, and the question locks. When the review shows something at that moment, the page after the last one has a **Review your answers** button, and a signed-in respondent finds every attempt in **My surveys** (`/surveys/my`).

<YouTube video="surveys-quiz-feedback-time-and-bands" title="Video of what respondents see after a quiz" start={127} end={226} />

If respondents may change a finished response (**Navigation**), they can't see their score, the right answers or answer feedback **Right after** or **Later, while open**: they could try one answer after another until the score goes up. Show those **After the survey closes**, or turn off changing a finished response. For the same reason, the ending can't show the score or whether the respondent passed, and a "Passed" or "Try again" ending can't be chosen by the score, while respondents may change a finished response. And an ending only ever shows the score when the review shows it at that moment. Once the survey closes, on its closing date or when you close it, nobody can change a finished response any more, and answers that were still in progress are submitted as they were saved. A learner whose accommodation closes later can still answer after that, while the others may already see the right answers, so set the closing date after the last accommodation when that matters.

## Time and attempts

- **Time limit**: **Time to finish** in minutes, **Grace** (extra seconds to send what is on the page), and **Submit unfinished responses when time runs out**. With that box cleared, a response whose time runs out is not submitted: it ends unfinished, its answers stay for staff, and it is neither scored nor counted as an attempt. A page still open then says the time is up and stops taking answers. A finished response that may be changed can be reopened only while its time lasts. A page can also have its own **Time on the page**. The time never runs past the survey's closing date (or the link's, when that comes first): a respondent who starts late gets the time left until then, and a last page sent just before the close still counts. A response submitted when time runs out, or when the survey closes, is scored on every page the respondent still had ahead of them, following the branches their answers chose: the pages they never reached score 0, so leaving after the first page doesn't pass the quiz.

<YouTube video="surveys-quiz-feedback-time-and-bands" title="Video of time limits in a quiz" start={226} end={281} />
- **Attempts**: in **Access and settings** → **Limits**, set **In total** and **Wait between responses**. A voided attempt stays used (and keeps its attempt number); a deleted one is given back.
- **Accommodations**: give a person extra time, extra attempts or another window. Open the survey's menu, select **Accommodations**, then **Grant accommodation**, and enter a **Reason**.

## Quiz question types

<YouTube video="surveys-question-types-files-content-and-advanced" title="Video of the quiz question types: matching, fill in the blanks and choose the missing words" start={205} end={275} />

The quiz types are **Matching**, **Fill in the blanks** and **Choose the missing words**. Respondents see a box in place of each blank and never see the answers; **Answers must match case** makes capital letters count. **Choose the missing words** is written the same way, but respondents pick each word from a list, and **Wrong words** adds words that fit no blank.

## After the last page

The ending of a quiz shows the score and a **Passed** or **Not passed** badge when the survey shows scores right after. **Review your answers** opens the answers again, read only, with the right answers and feedback when the review shows them.

<YouTube video="surveys-answering-a-survey" title="Video of the ending, the score and the review of a quiz" start={191} end={236} />

## Accommodations

An accommodation gives one person, or everyone in a user audience, other terms than the survey's own: extra minutes on the time limit, extra attempts, or their own opening and closing dates. Open the survey's menu on the survey list and select **Accommodations**, or use **Accommodations** under **Analyze** in the survey's side menu, then select **Grant accommodation**.

- Under **Who**, enter the **User name** of the person, or leave it empty and pick an **Audience**. **Limited to record kind** and **Record ID** narrow an accommodation to one record of another feature, such as one course enrollment; leave them empty for a survey of your own.
- Under **Accommodation**, set **Extra minutes**, **Extra attempts**, **Opens** and **Closes**. One accommodation can combine them. **Closes** must be after **Opens**.
- **Reason** is required: it tells your colleagues why the person has other terms.

The list shows **Applies to**, the accommodation (such as the badge **5 minutes**), the reason, when it was granted and by whom. Select **Revoke** on a row and confirm to remove it: the survey's own terms apply to that person again, and the responses they already gave are kept.

<YouTube video="surveys-accommodations" title="Video of granting and revoking accommodations" />
