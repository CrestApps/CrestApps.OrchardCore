---
sidebar_label: Surveys and choices
title: Surveys and choices
description: "Ask learners for feedback with a survey, or let them pick an option with a choice, inside a course, and read the totals."
technical_manual:
  - modules/learning-surveys
---

A **feedback survey** asks learners what they thought of a course. A **choice** asks one question with a few options, as a poll. Both are lessons of the course: the learner answers in the course, and the lesson counts as done when they answer. The questions are built in the survey designer of [Surveys](/docs/user-manual/surveys), so every question type and every logic rule of Surveys is available.

| | |
| --- | --- |
| **Menu** | A course's list of lessons (create a **Feedback survey** or a **Choice**); on the lesson, **Edit questions**, **Access and settings** and **Totals** |
| **Permission** | Manage courses, or Manage the courses you teach for the course's staff, to build surveys and read the totals; Access learning to answer |
| **Feature** | Learning Surveys (with Surveys) |

<AskYourAdmin />

This video shows how to add a feedback survey and a choice to a course, what learners see and how to read the totals.

<YouTube video="learning-course-surveys" title="Video overview of course surveys" />

## Build a feedback survey

1. Open the course and, in its list of lessons, create a **Feedback survey**.
2. Give it a title and, if you like, an introduction, and save it. Saving makes the survey that holds its questions.
3. Select **Edit questions**. The survey designer opens with a course feedback survey to start from: change, add or remove questions.
4. Select **Save and publish** in the designer, then **Publish Version 1** on the page that follows. Learners can answer only once the survey is published.
5. Use **Access and settings** to choose when it closes and whether it is anonymous. On the designer's settings, choose whether learners may change a finished response and when they see the totals.
6. Publish the lesson and add it to the course outline.

<YouTube video="learning-course-surveys" title="Video of adding a feedback survey" start={82} end={134} />

<YouTube video="learning-course-surveys" title="Video of designing and publishing the questions" start={134} end={186} />

## Build a choice

Create a **Choice** instead. Its survey starts as a poll with one question. To show learners how everyone answered, set when respondents see the totals of all responses in the survey's review settings.

<YouTube video="learning-course-surveys" title="Video of adding a choice" start={229} end={260} />

## What learners see

The learner opens the survey in the course and selects **Answer the survey**. The questions open on the survey page; the learner answers and finishes, and the last page links back to the course. Afterwards the lesson says *You completed this item.* For a survey that is not anonymous it also shows the date they answered, and **Change your answers** when the survey lets them. When a learner cannot answer, the lesson says so.

An anonymous survey tells learners that the course staff see their answers without their name. The learner's progress records that they answered it by the day only, not the time, so the time can't tie them to their answers. For an anonymous survey the lesson shows neither the date nor a button after the learner answered. It records the completion only: a score never reaches the gradebook, and grading the response later changes nobody's progress.

<YouTube video="learning-course-surveys" title="Video of what learners see" start={260} end={309} />

## Read the totals

On the lesson's editor, select **Totals**. The **Survey Results** report opens for the survey: how many answered, the count and share of each choice, averages, and the written answers. Anonymous surveys hide groups smaller than the survey's minimum group size.

<YouTube video="learning-course-surveys" title="Video of reading the totals" start={309} end={339} />

## Moodle activities

When a Moodle course is moved, its **Feedback** activities become feedback surveys and its **Choice** activities become choices, with their questions in their surveys. The other small Moodle activities are replaced or left out, as the table shows.

| Moodle activity | In Learning |
| --- | --- |
| Feedback | Feedback survey. |
| Choice | Choice. |
| IMS content package | A learning package: it imports like a SCORM package and plays without tracking; it counts as done when the learner opens it. |
| Glossary | Not moved. The import reports it as a failed row; add the terms as a page lesson by hand. |
| Forum | Not moved. Discussions stay outside the course for now. |
| MooTyper (typing practice) | Not moved. Use a link lesson to a typing practice site, or a learning package. |
| Database | Not moved. Use coursework for what learners hand in, or a page lesson for what they read. |
