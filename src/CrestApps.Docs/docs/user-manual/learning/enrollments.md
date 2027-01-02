---
sidebar_label: Enrollments
title: Enrollments
description: "Enroll learners, approve requests, follow progress, complete lessons by hand, change dates or status and report on completion."
technical_manual:
  - modules/learning
---

An enrollment is one person taking one course. It keeps their progress, why they have access, and every change made to it, with who made it and why.

| | |
| --- | --- |
| **Menu** | **Learning** → **Enrollments**; **Reports** → **Operations** → **Course completion**, Inactive learners; **Reports** → **Compliance and audit** → **Learner transcript** |
| **Permission** | View enrollments; Manage enrollments to change them; View learning reports; Export learner records to export. Instructors, assistants and graders named on a course (with Manage the courses you teach) see **Learning** → **Enrollments** for their own courses, and instructors and assistants can **Enroll a learner** in them. |
| **Feature** | Learning; Reports for the reports; Audit Trail to record each change; Enrollment by Cohort to enroll cohorts |

<AskYourAdmin />

This video shows how to enroll a learner, find enrollments and follow a learner's progress.

<YouTube video="learning-enrollments" title="Video overview of enrollments" />

## Enroll a learner

1. Go to **Learning** → **Enrollments** and select **Enroll a learner**.
2. Search for the **Learner** and choose the **Course**.
3. Under **Dates**, set when **Access ends** and when the course is **Due**, in your time zone, or leave them empty.
4. Tick **Skip prerequisites** to enroll someone who does not meet this course's prerequisites: the courses, certifications or skills it asks for first.
5. Select **Enroll**.

Enrolling someone who is already enrolled in the course doesn't enroll them twice: the enrollment gets one more grant, and the page says *The learner was already enrolled; the enrollment now has this grant too.*

<YouTube video="learning-enrollments" title="Video of enrolling a learner" start={79} end={123} />

## Enroll a cohort

<YouTube video="learning-paths" title="Video of linking a cohort to a learning path" start={144} end={177} />

With the **Enrollment by Cohort** feature on, a course can enroll everyone in some [cohorts](../administration/users.md#cohorts) and keep them enrolled as the cohorts change. A learning path can too.

1. Edit the course (or the learning path) and find the **Cohorts** card. You need **Manage enrollments** to see it.
2. In **Enroll the people in**, choose one or more cohorts.
3. Publish. Everyone in those cohorts is enrolled, and **Linked now** lists the cohorts with how many people are in each.

From then on:

- someone added to a linked cohort is enrolled;
- someone removed from it loses the enrollment the cohort gave them. If you also enrolled them by hand, bought a seat for them or another cohort enrolls them, they stay enrolled;
- a completed enrollment never changes, and someone who already completed the course isn't enrolled again;
- removing a cohort from the card and publishing ends the enrollments it gave, the same way.

When an enrollment ends this way, it becomes **Withdrawn** and keeps its history.

The video shows how to make a cohort, link it to a course, and what happens when people join and leave.

<YouTube video="learning-enrollment-by-cohort-and-self-enrollment" title="Video of making a cohort" start={82} end={114} />

<YouTube video="learning-enrollment-by-cohort-and-self-enrollment" title="Video of linking a cohort to a course" start={114} end={150} />

<YouTube video="learning-enrollment-by-cohort-and-self-enrollment" title="Video of people who join and leave a cohort" start={150} end={182} />

Only a change saved by someone with **Manage enrollments** is applied: if someone without it changes the cohorts (through an import or the content API), nothing is enrolled or ended. Once an hour the site also checks every linked cohort, enrolls anyone it missed and ends what a cohort gave people no longer in it.

On a learning path, a person removed from every linked cohort is taken off the path, unless they started it themselves or required learning started it. In **Learning** → **Enrollments**, the enrollment's grants show **Cohort** as the source.

## Find enrollments

The list shows each enrollment's learner, course, status and progress. Use the course and status filters above the list. The search box finds an enrollment by its number only (*Find an enrollment number*), not by the learner's name.

<YouTube video="learning-enrollments" title="Video of finding enrollments" start={123} end={168} />

## Follow a learner

Open an enrollment to see:

- **Progress**: each lesson by section, its state, the time spent, the score, and how it was completed. A lesson the browser reported is marked so.
- **Access grants**: why the person has access, such as **Enrolled by staff**, with a key, or by a data pipeline.
- **History**: every change of status, with when, who and why.

The person's enrollments are also on their user page and, for staff, on the **Learning** section of their staff profile.

<YouTube video="learning-enrollments" title="Video of following a learner" start={168} end={225} />

## Change an enrollment

The card **Change the enrollment** comes above **Progress**; a completed enrollment has no such card. In it:

- **Approve** or **Reject** a request to join a course that needs approval. Rejecting needs a reason. The course's instructors and assistants get a notification when someone asks to join; for a course without them, the people who may manage every enrollment, and the administrators, get it.
- **Mark complete** on a lesson completes it for the learner, with a reason, such as training done on paper.
- **Approve the completion** of a course that needs a staff member to approve it.
- **Change the status, with a reason**: choose **Suspend**, **Mark completed** or **Withdraw**; a suspended enrollment can be made active again.
- **Change the dates, with a reason**: extend access or move the due date, then select **Save dates**.

Each change is kept in the history and, with Audit Trail on, in the Audit Trail.

The video shows approving a request, changing the status and the dates, and completing a lesson or the course by hand.

<YouTube video="learning-enrollment-changes" title="Video of changing an enrollment" />

## Ask the assistant

An AI assistant with the **Learning admin agent** can list enrollments, enroll people or a whole team, and change an enrollment. Try **Enroll the finance team in Handling bank details, due January 15**. People who are enrolled already, or completed the course before, stay as they are, and the assistant names them.

## Reviews after completion

If a quiz result a completed enrollment rests on is voided or lowered later, the enrollment stays completed and shows **Needs review**. Filter the list by **Needs review**, open the enrollment, decide what follows (such as booking a retake) and **Clear the review** with a note. The course's instructors get a notification when a review is needed.

<YouTube video="learning-enrollment-changes" title="Video of reviews after completion" start={230} end={263} />

Clearing the review checks the completion again: if the course awards a digital credential or education credits, or counts toward a learning path or a certification, the learner gets what the completion earns, once. Something they already got before the review is not given twice.

## Reminders

Learners get a notice when they are enrolled (also when you approve their request), when you decline their request, a few days before a course is due, and when it is overdue. Each learner can switch each notice off, or also get it by e-mail or text message, in their notification preferences: **Choose how each kind of notification reaches you** at the bottom of their **Notifications** page, without the admin.

Learners read their notices on your site, without the admin: the bell at the top of the page shows the unread ones, and **Notifications** in the menu under their name lists them all. Selecting a notice opens what it is about, such as the course, and marks it read.

The video shows the notices a learner gets and the reminders that come before a due date.

<YouTube video="learning-enrollment-workflows-and-notifications" title="Video of enrollment notifications" start={78} end={120} />

<YouTube video="learning-enrollment-workflows-and-notifications" title="Video of enrollment reminders" start={120} end={148} />

## Workflows

With **Workflows** on, an enrollment can start a workflow and a workflow can change one. The events are **Enrollment requested**, **Learner enrolled**, **Enrollment status changed**, **Course started**, **Course item completed**, **Course completed**, **Access expiring** and **Learner inactive**; each can be limited to some courses. The tasks are **Enroll user**, **Approve enrollment**, **Reject enrollment**, **Change enrollment status**, **Extend access or due date** and **Mark course item complete**. With **Webhooks** on, the webhook events are **Learner enrolled** and **Course completed**.

<YouTube video="learning-enrollment-workflows-and-notifications" title="Video of the workflow events" start={148} end={202} />

<YouTube video="learning-enrollment-workflows-and-notifications" title="Video of the workflow tasks" start={202} end={271} />

## Reports

Go to **Reports**:

- **Course completion**: per course, how many people enrolled in the period, how many are in progress, completed, expired or withdrawn, the completion rate and the average grade.
- **Learner transcript**: the courses completed in the period, for one learner (enter their user name) or for everyone.
- **Inactive learners**: people taking a course who have not opened it for two weeks or more.

Select **Export** for a file of what you see.

<YouTube video="learning-reports-and-bulk-enrollment" title="Video of the course completion report" start={79} end={121} />

<YouTube video="learning-reports-and-bulk-enrollment" title="Video of the inactive learners and transcript reports" start={121} end={159} />

The four data sets of the **Learning** data source in the Report Builder are **Enrollments**, **Course item progress**, **Completions** and **Course staff**.

## Enroll many people and export their records

To enroll many people at once, use the **Enroll learners** step of a data pipeline. Its cards are **Learner and course**, **Dates** and **Behavior**; a row that fails goes to its **Rejected** output, and a second run changes nothing. To move enrollments between sites, add the **Learning enrollments** step to a deployment plan.

<YouTube video="learning-reports-and-bulk-enrollment" title="Video of enrolling many people with a data pipeline" start={189} end={248} />

<YouTube video="learning-reports-and-bulk-enrollment" title="Video of exporting learner records" start={248} end={282} />
