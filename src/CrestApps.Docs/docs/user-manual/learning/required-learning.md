---
sidebar_label: Paths and required learning
title: Learning paths and required learning
description: "Put courses in order with learning paths, require them of groups of people with a due date and reminders, exempt people, and see where your team stands."
technical_manual:
  - modules/learning-programs
---

A **learning path** puts courses in order: people finish one stage before the next opens. **Required learning** asks a group of people to complete a course, a path or a certification by a due date, reminds them, and tells their manager when it is overdue.

Watch the short video of building a learning path, then follow the steps below.

<YouTube video="learning-paths" title="Narrated video of learning paths" />

| | |
| --- | --- |
| **Menu** | **Content** → **New** → **Learning Path**; **Learning** → **Required Learning**; **Learning** → **Team Learning** |
| **Permission** | Manage required learning; Exempt people from required learning to exempt someone; See the required learning of the people who report to you for managers. No suggested Learning role holds them, so an administrator grants them |
| **Feature** | Learning Paths; Required Learning; Team Learning for managers |

<AskYourAdmin />

## Create a learning path

<YouTube video="learning-paths" title="Video of building a learning path" start={69} end={144} />

1. Open **Content** → **New** → **Learning Path** and give it a title.
2. Under **Course sets**, add a set for each group of courses. For each set, choose the courses (type part of a title to find one) and how many must be completed: **Every course**, **Any one course** or **At least** a number.
3. Choose how each set joins the one before it: **Then** opens it once everything before is done; **And** and **Or** keep it open alongside the set before. Click **Add a set** for more, or the bin to remove one.
4. Tick **People can start the path themselves** to show a **Start this path** button on the path's page. The button shows only when every course of the path is published and its **How learners enroll** is set to **Open**.
5. Click **Publish**.

People on a path are enrolled in the courses of the stage that is open to them; when they complete it, the next stage's courses are added to **My courses**. To see who is on a path, open its **People** page, at `/Admin/learning/paths/` followed by the path's content item id and `/people` (the content list has no action for it). There you can also start someone by user name.

With the **Enrollment by Cohort** feature on, the **Cohorts** card of a path enrolls the people of some cohorts on it, the same way as for a course; see [Enroll a cohort](./enrollments.md#enroll-a-cohort).

## Require learning

<YouTube video="learning-required-learning" title="Narrated video of required learning" />

First define who it is for: an [audience](../administration/users.md#audiences) such as "everyone in the Field team hired more than 30 days ago". Then open **Learning** → **Required learning** and click **Add required learning**. The editor groups the fields in four cards: **Requirement**, **Who is required**, **Due date and reminders** and **Status**.

| Field | What it does |
| --- | --- |
| **Name** | The name people see. |
| **What is required** | A course, a learning path, a certification path or a **Certification held**, then which one. A certification held is completed while the person holds a valid certificate of it, however they got it: issued by the site, recorded by an administrator, or added on **My certificates** and checked. A certificate waiting for a check shows the learning as started. |
| **Audience** | Everyone in the audience must complete it, including people who join it later. |
| **People** | User names required besides the audience. |
| **Due** | No due date, a date, some days after it is required, or some days after the hire date. |
| **Reminders** | Days before the due date to remind the person, such as 14, 7, 1. |
| **Tell the manager** | Days after the due date to tell the person's manager. |
| **On** | When off, the rule requires nobody new. |

Click **Save and run now** to apply it at once, or **Save** to let the site apply it when its hourly task next runs, at a quarter past the hour, so up to an hour later. A rule then runs again about once a day, 20 hours after its last run.

On the **People** page of a rule you see each person's state: **Not started**, **In progress**, **Overdue**, **Completed**, **Exempt** or **No longer required**. **Who it covers** lists who the rule covers today before anything changes, and **Run now** applies it. When a rule can't run, for example because its audience was deleted, a message says why and nothing changes. A person who could not be enrolled shows the reason under their name, such as **Not enrolled: The course's prerequisites are not met.** The next run tries again.

When a rule requires a certificate to be held and someone's certificate expires or is revoked, the next run requires it of them again, with a new due date.

### Exempt someone

<YouTube video="learning-required-learning-exemptions-and-team-learning" title="Video of exempting someone" start={113} end={154} />

When a person already has the learning, open the rule's **People**, choose **Exempt** in their actions, give the reason and, if you have one, attach the evidence, a file of up to 10 MB. Only the person and people who can exempt can open the file. **Take the exemption back** requires the learning again. A person who has completed the learning, or for whom it is no longer required, cannot be exempted.

## What learners see

<YouTube video="learning-required-learning-exemptions-and-team-learning" title="Video of what learners see" start={154} end={188} />

**My required learning**, in the **Your account** menu, lists what is required of the person with its due date and state, and, under **My learning paths**, the learning paths they are on with the stage they are at. An exempt item reads **You are exempt.** Reminders and overdue notices arrive as notifications.

## See your team

<YouTube video="learning-required-learning-exemptions-and-team-learning" title="Video of the team learning page" start={188} end={240} />

Managers open **Learning** → **Team learning** to see the required learning of the people who report to them. People are listed by name, with what is overdue first among each person's items. It shows states and due dates only, never answers.

The manager needs a staff record linked to their user. Without one the page says **Your user has no staff record.**

## Ask the assistant

An AI assistant with the **Learning admin agent** can add and change rules, tell you who is late, and run a rule. Try **Who is overdue on required training?** or **Require the fire safety course of everyone in the store by January 31**. Before it runs a rule, it shows you who is enrolled and told. It can't exempt anyone: do that on the **People** page.

## Automation and reports

Watch the short video of the notifications, the workflow events and tasks, the deployment step and the reports, then use the list below.

<YouTube video="learning-paths-and-required-learning-automation" title="Narrated video of the automation and reports of paths and required learning" />

- **Notifications**: people receive Learning required, Required learning due soon, Required learning overdue and Learning path completed, and each person can turn a kind off in their notification preferences.
- **Workflows**: the events Learning Required, Required Learning Due Soon, Required Learning Overdue, Required Learning Exemption Granted and Learning Path Completed start a workflow. The tasks Require Learning (adds a person to a rule and runs it) and Grant Required Learning Exemption act from one.
- **Deployment**: the **Required learning** deployment step carries the rules to another site, without the states of people.
- **Reports**: in the Report Builder, the data source **Learning programs** offers the data sets **Path progress**, **Required learning** and **State per person**.
