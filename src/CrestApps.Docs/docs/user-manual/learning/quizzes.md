---
sidebar_label: Quizzes
title: Quizzes
description: "Add a quiz to a course, build its questions in the survey designer with question banks, a time limit, attempts and a pass mark, and give a learner an accommodation."
technical_manual:
  - modules/learning-assessments
---

A quiz is a course item with scored questions. Its questions, question pools, time limit, attempts and pass mark are those of a quiz in [Surveys](/docs/user-manual/surveys): each quiz owns a scored survey, and every attempt of a learner is a response to it.

| | |
| --- | --- |
| **Menu** | A course's outline for the quiz; on the quiz, **Edit questions**, **Attempts and window**, **Accommodations** and **Attempts**; **Surveys** → **Question banks** |
| **Permission** | Manage courses or Manage the courses you teach to add the quiz; Manage question banks to write bank questions |
| **Feature** | Learning Assessments (with Surveys) |

<AskYourAdmin />

<YouTube video="learning-quizzes" title="Video of quizzes in a course" />

## Add a quiz to a course

<YouTube video="learning-quizzes" title="Video of adding a quiz to a course" start={82} end={312} />

1. In the course's list of items, create a **Quiz**, give it a title and save it. Saving makes the quiz's survey. Place the quiz in the course outline. Its card also has an **Access code** and an **Honor statement**; a learner must enter the code and accept the statement before an attempt starts.
2. Choose how a learner's attempts combine into their grade under **The quiz grade is**: the highest score, the average score, the first attempt or the latest attempt.
3. Select **Edit questions**. The survey designer opens with two sample questions from the Quiz template; replace them before you publish. Add the questions and their right answers and points. To draw questions at random, add a question pool that draws from a question bank.
4. In the designer's **Scoring** tab, set the pass mark and immediate feedback, the **Time limit**, and under **What respondents see** when learners may review their answers, the score and the right answers. Whether a score passes is decided by the survey alone: a score band marked as passing or failing decides first, otherwise the pass mark. A quiz with neither gives no pass or fail: completed **When the learner passes**, any graded attempt then completes it, and the quiz editor warns you. Set a pass mark or a passing score band when the learner must pass. The quiz item has no pass mark of its own. Select **Attempts and window** to set how many attempts are allowed, the delay between them and when the quiz opens and closes.
5. Select **Publish**. Learners can attempt the quiz only once its survey is published.

A quiz's survey has no public link: only learners enrolled in the course can take it, from the course, while the quiz is published. Copying a quiz copies its questions into a survey of its own. Quiz surveys show in **Surveys** → **Surveys** only when **Show** is set to **Also surveys owned by other features**.

Questions that many quizzes share are written once in **Surveys** → **Question banks**. Questions written in another system can be imported into a bank from a spreadsheet or, with the **QTI Question Import** feature, from QTI files. See [Surveys](/docs/user-manual/surveys).

## Taking a quiz

<YouTube video="learning-quiz-attempts-and-accommodations" title="Video of taking a quiz" start={77} end={184} />

The learner opens the quiz in the course and selects **Start the quiz**. A quiz with an access code asks for it and for the honor statement first. A learner who left an attempt unfinished sees it **In progress** and selects **Continue your attempt**. The questions open on the survey page; answers are saved as they go. The time left is kept by the site, not the browser: when the time is up, the attempt is submitted on its own. When the attempt ends, the last page links back to the course. The quiz lists the learner's attempts; staff open the same list with the **Attempts** button. It shows an attempt's score and whether it passed only when the quiz's review settings show the score at that moment and **Show the score to respondents** is on; otherwise the attempt shows **Submitted**, and the score appears once the review settings allow it (for example after the quiz closes). An answer that needs a grader, such as an essay, shows **Waiting for a grader** until it is graded. The quiz shows how many attempts are left and offers **Attempt again** while the quiz's attempt limit allows another one, counting the attempts the way the limit counts them (started or completed) and adding the extra attempts of an accommodation.

## Give a learner an accommodation

<YouTube video="learning-quiz-attempts-and-accommodations" title="Video of giving an accommodation" start={184} end={266} />

On the quiz, select **Accommodations**, then **Grant accommodation**, for a learner (or an **Audience**): extra minutes, extra attempts, or another window, with the reason. **Limited to record kind** and **Record ID** narrow it to one enrollment. **Revoke** on the list takes an accommodation back. The accommodation is recorded in the Audit Trail. Extra attempts count at once: the learner sees them as attempts left on the quiz, with **Attempt again**.
