---
sidebar_label: Surveys
title: Surveys
description: "Surveys, polls, forms and quizzes: what you can build, the pages in the Surveys menu, and where to start."
technical_manual:
  - modules/surveys/index
---

Surveys lets you build surveys, polls, forms and quizzes, share them, and read the results. Use it for customer satisfaction and Net Promoter Score surveys, employee engagement, event feedback, registrations, polls, inspections and graded quizzes.

| | |
| --- | --- |
| **Menu** | **Surveys** → **Surveys** |
| **Permission** | Manage own surveys, or Manage all surveys |
| **Feature** | Surveys |

<AskYourAdmin />

<YouTube video="surveys-create-a-survey" title="Video overview of surveys: why use them, how the pages are organized, creating a survey from a template, the survey list and the site defaults" />

## What you can do

- [Create a survey](./create-a-survey.md) from a template or from a blank page.
- [Add questions](./add-questions.md) of many types: choices, text, numbers, dates, ratings, grids, rankings, file uploads and more.
- [Add logic](./logic.md): show a question only when an earlier answer calls for it, jump to a later page, or end the survey early.
- [Build a quiz](./quizzes.md) with points, a pass mark, a time limit and attempts.
- Reuse questions from [question banks](./question-banks.md).
- [Publish](./publish-and-versions.md) the survey; people who already started keep the version they started on.
- [Share it](./share-and-invite.md) with a link, a QR code, a kiosk, personal invitations or a page of your site.
- [View the results](./view-results.md), [grade answers](./grade-responses.md) and [export the responses](./export.md).
- [Translate](./translations.md) the survey, and get [AI help](./ai-help.md).

## The Surveys menu

| Item | What it is for |
| --- | --- |
| **Surveys** | The list of surveys, with their designer, links, responses and results |
| **Question banks** | Questions you reuse in many surveys and quizzes |
| **Grading** | Answers that wait for a person to score them |
| **Templates** | The survey templates new surveys start from (with **Manage survey templates**) |

**Grading** opens for people who hold **Grade survey responses**, or **Grade responses of own surveys** for their own surveys.

Reports are under **Reports** → **Surveys**. The defaults for new surveys are under **Settings** → **Surveys**.

## Who can do what

Permissions are ticked on a role: **Access control** → **Roles**, edit the role and find the **Surveys** section. Most permissions come in two sizes, one for the person's own surveys and one for all surveys.

| You want a person to | Tick |
| --- | --- |
| Create and design their own surveys, or any survey | **Manage own surveys**, or **Manage all surveys** |
| Put a survey live, restore a version or close it | **Publish, restore and close own surveys**, or **Publish, restore and close surveys** |
| See responses | **View responses of own surveys**, or **View responses of all surveys** |
| Void or delete responses | **Void and delete responses of own surveys**, or **Void and delete survey responses** |
| Export responses with names | **Export survey responses with respondent identity** (security critical) |
| Grade answers | **Grade responses of own surveys**, or **Grade survey responses** |
| Give extra time or attempts | **Manage accommodations of own surveys**, or **Manage survey accommodations** |
| Send invitations | **Manage invitations of own surveys**, or **Manage survey invitations** |
| Write, or only use, shared questions | **Manage question banks**, or **View question banks** |
| Answer a survey that is open to signed-in people | **Respond to surveys** |

**Manage survey templates** and **Manage survey settings** are for administrators. Administrator has everything. Editor starts with the own-survey permissions for managing, publishing, viewing and deleting responses, grading and accommodations, plus **View question banks**, but not invitations, because invitations send e-mail from your site. Authenticated starts with **Respond to surveys**. For a team of survey authors, create a role, tick the own permissions and give the role to those people.

<YouTube video="surveys-permissions-and-deployment" title="Video of the Surveys permissions in the role editor and the permissions the Editor and Authenticated roles start with" start={77} end={178} />

## Surveys of courses and other features

Some surveys belong to something else, such as the quizzes, feedback surveys and choices of a course. The **Surveys** list leaves them out at first. To see them, set **Show** to **Also surveys owned by other features**. Open them from the course item when you can: its **Edit questions** button leads to the same designer, and the item's own settings stay with the item.

A course item's survey has no public link. Only learners enrolled in the course can answer it, from the course, and only while the item is published.
